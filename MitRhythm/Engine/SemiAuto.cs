using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace MitRhythm.Engine;

/// <summary>
/// Semi-auto for healers, off by default: uses the plan's abilities (oGCDs) at their time, between the player's own GCDs.
/// The only part of the plugin that uses actions. It follows the plan and nothing else: no GCDs, no reacting to HP, and
/// <see cref="Yours"/> stays the player's even when planned.
/// </summary>
internal static unsafe class SemiAuto
{
	/// <summary>Party heals the player times by what is needed, and abilities that only help one of the player's GCDs.</summary>
	private static readonly HashSet<string> Yours = new(StringComparer.OrdinalIgnoreCase)
	{
		"Whispering Dawn", "Fey Blessing", "Indomitability", "Emergency Tactics",
		"Celestial Opposition", "Lady of Crowns", "Microcosmos",
		"Physis", "Physis II", "Ixochole", "Pepsis",
		"Swiftcast",
	};

	private const int GcdRecastGroup = 57;

	// An ability locks for about 0.6 seconds: with less than this left on the GCD it would delay the next one.
	private const float WeaveRoom = 0.7f;

	// The GCD is back: the player's next cast may be a moment away. After this long without one, abilities go.
	private const double IdleSeconds = 0.4;

	// So close to the end of a row's time it goes whatever the GCD does.
	private const float LastMoment = 0.8f;

	// The effect that marks a row as used takes a moment to arrive.
	private const double SentSeconds = 2;

	private const uint Galvanize = 297;
	private const float GalvanizeSeconds = 30f;

	private static PlanRow? _sent;
	private static DateTime _sentAt;
	private static DateTime? _idleSince;
	private static (ulong Target, DateTime At) _shield;

	public static bool Supports(Job job) => PartyPositions.RoleOf(job) == Role.Healer;

	/// <summary>Why an action of a plan is left to the player; null when it's used for them.</summary>
	public static string? WhyYours(PlanRow row) =>
		row.Info is not { } info ? "Not an action of this job"
		: info.Gcd ? "Yours: a GCD"
		: Yours.Contains(info.English) ? info.English is "Swiftcast" or "Emergency Tactics" ? "Yours: it's for one of your GCDs" : "Yours: an AoE heal"
		: row.Optional ? "Yours: only some pulls need it"
		: row.Target.StartsWith("NPC:", StringComparison.Ordinal) ? "Yours: it's for an NPC"
		: null;

	/// <summary>It's on and will press this one, so the player doesn't have to.</summary>
	public static bool Presses(PlanRow row) => Plugin.Config.SemiAuto && Supports(Player.Job) && WhyYours(row) == null;

	/// <summary>What it's doing now, for the settings.</summary>
	public static string Status() =>
		!Plugin.Config.SemiAuto ? "Now: off."
		: !Supports(Player.Job) ? "Now: waiting. It only works on healers."
		: FightClock.Preview ? "Now: paused during the preview."
		: FightClock.Plan is not { } plan || plan.Job != Player.Job ? "Now: waiting. There's no timeline for where you are."
		: !plan.Rows.Exists(static r => WhyYours(r) == null && PressCheck.Active(r)) ? $"Now: nothing to press. There's no {Player.Job} plan with abilities for this fight."
		: FightClock.Phase == null ? "Now: ready. It starts with the pull."
		: Player.Object is not { IsDead: false } ? "Now: paused while you're dead."
		: "Now: pressing planned abilities.";

	/// <summary>One of the player's actions landed: remembers the shield a planned Deployment Tactics is for.</summary>
	public static void OnUsed(uint action, ulong target)
	{
		if (Player.Job == Job.SCH &&
			(ActionLookup.Find("Adloquium", Job.SCH)?.Id == action || ActionLookup.Find("Manifestation", Job.SCH)?.Id == action))
		{
			_shield = (target, DateTime.Now);
		}
	}

	public static void Update()
	{
		if (!Plugin.Config.SemiAuto || FightClock.Preview || FightClock.Phase is not { } phase || FightClock.Plan is not { } plan ||
			Player.Object is not { IsDead: false } player || !Supports(Player.Job) || plan.Job != Player.Job || !Svc.Condition[ConditionFlag.InCombat])
		{
			_idleSince = null;
			return;
		}

		var manager = ActionManager.Instance();
		var gcd = GcdLeft(manager);
		_idleSince = gcd > 0f || player.IsCasting ? null : _idleSince ?? DateTime.Now;
		if (player.IsCasting || manager->AnimationLock > 0f)
		{
			return;
		}

		var room = gcd >= WeaveRoom || (_idleSince is { } since && (DateTime.Now - since).TotalSeconds >= IdleSeconds);
		var time = FightClock.Time;
		foreach (var row in plan.Rows)
		{
			// Late but still up for some of its hits is better than not at all.
			var end = row.Hits.Count > 0 ? row.LastChance : row.End;
			if (row.Phase != phase || row.Verdict != null || time < row.Start || time > end || WhyYours(row) != null || !PressCheck.Active(row) ||
				(row == _sent && (DateTime.Now - _sentAt).TotalSeconds < SentSeconds) || (!room && end - time > LastMoment))
			{
				continue;
			}

			bool used;
			StackGuard.Sending = true;
			try
			{
				used = Use(manager, row, player);
			}
			finally
			{
				StackGuard.Sending = false;
			}

			if (used)
			{
				(_sent, _sentAt) = (row, DateTime.Now);
				return;
			}
		}
	}

	private static float GcdLeft(ActionManager* manager)
	{
		var detail = manager->GetRecastGroupDetail(GcdRecastGroup);
		return detail != null && detail->IsActive ? MathF.Max(0f, detail->Total - detail->Elapsed) : 0f;
	}

	private static bool Use(ActionManager* manager, PlanRow row, IBattleChara player)
	{
		// The button is another action right now (Horoscope is its heal, Earthly Star its detonation): that isn't what is planned.
		var info = row.Info!;
		var id = manager->GetAdjustedActionId(info.Id);
		if (id != info.Id && info.English != "Fey Illumination")
		{
			return false;
		}

		if (Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(id) is not { } action || TargetOf(row, action, player) is not { } target ||
			manager->GetActionStatus(ActionType.Action, id, target.GameObjectId) != 0)
		{
			return false;
		}

		if (action.TargetArea)
		{
			var feet = player.Position;
			return manager->UseActionLocation(ActionType.Action, id, player.GameObjectId, &feet);
		}

		return (target.GameObjectId == player.GameObjectId || InReach(id, player, target)) &&
			manager->UseAction(ActionType.Action, id, target.GameObjectId);
	}

	// 0 = fine, 565 = only not facing it, which doesn't matter for an ally.
	private static bool InReach(uint id, IBattleChara player, IBattleChara target) =>
		ActionManager.GetActionInRangeOrLoS(id, (GameObjectStruct*)player.Address, (GameObjectStruct*)target.Address) is 0 or 565;

	private static IBattleChara? TargetOf(PlanRow row, Lumina.Excel.Sheets.Action action, IBattleChara player)
	{
		if (row.Info!.English == "Deployment Tactics")
		{
			return FreshShield(player);
		}

		return row.Target switch
		{
			_ when action.TargetArea || !action.CanTargetParty => player,
			"Self" => player,
			"LowHP" => Party(player).MinBy(static m => (float)m.CurrentHp / Math.Max(1u, m.MaxHp)),
			"OtherTank" => Tanks(player) is var tanks && AggroTank(tanks) is { } aggro ? tanks.Find(t => t.GameObjectId != aggro.GameObjectId) : null,
			"TankWithAggro" or "" => AggroTank(Tanks(player)),
			_ => null,
		};
	}

	// Who has the shield of the Adloquium just cast. Not before it's there: it would spread nothing, or an older, smaller one.
	// A status that just went up can have its time as a negative number.
	private static IBattleChara? FreshShield(IBattleChara player)
	{
		var age = (float)(DateTime.Now - _shield.At).TotalSeconds;
		return Party(player).Find(m => m.GameObjectId == _shield.Target &&
			m.StatusList.Any(s => s.StatusId == Galvanize && s.SourceId == player.EntityId && MathF.Abs(s.RemainingTime) >= GalvanizeSeconds - age - 2f));
	}

	private static List<IBattleChara> Party(IBattleChara player)
	{
		List<IBattleChara> party = [player];
		foreach (var member in Svc.Party)
		{
			if (member.GameObject is IBattleChara { IsDead: false } m && m.GameObjectId != player.GameObjectId)
			{
				party.Add(m);
			}
		}

		return party;
	}

	private static List<IBattleChara> Tanks(IBattleChara player) =>
		Party(player).FindAll(static m => PartyPositions.RoleOf((Job)m.ClassJob.RowId) == Role.Tank);

	// The one the biggest enemy is on.
	private static IBattleChara? AggroTank(List<IBattleChara> tanks)
	{
		IBattleChara? found = null;
		var most = 0u;
		foreach (var obj in Svc.Objects)
		{
			if (obj is IBattleNpc { IsDead: false } npc && npc.MaxHp > most && tanks.Find(t => t.GameObjectId == npc.TargetObjectId) is { } tank)
			{
				(found, most) = (tank, npc.MaxHp);
			}
		}

		return found;
	}
}
