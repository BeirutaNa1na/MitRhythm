using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using ECommons.Hooks;
using ECommons.Hooks.ActionEffectTypes;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace MitRhythm.Engine;

// Sees the player's actions go off (effect packets), and enemies' for the timeline. A cast was pressed when it started,
// and covers from when it goes off.
internal static class PressWatcher
{
	// How long after its cast bar ended an action's effect can still arrive.
	private const double CastEffectLate = 1.5;
	private const double RepeatSeconds = 2;

	private static uint _castId;
	private static float _castElapsed;
	private static DateTime _castStart;
	private static float _castTotal;
	private static (uint Id, DateTime At) _last;

	public static void Enable() => ActionEffect.ActionEffectEvent += OnEffect;

	public static void Disable() => ActionEffect.ActionEffectEvent -= OnEffect;

	public static void Update()
	{
		if (Player.Object is not { IsCasting: true } player)
		{
			_castElapsed = float.MaxValue;
			return;
		}

		// A new cast: another action, or the bar starting over.
		if (player.CastActionId != _castId || player.CurrentCastTime < _castElapsed)
		{
			_castId = player.CastActionId;
			_castStart = DateTime.Now.AddSeconds(-player.CurrentCastTime);
			_castTotal = player.TotalCastTime;
		}

		_castElapsed = player.CurrentCastTime;
	}

	// With the player's traits. 0 for actions with charges, and close to it for the GCD.
	private static unsafe float Recast(uint action) =>
		ActionManager.GetMaxCharges(action, 0) > 1 ? 0f : ActionManager.GetAdjustedRecastTime(ActionType.Action, action) / 1000f;

	private static void OnEffect(ActionEffectSet set)
	{
		try
		{
			if (set.Action is not { } action || set.Source is not { } source || Player.Object is not { } player)
			{
				return;
			}

			if (source.GameObjectId == player.GameObjectId || source.OwnerId == player.EntityId)
			{
				// Fairy actions (Whispering Dawn ...) go off from the pet, and can come from the player as well.
				var now = DateTime.Now;
				var id = action.RowId;
				if (id == _last.Id && (now - _last.At).TotalSeconds < RepeatSeconds)
				{
					return;
				}

				_last = (id, now);
				SemiAuto.OnUsed(id, set.Target?.GameObjectId ?? 0);
				var fromCast = id == _castId && (now - _castStart).TotalSeconds < _castTotal + CastEffectLate;
				PressCheck.Used(id, fromCast ? _castStart : now, now, Recast(id));
			}
			else if (source is IBattleNpc npc)
			{
				FightClock.OnEnemyAbility(npc.BaseId, action.RowId);
			}
		}
		catch (Exception ex)
		{
			Svc.Log.Error($"Reading an action failed: {ex}");
		}
	}
}
