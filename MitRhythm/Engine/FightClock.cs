using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace MitRhythm.Engine;

// Which plan is loaded and where the fight is in it: starts on the pull, follows the boss's casts and appearances, and
// ends when nobody in the party is in combat any more. A preview runs the same plan with no fight, anywhere.
internal static class FightClock
{
	// A sync row is only looked for this many rows past the last one that fired (a new phase's first row always is).
	private const int SyncLookahead = 4;
	private const double LeftKeepSeconds = 2;
	private const double AbilityKeepSeconds = 2;
	private const double AbilityRefireSeconds = 3;

	/// <summary>In a preview, a phase starts this long after the last thing in the one before.</summary>
	public const float PreviewGap = 1f;

	// Around a scripted party death: combat can drop a little before it, and comes back a while after the raise.
	private const float FakeDeathLead = 2f;
	private const float FakeDeathTail = 15f;

	private readonly record struct EnemyAbility(uint Oid, uint Action, DateTime At);

	private static string _loadedKey = string.Empty;
	private static long _stamp;
	private static DateTime _nextCheck;
	private static bool _severalBosses;
	private static bool _counting;

	private static int _lastSync = -1;
	private static DateTime _phaseStart;
	private static DateTime? _combatStart;
	private static readonly HashSet<uint> SeenOids = [];
	private static readonly HashSet<ulong> TargetableIds = [];
	private static readonly Dictionary<ulong, DateTime> LeftAt = [];
	private static readonly List<EnemyAbility> Abilities = [];
	private static (uint Action, DateTime At) _abilityFired;
	private static (ulong Id, uint Action) _castLock;

	/// <summary>The plan of the duty the player is in, or of the preview.</summary>
	public static FightPlan? Plan { get; private set; }

	public static string? Phase { get; private set; }

	public static float Time => Preview ? _previewTime : (float)(DateTime.Now - _phaseStart).TotalSeconds;

	public static DateTime PullStart { get; private set; }

	public static string LastSync { get; private set; } = string.Empty;

	public static float LastDrift { get; private set; }

	/// <summary>Seconds left on the countdown, 0 when there is none.</summary>
	public static unsafe float Countdown
	{
		get
		{
			var dialog = AgentCountDownSettingDialog.Instance();
			return dialog != null && dialog->Active ? MathF.Max(0f, dialog->TimeRemaining) : 0f;
		}
	}

	#region Preview

	private static (string Folder, Job Job) _preview;
	private static float _previewTime;
	private static DateTime _previewTick;

	/// <summary>The plan is looked at with no fight: running on the clock, or standing still.</summary>
	public static bool Preview { get; private set; }

	public static bool Playing { get; set; }

	public static float Speed { get; set; } = 1f;

	public static bool Previews(string folder, Job job) => Preview && _preview == (folder, job);

	public static void StartPreview(string folder, Job job, string phase, float time, bool play)
	{
		End();
		Preview = true;
		Playing = play;
		_preview = (folder, job);
		_nextCheck = DateTime.MinValue;
		LoadPlan();
		if (Plan is not { Phases.Count: > 0 })
		{
			StopPreview();
			return;
		}

		Seek(phase, time);
	}

	public static void Seek(string phase, float time)
	{
		if (!Preview || Plan is not { } plan)
		{
			return;
		}

		Phase = plan.Phases.Contains(phase) ? phase : plan.Phases[0];
		_previewTime = MathF.Min(time, plan.PhaseEnd(Phase) + PreviewGap);
		_previewTick = DateTime.Now;
	}

	public static void StopPreview()
	{
		if (!Preview)
		{
			return;
		}

		End();
		Preview = false;
		Plan = null; // the next update has the one for where the player is
		Reload();
	}

	private static void RunPreview(FightPlan plan)
	{
		var now = DateTime.Now;
		_previewTime += Playing ? (float)(now - _previewTick).TotalSeconds * Speed : 0f;
		_previewTick = now;
		if (Phase == null || !plan.Phases.Contains(Phase))
		{
			Seek(plan.Phases[0], 0f);
		}

		var over = _previewTime - plan.PhaseEnd(Phase!) - PreviewGap;
		if (over < 0f || !Playing)
		{
			return;
		}

		if (plan.NextPhase(Phase!) is { } next)
		{
			(Phase, _previewTime) = (next, over);
		}
		else
		{
			Playing = false;
		}
	}

	#endregion

	public static void Update()
	{
		var fighting = FightActive();
		if (Preview && Svc.Condition[ConditionFlag.BoundByDuty] && (fighting || Countdown > 0f))
		{
			StopPreview(); // a real pull
		}

		LoadPlan();
		if (Plan is not { } plan)
		{
			return;
		}

		if (Preview)
		{
			RunPreview(plan);
			return;
		}

		if (!fighting)
		{
			_combatStart = null;
			if (Phase != null)
			{
				End();
			}

			// The last pull stays on the bar until the next countdown (or pull).
			var counting = Countdown > 0f;
			if (counting && !_counting)
			{
				PressCheck.Reset(plan);
			}

			_counting = counting;
			return;
		}

		_combatStart ??= DateTime.Now;
		if (plan.Sync.Count == 0 || (Phase == null && _severalBosses && !BossEngaged(plan)))
		{
			return;
		}

		TrackEnemies(plan);
		if (Phase == null)
		{
			Start(plan);
		}

		Sync(plan);
	}

	private static void Start(FightPlan plan)
	{
		// A later CombatStart row is a checkpoint (DSR wipes restart at Thordan): used when its boss is up and targetable.
		var row = 0;
		for (var i = 1; i < plan.Sync.Count; i++)
		{
			if (plan.Sync[i].Watch == "CombatStart" && Detect(plan.Sync[i], out _))
			{
				row = i;
			}
		}

		_lastSync = row;
		LastSync = plan.Sync[row].Name;
		LastDrift = 0f;
		PullStart = _combatStart ?? DateTime.Now;
		PressCheck.Reset(plan);
		ChangePhase(plan.Sync[row].Phase, PullStart);
		Svc.Log.Debug($"[Clock] start {Phase}");
	}

	private static void Sync(FightPlan plan)
	{
		ReleaseCastLock();
		for (var i = _lastSync + 1; i < plan.Sync.Count; i++)
		{
			var row = plan.Sync[i];
			var newPhase = row.Phase != Phase && row.Phase != plan.Sync[i - 1].Phase;
			if ((i > _lastSync + SyncLookahead && !newPhase) || ReturnBeforeDeparture(plan, i))
			{
				continue;
			}

			IBattleNpc? caster = null;
			var at = DateTime.Now;
			if (row.Watch == "Ability")
			{
				var hit = Abilities.FindIndex(a => (row.Oid == 0 || a.Oid == row.Oid) && row.ActionIds.Contains(a.Action));
				if (hit < 0)
				{
					continue;
				}

				at = Abilities[hit].At;
				_abilityFired = (Abilities[hit].Action, at);
				Abilities.Clear();
			}
			else if (!Detect(row, out caster))
			{
				continue;
			}

			if (caster != null)
			{
				_castLock = (caster.GameObjectId, CastingAction(caster));
			}

			LastSync = row.Name;
			LastDrift = row.Phase == Phase ? (float)(at - _phaseStart).TotalSeconds - row.Time : 0f;
			_lastSync = i;
			var start = at.AddSeconds(-row.Time);
			if (row.Phase != Phase)
			{
				ChangePhase(row.Phase, start);
			}

			_phaseStart = start;
			Svc.Log.Debug($"[Clock] '{row.Name}' -> {Phase} {row.Time:F1}s (drift {LastDrift:+0.0;-0.0}s)");
			break;
		}
	}

	private static void ChangePhase(string phase, DateTime start)
	{
		PressCheck.PhaseEnded(Phase, Time);
		Phase = phase;
		_phaseStart = start;
		PressCheck.PhaseStarted();
	}

	private static void End()
	{
		if (Phase != null && !Preview)
		{
			PressCheck.PhaseEnded(Phase, Time);
			PressCheck.PullEnded();
		}

		Phase = null;
		_lastSync = -1;
		_castLock = default;
		_abilityFired = default;
		SeenOids.Clear();
		TargetableIds.Clear();
		LeftAt.Clear();
		Abilities.Clear();
	}

	public static void Dispose()
	{
		Plan = null;
		Phase = null;
		Preview = false;
		_loadedKey = string.Empty;
		_nextCheck = DateTime.MinValue;
	}

	#region Loading

	/// <summary>Load again now (a plan, position or row was changed).</summary>
	public static void Reload()
	{
		_loadedKey = string.Empty;
		_nextCheck = DateTime.MinValue;
	}

	// Files are looked at every 2 seconds outside a pull, and never during one.
	private static void LoadPlan()
	{
		if ((Phase != null && !Preview) || DateTime.Now < _nextCheck)
		{
			return;
		}

		_nextCheck = DateTime.Now.AddSeconds(_severalBosses && FightActive() ? 0.25 : 2);
		try
		{
			var job = Preview ? _preview.Job : Player.Available ? Player.Job : Job.ADV;
			var folder = Preview ? _preview.Folder : FolderOf(PlanFiles.DutyOf(Svc.ClientState.TerritoryType));
			if (folder.Length == 0 || PartyPositions.RoleOf(job) == Role.None)
			{
				Plan = null;
				_loadedKey = string.Empty;
				return;
			}

			var planPath = PlanFiles.FindPlan(folder, job);
			var shared = PlanFiles.SharedPlan(folder, job, planPath);
			var key = $"{folder}|{job}|{planPath}|{shared?.Path}";
			var stamp = FightPlan.Stamp(folder, planPath, shared?.Path ?? string.Empty);
			if (key == _loadedKey && stamp == _stamp)
			{
				return;
			}

			Plan = FightPlan.Load(folder, job, planPath, shared?.Path ?? string.Empty, shared?.Action ?? string.Empty);
			_loadedKey = key;
			_stamp = stamp;
			PressCheck.Reset(Plan);
			Svc.Log.Information($"Loaded {Path.GetFileName(folder)} {job} '{Plan.PlanName}': {Plan.Rows.Count} actions, {Plan.Sync.Count} syncs");
		}
		catch (IOException ex)
		{
			Svc.Log.Warning($"Couldn't read the plan yet: {ex.Message}"); // open in an editor: tried again in 2 s
		}
	}

	private static string FolderOf(string duty)
	{
		_severalBosses = false;
		if (duty.Length == 0)
		{
			return string.Empty;
		}

		var found = PlanFiles.Folders().FindAll(f => f.Duty.Equals(duty, StringComparison.OrdinalIgnoreCase));
		_severalBosses = found.Count > 1 || found.Exists(static f => f.Half > 0);
		if (!_severalBosses)
		{
			return found.Count == 1 ? found[0].Path : string.Empty;
		}

		// One timeline per boss: the boss being fought, or standing there.
		foreach (var f in found)
		{
			foreach (var c in PlanFiles.ReadCsv(Path.Combine(f.Path, "timeline.csv")))
			{
				if (c.Length >= 5 && c[2] == "CombatStart")
				{
					if (IsThere(PlanFiles.UInt(c[4])))
					{
						return f.Path;
					}

					break;
				}
			}
		}

		// Another boss: there's no timeline for that one. Nobody yet, or any more: the one before, else the first.
		if (IsThere(0))
		{
			return string.Empty;
		}

		return found.Find(static f => f.Path == Plan?.Folder)?.Path ?? found[0].Path;
	}

	#endregion

	#region Watching the fight

	private static bool FightActive()
	{
		if (Svc.Condition[ConditionFlag.InCombat] || InFakeDeath())
		{
			return true;
		}

		foreach (var p in Svc.Party)
		{
			if (p.GameObject is ICharacter c && !c.IsDead && c.StatusFlags.HasFlag(StatusFlags.InCombat))
			{
				return true;
			}
		}

		return false;
	}

	private static bool InFakeDeath()
	{
		if (Preview || Phase == null || Plan is not { FakeDeaths.Count: > 0 } plan)
		{
			return false;
		}

		var next = plan.NextPhase(Phase);
		foreach (var (phase, start, end) in plan.FakeDeaths)
		{
			if ((phase == Phase && Time >= start - FakeDeathLead && Time <= end + FakeDeathTail) ||
				(phase == next && start <= FakeDeathLead + 3f && Time >= plan.PhaseEnd(Phase) - FakeDeathTail))
			{
				return true;
			}
		}

		return false;
	}

	// Any enemy ability going off, from its effect packet. The rest of a volley (one packet per target, or the next hits
	// of a multi-hit) doesn't fire the following rows.
	public static void OnEnemyAbility(uint oid, uint action)
	{
		if (Phase == null || Preview)
		{
			return;
		}

		var now = DateTime.Now;
		if (action == _abilityFired.Action && (now - _abilityFired.At).TotalSeconds < AbilityRefireSeconds)
		{
			_abilityFired.At = now;
			return;
		}

		_ = Abilities.RemoveAll(a => (now - a.At).TotalSeconds > AbilityKeepSeconds);
		Abilities.Add(new EnemyAbility(oid, action, now));
	}

	private static bool BossEngaged(FightPlan plan)
	{
		for (var i = 0; i < plan.Sync.Count; i++)
		{
			if ((i == 0 || plan.Sync[i].Watch == "CombatStart") && (plan.Sync[i].Oid == 0 || Engaged(plan.Sync[i].Oid)))
			{
				return true;
			}
		}

		return false;
	}

	// An enemy that can be attacked; 0 = any.
	private static bool IsThere(uint oid)
	{
		foreach (var npc in Enemies(oid))
		{
			if (npc.BattleNpcKind == BattleNpcSubKind.Combatant && npc.IsTargetable && !npc.IsDead)
			{
				return true;
			}
		}

		return false;
	}

	private static bool Engaged(uint oid)
	{
		foreach (var npc in Enemies(oid))
		{
			if (!npc.IsDead && (npc.TargetObject != null || npc.StatusFlags.HasFlag(StatusFlags.InCombat)))
			{
				return true;
			}
		}

		return false;
	}

	// A boss's Targetable row while the row where it leaves is still ahead too: it hasn't left yet, rather than being back.
	private static bool ReturnBeforeDeparture(FightPlan plan, int i)
	{
		var row = plan.Sync[i];
		if (row.Watch != "Targetable")
		{
			return false;
		}

		for (var j = _lastSync + 1; j < i; j++)
		{
			if (plan.Sync[j].Watch is "Untargetable" or "Gone" && plan.Sync[j].Oid == row.Oid && plan.Sync[j].Phase == row.Phase)
			{
				return true;
			}
		}

		return false;
	}

	private static bool Detect(SyncRow row, out IBattleNpc? caster)
	{
		caster = null;
		if (row.Oid == 0 && row.Watch != "CastStart")
		{
			return false;
		}

		if (row.Watch == "Gone")
		{
			if (!SeenOids.Contains(row.Oid))
			{
				return false;
			}

			foreach (var npc in Enemies(row.Oid))
			{
				if (!npc.IsDead && (npc.IsTargetable || npc.CurrentHp >= npc.MaxHp))
				{
					return false;
				}
			}

			return true;
		}

		foreach (var npc in Enemies(row.Oid))
		{
			switch (row.Watch)
			{
				case "CastStart" when CastingAction(npc) is var cast && cast != 0 && row.ActionIds.Contains(cast) &&
					!(npc.GameObjectId == _castLock.Id && cast == _castLock.Action):
					caster = npc;
					return true;
				case "CombatStart" or "Targetable" when npc.IsTargetable && !npc.IsDead:
					return true;
				case "Untargetable" when !npc.IsTargetable && !npc.IsDead && LeftAt.TryGetValue(npc.GameObjectId, out var at) &&
					(DateTime.Now - at).TotalSeconds < LeftKeepSeconds:
					_ = LeftAt.Remove(npc.GameObjectId);
					return true;
			}
		}

		return false;
	}

	// The cast that fired the last row can't fire another while it's still going.
	private static void ReleaseCastLock()
	{
		if (_castLock.Id == 0)
		{
			return;
		}

		foreach (var obj in Svc.Objects)
		{
			if (obj is IBattleNpc npc && npc.GameObjectId == _castLock.Id && CastingAction(npc) == _castLock.Action)
			{
				return;
			}
		}

		_castLock = default;
	}

	// Some valid bosses have no cast data for a few seconds, and Dalamud throws then: not casting.
	private static uint CastingAction(IBattleNpc npc)
	{
		try
		{
			return npc.IsCasting ? npc.CastActionId : 0;
		}
		catch (NullReferenceException)
		{
			return 0;
		}
	}

	// Oid 0 = any of them (a cast either boss can make). A boss that just despawned can still be listed with no object
	// behind it.
	private static IEnumerable<IBattleNpc> Enemies(uint oid)
	{
		foreach (var obj in Svc.Objects)
		{
			if (obj is IBattleNpc npc && npc.IsValid() && npc.Address != nint.Zero && (oid == 0 || npc.BaseId == oid))
			{
				yield return npc;
			}
		}
	}

	private static void TrackEnemies(FightPlan plan)
	{
		foreach (var obj in Svc.Objects)
		{
			if (obj is not IBattleNpc npc || !npc.IsValid() || npc.Address == nint.Zero)
			{
				continue;
			}

			if (!SeenOids.Contains(npc.BaseId))
			{
				if (!plan.Sync.Exists(s => s.Oid != 0 && s.Oid == npc.BaseId))
				{
					continue;
				}

				_ = SeenOids.Add(npc.BaseId);
			}

			if (npc.IsTargetable)
			{
				_ = TargetableIds.Add(npc.GameObjectId);
				_ = LeftAt.Remove(npc.GameObjectId);
			}
			else if (TargetableIds.Remove(npc.GameObjectId))
			{
				LeftAt[npc.GameObjectId] = DateTime.Now;
			}
		}
	}

	#endregion
}
