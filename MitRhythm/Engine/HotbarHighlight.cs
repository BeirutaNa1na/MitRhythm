using Dalamud.Hooking;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace MitRhythm.Engine;

/// <summary>
/// The game's own moving frame around a hotbar button (as on the next step of a combo), on the planned actions the player
/// should press now. Only the look of the button: nothing is pressed, and the game's own highlights stay.
/// </summary>
internal static unsafe class HotbarHighlight
{
	// The game takes the next GCD this long before the last one is over.
	private const float GcdAhead = 0.5f;

	// A preview uses everything at its time, so there it's only shown for a moment.
	private const float PreviewSeconds = 2f;

	private static readonly HashSet<uint> Now = [];
	private static Hook<ActionManager.Delegates.IsActionHighlighted>? _hook;

	public static void Enable()
	{
		try
		{
			_hook = Svc.Hook.HookFromAddress<ActionManager.Delegates.IsActionHighlighted>(
				(nint)ActionManager.Addresses.IsActionHighlighted.Value, Detour);
			_hook.Enable();
		}
		catch (Exception ex)
		{
			Svc.Log.Error($"Hotbar buttons can't be highlighted: {ex}");
		}
	}

	public static void Disable()
	{
		_hook?.Dispose();
		_hook = null;
		Now.Clear();
	}

	public static void Update()
	{
		Now.Clear();
		if (!Plugin.Config.Highlight || FightClock.Phase is not { } phase || FightClock.Plan is not { } plan ||
			Player.Object is not { IsDead: false } player || plan.Job != Player.Job)
		{
			return;
		}

		var manager = ActionManager.Instance();
		var time = FightClock.Time;
		foreach (var row in plan.Rows)
		{
			if (row.Phase != phase || row.Info is not { } info || row.Verdict != null || row.Optional || !PressCheck.Active(row) ||
				time < row.Start - (info.Gcd ? GcdAhead : 0f) || time > End(row) || SemiAuto.Presses(row))
			{
				continue;
			}

			// Its button may be another action now: a spell's stronger form is fine (Adloquium under Seraphism), but an
			// ability's follow-up isn't what is planned (Horoscope's heal). And not while it's on cooldown or being cast.
			var shown = manager->GetAdjustedActionId(info.Id);
			if ((!info.Gcd && (shown != info.Id || !manager->IsActionOffCooldown(ActionType.Action, info.Id))) ||
				(player.IsCasting && (player.CastActionId == shown || info.Ids.Contains(player.CastActionId))))
			{
				continue;
			}

			Now.UnionWith(info.Ids);
			_ = Now.Add(shown);
		}
	}

	private static float End(PlanRow row) =>
		FightClock.Preview ? row.Start + PreviewSeconds : row.Hits.Count > 0 ? row.LastChance : row.End;

	private static bool Detour(ActionManager* manager, ActionType type, uint id) =>
		_hook!.Original(manager, type, id) ||
		(type == ActionType.Action && Now.Count > 0 && (Now.Contains(id) || Now.Contains(manager->GetAdjustedActionId(id))));
}
