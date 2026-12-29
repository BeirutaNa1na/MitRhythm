using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace MitRhythm.Engine;

/// <summary>
/// Semi-auto on Scholar and Sage: keeps the Aetherflow and Addersgall the plan still needs. An action that would leave it
/// short is crossed out on the hotbar (<see cref="UI.HotbarCrosses"/>) and its press skipped; a second press goes through.
/// Never in the way of a planned action at its time.
/// </summary>
internal static unsafe class StackGuard
{
	private static readonly string[] Aetherflow = ["Sacred Soil", "Indomitability", "Excogitation", "Lustrate", "Energy Drain"];
	private static readonly string[] Addersgall = ["Kerachole", "Ixochole", "Taurochole", "Druochole"];

	// These cost no Aetherflow under Recitation.
	private static readonly string[] FreeByRecitation = ["Indomitability", "Excogitation"];

	// These use a Recitation up without needing Aetherflow.
	private static readonly string[] RecitedSpells = ["Adloquium", "Manifestation", "Succor", "Concitation", "Accession"];

	private const uint RecitationStatus = 1896;
	private const float RecitationSeconds = 15f;
	private const float AddersgallSeconds = 20f;
	private const float AddersgallAhead = 60f;
	private const int MostStacks = 3;

	// A second press this soon after the first goes through. Closer than the minimum is the game repeating one press.
	private const long RepeatMinMs = 150;
	private const long RepeatMaxMs = 1000;
	private const long OverrideMs = 1500;

	private static readonly HashSet<uint> Blocked = [];
	private static readonly List<(float In, string Action)> Coming = [];
	private static Hook<ActionManager.Delegates.UseAction>? _hook;
	private static (uint Id, long At) _pressed;
	private static (uint Id, long Until) _override;

	/// <summary>Set while semi-auto uses an action itself: that is the plan.</summary>
	public static bool Sending { get; set; }

	public static bool Any => Blocked.Count > 0;

	public static bool IsBlocked(uint id) => Blocked.Contains(id);

	/// <summary>What a job's stacks are called, or null when it has none.</summary>
	public static string? Gauge(Job job) => job switch { Job.SCH => "Aetherflow", Job.SGE => "Addersgall", _ => null };

	public static void Enable()
	{
		try
		{
			_hook = Svc.Hook.HookFromAddress<ActionManager.Delegates.UseAction>((nint)ActionManager.Addresses.UseAction.Value, Detour);
			_hook.Enable();
		}
		catch (Exception ex)
		{
			Svc.Log.Error($"Aetherflow and Addersgall can't be kept for the plan: {ex}");
		}
	}

	public static void Disable()
	{
		_hook?.Dispose();
		_hook = null;
		Blocked.Clear();
	}

	public static void Update()
	{
		Blocked.Clear();

		// Without the hook a cross would say something that isn't so.
		if (_hook == null || !Plugin.Config.SemiAuto || !Plugin.Config.KeepStacks || FightClock.Preview || FightClock.Phase is not { } phase ||
			FightClock.Plan is not { } plan || Player.Object is not { IsDead: false } player || plan.Job != Player.Job ||
			Gauge(Player.Job) == null || !Svc.Condition[ConditionFlag.InCombat])
		{
			return;
		}

		var time = FightClock.Time;
		Coming.Clear();
		foreach (var row in plan.Rows)
		{
			if (row.Phase == phase && Open(row) && !row.Optional && time <= End(row))
			{
				Coming.Add((MathF.Max(0f, row.Start - time), row.Info!.English));
			}
		}

		var manager = ActionManager.Instance();
		var job = Player.Job;
		var recited = player.StatusList.Any(static s => s.StatusId == RecitationStatus);
		bool shortOfIt;
		if (job == Job.SCH)
		{
			var stacks = Svc.Gauges.Get<SCHGauge>().Aetherflow;
			var need = AetherflowNeeded(Coming, CooldownLeft(manager, "Aetherflow", job), recited);
			shortOfIt = stacks > 0 && stacks <= need;
		}
		else
		{
			var gauge = Svc.Gauges.Get<SGEGauge>();
			var rhizomata = ActionLookup.Find("Rhizomata", job) is { } rhizo && manager->GetActionStatus(ActionType.Action, rhizo.Id) != NotLearned &&
				CooldownLeft(manager, "Rhizomata", job) <= 0f;
			shortOfIt = AddersgallShort(Coming, gauge.Addersgall, AddersgallSeconds - (gauge.AddersgallTimer / 1000f), rhizomata);
		}

		if (!shortOfIt)
		{
			return;
		}

		foreach (var name in job == Job.SCH ? Aetherflow : Addersgall)
		{
			// Its own time in the plan, or free: that's what the stacks are kept for.
			if (ActionLookup.Find(name, job) is { } action && !(recited && FreeByRecitation.Contains(name)) &&
				!plan.Rows.Exists(r => r.Phase == phase && Open(r) && r.Info!.Id == action.Id &&
					((time >= r.Start && time <= End(r)) || PressCheck.InTime(r, time, time))))
			{
				_ = Blocked.Add(action.Id);
			}
		}
	}

	private const uint NotLearned = 573;

	private static bool Open(PlanRow row) => row.Info != null && row.Verdict == null && PressCheck.Active(row);

	private static float End(PlanRow row) => row.Hits.Count > 0 ? row.LastChance : row.End;

	private static float CooldownLeft(ActionManager* manager, string name, Job job) =>
		ActionLookup.Find(name, job) is { } action && manager->IsRecastTimerActive(ActionType.Action, action.Id)
			? MathF.Max(0f, manager->GetRecastTime(ActionType.Action, action.Id) - manager->GetRecastTimeElapsed(ActionType.Action, action.Id))
			: 0f;

	/// <summary>
	/// How many stacks the plan uses before Aetherflow is back (window; 0 = it's ready, so nothing has to be kept). An
	/// Indomitability or Excogitation under a planned Recitation is free, unless a spell in between uses that up.
	/// </summary>
	internal static int AetherflowNeeded(List<(float In, string Action)> coming, float window, bool recited)
	{
		var need = 0;
		var free = recited ? RecitationSeconds : float.MinValue; // until when the next one is
		foreach (var (at, action) in coming)
		{
			if (at >= window)
			{
				break;
			}

			if (action == "Recitation")
			{
				free = at + RecitationSeconds;
			}
			else if (RecitedSpells.Contains(action))
			{
				free = float.MinValue;
			}
			else if (at <= free && FreeByRecitation.Contains(action))
			{
				free = float.MinValue;
			}
			else if (Aetherflow.Contains(action))
			{
				need++;
			}
		}

		return Math.Min(MostStacks, need);
	}

	/// <summary>
	/// Whether the plan's next minute would miss a stack if one was used now. NextIn: until the next one comes by itself;
	/// a ready Rhizomata counts as one more.
	/// </summary>
	internal static bool AddersgallShort(List<(float In, string Action)> coming, int stacks, float nextIn, bool rhizomata)
	{
		if (stacks-- < 1)
		{
			return false;
		}

		foreach (var (at, action) in coming)
		{
			if (at > AddersgallAhead)
			{
				break;
			}

			if (!Addersgall.Contains(action))
			{
				continue;
			}

			for (; nextIn <= at; nextIn += AddersgallSeconds)
			{
				stacks = Math.Min(MostStacks, stacks + 1);
			}

			if (stacks < 1 && rhizomata)
			{
				rhizomata = false;
				stacks++;
			}

			if (--stacks < 0)
			{
				return true;
			}
		}

		return false;
	}

	private static bool Detour(ActionManager* manager, ActionType type, uint id, ulong target, uint extra, ActionManager.UseActionMode mode,
		uint combo, bool* areaTargeted)
	{
		// What the game had queued was let through when it was pressed, and so was the ground target being placed.
		if (Blocked.Count > 0 && !Sending && type == ActionType.Action && mode != ActionManager.UseActionMode.Queue &&
			manager->AreaTargetingActionId != id && Skip(manager->GetAdjustedActionId(id)))
		{
			return false;
		}

		return _hook!.Original(manager, type, id, target, extra, mode, combo, areaTargeted);
	}

	private static bool Skip(uint id)
	{
		var now = Environment.TickCount64;
		if (!Blocked.Contains(id) || (_override.Id == id && now < _override.Until))
		{
			return false;
		}

		var since = now - _pressed.At;
		if (_pressed.Id == id && since < RepeatMinMs)
		{
			return true;
		}

		if (_pressed.Id == id && since <= RepeatMaxMs)
		{
			_pressed = default;
			_override = (id, now + OverrideMs);
			return false;
		}

		_pressed = (id, now);
		Svc.Toasts.ShowError("Kept for the plan. Press again to use it.");
		return true;
	}
}
