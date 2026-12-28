using Dalamud.Game;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using Lumina.Excel.Sheets;
using Action = Lumina.Excel.Sheets.Action;

namespace MitRhythm.Engine;

/// <summary>A row that moves the fight clock: something the boss does at a known time of a phase.</summary>
internal sealed record SyncRow(string Phase, string Name, string Watch, uint Oid, HashSet<uint> ActionIds, float Time);

// A duty's timeline with one job's plan on it.
internal sealed class FightPlan
{
	private const int MaxColumns = 3;

	// Plan rows that steer an auto-rotation rather than name an action (plans shared with XIVA can have them).
	private static readonly HashSet<string> NotActions = new(StringComparer.OrdinalIgnoreCase)
	{
		"Attack Order", "Spot Heal", "Ward Mode", "Top Up All", "Heal NPC", "Hold Combo", "Tank Stance",
	};

	/// <summary>Whether a plan row's action is one to use.</summary>
	public static bool IsAction(string name) => !NotActions.Contains(name) && !name.StartsWith("Keep:", StringComparison.OrdinalIgnoreCase);

	public string Folder { get; private init; } = string.Empty;
	public Job Job { get; private init; }
	public int Level { get; private init; } = 100;
	public string PlanPath { get; private init; } = string.Empty;
	public string SharedPath { get; private init; } = string.Empty;
	public List<SyncRow> Sync { get; } = [];
	public List<Mark> Marks { get; } = [];
	public List<Hit> Hits { get; } = [];
	public List<PlanRow> Rows { get; } = [];
	public List<string> Phases { get; } = [];

	/// <summary>Plan rows naming no action of this job, to tell the player about.</summary>
	public List<string> Unknown { get; } = [];

	// Object id -> name, for plan rows that go on one boss of several ("NPC:0x45A9").
	private readonly Dictionary<uint, string> _bosses = [];

	// The party "dies" by script: the clock goes on through it.
	public List<(string Phase, float Start, float End)> FakeDeaths { get; } = [];

	public string PlanName => PlanPath.Length == 0 ? string.Empty : PlanFiles.PlanLabel(PlanPath, Job);

	/// <summary>Changes when one of the files does.</summary>
	public static long Stamp(string dir, string plan, string shared)
	{
		static long Ticks(string p) => p.Length > 0 && File.Exists(p) ? File.GetLastWriteTimeUtc(p).Ticks : 0;
		return Ticks(Path.Combine(dir, "timeline.csv")) ^ (Ticks(plan) * 31) ^ (Ticks(shared) * 7);
	}

	public static FightPlan Load(string dir, Job job, string planPath, string sharedPath, string sharedAction)
	{
		var plan = new FightPlan { Folder = dir, Job = job, PlanPath = planPath, SharedPath = sharedPath, Level = PlanFiles.LevelOf(dir) };
		plan.ReadTimeline(Path.Combine(dir, "timeline.csv"));
		plan.ReadPlan(planPath, a => sharedPath.Length == 0 || !PlanFiles.IsShared(a, sharedAction));
		plan.ReadPlan(sharedPath, a => PlanFiles.IsShared(a, sharedAction), sharedAction);
		plan.Rows.Sort((a, b) =>
		{
			var c = plan.Phases.IndexOf(a.Phase).CompareTo(plan.Phases.IndexOf(b.Phase));
			return c != 0 ? c : a.Start.CompareTo(b.Start);
		});
		plan.FindHits();
		plan.Arrange();
		return plan;
	}

	/// <summary>The last thing known in a phase: about when the next one starts.</summary>
	public float PhaseEnd(string phase) => _phaseEnds.TryGetValue(phase, out var end) ? end : _phaseEnds[phase] = FindPhaseEnd(phase);

	private readonly Dictionary<string, float> _phaseEnds = [];

	private float FindPhaseEnd(string phase)
	{
		var end = 0f;
		foreach (var s in Sync)
		{
			end = s.Phase == phase ? MathF.Max(end, s.Time) : end;
		}

		foreach (var r in Rows)
		{
			end = r.Phase == phase ? MathF.Max(end, r.End) : end;
		}

		foreach (var m in Marks)
		{
			end = m.Phase == phase ? MathF.Max(end, m.End) : end;
		}

		return end;
	}

	public string? NextPhase(string phase)
	{
		var i = Phases.IndexOf(phase);
		return i >= 0 && i + 1 < Phases.Count ? Phases[i + 1] : null;
	}

	private void ReadTimeline(string path)
	{
		if (!File.Exists(path))
		{
			return;
		}

		foreach (var c in PlanFiles.ReadCsv(path))
		{
			if (c.Length < 8)
			{
				continue;
			}

			// Phase,Sync,Watch,Caster,OID,ActionIDs,Occurrence,PhaseTime,Targets,Amount,Hits,Type,...
			// In window rows the ActionIDs column is the end time; in Damage rows it's the kind of hit.
			var (phase, name, watch, time) = (c[0], c[1], c[2], PlanFiles.Float(c[7]));
			var until = MathF.Max(time, PlanFiles.Float(c[5]));
			var who = c.Length > 8 ? c[8] : string.Empty;
			if (!Phases.Contains(phase))
			{
				Phases.Add(phase);
			}

			switch (watch)
			{
				case "Damage":
					// "4@1.1" in Hits: it lands four times, 1.1 seconds apart.
					var times = (c.Length > 10 ? c[10] : string.Empty).Split('@');
					var on = who.ToUpperInvariant() switch
					{
						"TANK" or "TANKS" or "AGGRO1" or "AGGRO2" => HitOn.Tank,
						"MT" => HitOn.MainTank,
						"OT" => HitOn.OffTank,
						"NONTANKS" => HitOn.NonTanks,
						_ => HitOn.Party,
					};
					AddHits(new Mark(phase, name, on >= HitOn.Tank || c[5] == "Tankbuster" ? MarkKind.Tankbuster
						: c[5] == "Heavy" ? MarkKind.Heavy : MarkKind.Raidwide, time, time)
					{
						On = c[5] == "Tankbuster" && on < HitOn.Tank ? HitOn.Tank : on,
						Amount = c.Length > 9 ? PlanFiles.Float(c[9]) : 0f,
						Type = c.Length > 11 ? c[11] : string.Empty,
					}, (int)PlanFiles.Float(times[0]), times.Length > 1 ? PlanFiles.Float(times[1]) : 0f);
					break;
				case "Knockback":
					AddHits(new Mark(phase, name, MarkKind.Knockback, time, time), 1, 0f);
					break;
				case "Move":
					if (PartyPositions.Applies(who, Job))
					{
						Marks.Add(new Mark(phase, name, MarkKind.Move, time, until));
					}

					break;
				case "FakeDeath":
					FakeDeaths.Add((phase, time, until));
					Marks.Add(new Mark(phase, name, MarkKind.NoAction, time, until));
					break;
				case "NoAction":
					Marks.Add(new Mark(phase, name, MarkKind.NoAction, time, until));
					break;
				case "Potion":
					if (PartyPositions.Applies(who, Job))
					{
						Marks.Add(new Mark(phase, "Potion", MarkKind.Potion, time, until));
					}

					break;
				case "Downtime":
					// The ActionIDs column has jobs here, and Amount the seconds until something is back.
					if (PartyPositions.Applies(c[5], Job))
					{
						var back = c.Length > 9 ? PlanFiles.Float(c[9]) : 0f;
						Marks.Add(new Mark(phase, name, MarkKind.Downtime, time, time + back));
					}

					break;
				case "CombatStart" or "CastStart" or "Ability" or "Targetable" or "Untargetable" or "Gone":
					HashSet<uint> ids = [];
					foreach (var id in c[5].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
					{
						if (uint.TryParse(id, out var v))
						{
							_ = ids.Add(v);
						}
					}

					if (PlanFiles.UInt(c[4]) is > 0 and var oid)
					{
						_ = _bosses.TryAdd(oid, c[3]);
					}

					Sync.Add(new SyncRow(phase, name, watch, PlanFiles.UInt(c[4]), ids, time));
					if (watch == "CastStart")
					{
						Marks.Add(new Mark(phase, name, MarkKind.BossCast, time, time));
					}

					break;
			}
		}

		// At the same time: what does damage before what pushes.
		Hits.Sort((a, b) =>
		{
			var c = Phases.IndexOf(a.Mark.Phase).CompareTo(Phases.IndexOf(b.Mark.Phase));
			c = c != 0 ? c : a.Time.CompareTo(b.Time);
			return c != 0 ? c : a.Mark.Kind.CompareTo(b.Mark.Kind);
		});

		// A Downtime row with no length of its own ends when its phase's next Targetable row says the boss is back.
		for (var i = 0; i < Marks.Count; i++)
		{
			var m = Marks[i];
			if (m.Kind != MarkKind.Downtime || m.End > m.Start)
			{
				continue;
			}

			foreach (var s in Sync)
			{
				if (s.Phase == m.Phase && s.Watch == "Targetable" && s.Time > m.Start)
				{
					Marks[i] = m with { End = s.Time };
					break;
				}
			}
		}
	}

	private void AddHits(Mark mark, int count, float gap)
	{
		Marks.Add(mark);
		for (var i = 0; i < Math.Max(1, count); i++)
		{
			Hits.Add(new Hit(mark, mark.Start + (i * gap), i + 1));
		}
	}

	// What each action is there for. A party-wide one: hits on the party, and on the tanks only if there's no other. On the
	// enemy: both alike. On one player: that player's hits.
	private void FindHits()
	{
		var tank = PartyPositions.RoleOf(Job) == Role.Tank;
		var healer = PartyPositions.RoleOf(Job) == Role.Healer;
		var position = PartyPositions.OfPlan(PlanPath, Job) ?? PartyPositions.Get(Job); // the plan's: there may be none for the player's
		var (me, partner) = position == PartyPosition.MT ? (HitOn.MainTank, HitOn.OffTank) : (HitOn.OffTank, HitOn.MainTank);
		foreach (var phase in Phases)
		{
			var hits = Hits.FindAll(h => h.Mark.Phase == phase && h.Mark.Kind != MarkKind.Knockback);
			var pushes = Hits.FindAll(h => h.Mark.Phase == phase && h.Mark.Kind == MarkKind.Knockback);
			var party = hits.FindAll(static h => h.Mark.On < HitOn.Tank);
			var tanks = hits.FindAll(static h => h.Mark.On >= HitOn.Tank);
			var self = tanks.FindAll(h => h.Mark.On != partner);
			var coTank = tanks.FindAll(h => h.Mark.On != me);
			var both = party.FindAll(static h => h.Mark.On == HitOn.Party);
			Dictionary<string, PlanRow> before = [];
			foreach (var row in Rows)
			{
				if (row.Phase != phase)
				{
					continue;
				}

				row.FindHits(row.Effect switch
				{
					null => [],
					{ Kind: EffectKind.KnockbackImmunity } => [pushes],
					{ Reach: EffectReach.Enemy } => [hits],
					{ Reach: EffectReach.Party } => [party, tanks],
					_ when tank => row.Target == "OtherTank" ? [coTank, both] : row.Target == "TankWithAggro" ? [tanks, both] : [self, both],
					_ when healer && row.Target is not ("Self" or "LowHP") => [tanks, party],
					_ => [party],
				});
				if (row.Info != null && before.TryGetValue(row.Action, out var last))
				{
					row.NotBefore(last.Start + row.Info.Recast);
				}

				before[row.Action] = row;
			}
		}
	}

	// name: what this job calls the action, in a plan made for another.
	private void ReadPlan(string path, Func<string, bool> take, string? name = null)
	{
		if (path.Length == 0 || !File.Exists(path))
		{
			return;
		}

		foreach (var c in PlanFiles.ReadCsv(path))
		{
			if (c.Length < 4 || !take(c[3]) || !IsAction(c[3]))
			{
				continue;
			}

			if (!Phases.Contains(c[0]))
			{
				Phases.Add(c[0]);
			}

			var start = PlanFiles.Float(c[1]);
			var target = c.Length > 4 ? c[4] : string.Empty;
			var called = name ?? c[3];
			var action = ActionLookup.Find(called, Job);
			if (action == null && !Unknown.Contains(called))
			{
				Unknown.Add(called);
			}

			Rows.Add(new PlanRow
			{
				Phase = c[0],
				Start = start,
				End = MathF.Max(start + 0.5f, PlanFiles.Float(c[2])),
				Action = action?.Name ?? called,
				Target = target,
				Info = action,
				Effect = action == null ? null : Effects.Of(action.English, Level),
				Who = target switch
				{
					"Self" => "Self",
					"OtherTank" => "Co-tank",
					"TankWithAggro" => "Tank",
					"LowHP" => "Low HP",
					"Target" => "Target",
					_ when target.StartsWith("NPC:", StringComparison.Ordinal) => _bosses.GetValueOrDefault(PlanFiles.UInt(target[4..]), string.Empty),
					_ => string.Empty,
				},
				Optional = target.StartsWith("If", StringComparison.Ordinal),
				Key = $"{Path.GetFileName(Folder)}|{Path.GetFileName(path)}|{c[0]}|{c[1]}|{c[3]}",
			});
		}
	}

	// Rows that wait at the bar at the same time go side by side: each takes the first free column, and every row of such a
	// group is as wide as the group needs. Most are pressed long before their last moment, so that isn't waited for.
	private void Arrange()
	{
		static float Busy(PlanRow r) => MathF.Max(r.End, MathF.Min(r.Latest, r.Start + 5f));
		var from = 0;
		while (from < Rows.Count)
		{
			List<float> free = [];
			var end = Busy(Rows[from]);
			var i = from;
			for (; i < Rows.Count && Rows[i].Phase == Rows[from].Phase && (i == from || Rows[i].Start < end); i++)
			{
				var r = Rows[i];
				var column = free.FindIndex(f => f <= r.Start);
				if (column < 0 && free.Count < MaxColumns)
				{
					column = free.Count;
					free.Add(0f);
				}
				else if (column < 0)
				{
					column = free.IndexOf(free.Min());
				}

				r.Column = column;
				free[column] = Busy(r);
				end = MathF.Max(end, free[column]);
			}

			for (var j = from; j < i; j++)
			{
				Rows[j].Columns = free.Count;
			}

			from = i;
		}
	}
}

/// <summary>
/// An action by its name in plans. English = that name; Name = in the game's language. Cast and recast in seconds; the
/// recast is 0 for one with charges.
/// </summary>
internal sealed record PlanAction(uint Id, HashSet<uint> Ids, string English, string Name, uint Icon, bool Gcd, float Cast, float Recast);

// Plan action names (English) -> the job's action.
internal static class ActionLookup
{
	private const byte GcdGroup = 58;

	private static readonly Dictionary<(string, Job), PlanAction?> Cache = [];

	// English name -> actions, read once: the sheet is far too long to go through for every name.
	private static readonly Lazy<Dictionary<string, List<uint>>> ByName = new(ReadNames);

	/// <summary>Starts reading the names, so the first plan to load doesn't have to wait.</summary>
	public static void Prepare() => _ = Task.Run(static () => ByName.Value);

	private static Dictionary<string, List<uint>> ReadNames()
	{
		var map = new Dictionary<string, List<uint>>(StringComparer.OrdinalIgnoreCase);
		foreach (var a in Svc.Data.GetExcelSheet<Action>(ClientLanguage.English))
		{
			if (a.IsPvP || a.ClassJobLevel == 0 || a.Name.IsEmpty)
			{
				continue;
			}

			var name = a.Name.ExtractText();
			if (!map.TryGetValue(name, out var ids))
			{
				map[name] = ids = [];
			}

			ids.Add(a.RowId);
		}

		return map;
	}

	public static PlanAction? Find(string name, Job job)
	{
		var key = (name.ToUpperInvariant(), job);
		if (Cache.TryGetValue(key, out var known))
		{
			return known;
		}

		// Several actions can share a name (an enemy's or a pet's copy, the second press of Horoscope). The player's own
		// comes first; ninjutsu have none marked so, and there any of the job's copies counts (Ten Chi Jin has its own).
		Action? best = null;
		HashSet<uint> copies = [];
		var sheet = Svc.Data.GetExcelSheet<Action>(ClientLanguage.English);
		foreach (var id in ByName.Value.GetValueOrDefault(name) ?? [])
		{
			var a = sheet.GetRow(id);
			if (!Usable(a, job))
			{
				continue;
			}

			_ = copies.Add(a.RowId);
			if (best is not { } b || (a.IsPlayerAction && !b.IsPlayerAction))
			{
				best = a;
			}
		}

		PlanAction? found = null;
		if (best is { } action)
		{
			// Shown in the client's language.
			var local = Svc.Data.GetExcelSheet<Action>().GetRowOrDefault(action.RowId)?.Name.ExtractText();
			var english = action.Name.ExtractText();
			found = new PlanAction(action.RowId, action.IsPlayerAction ? [action.RowId] : copies, english,
				string.IsNullOrEmpty(local) ? english : local, action.Icon,
				action.CooldownGroup == GcdGroup || action.AdditionalCooldownGroup == GcdGroup,
				action.Cast100ms / 10f, action.MaxCharges > 1 ? 0f : action.Recast100ms / 10f);
		}

		Cache[key] = found;
		return found;
	}

	private static bool Usable(Action a, Job job)
	{
		if (a.ClassJobCategory.ValueNullable is not { } c)
		{
			return false;
		}

		return job switch
		{
			Job.PLD => c.PLD, Job.WAR => c.WAR, Job.DRK => c.DRK, Job.GNB => c.GNB,
			Job.WHM => c.WHM, Job.SCH => c.SCH, Job.AST => c.AST, Job.SGE => c.SGE,
			Job.MNK => c.MNK, Job.DRG => c.DRG, Job.NIN => c.NIN, Job.SAM => c.SAM, Job.RPR => c.RPR, Job.VPR => c.VPR,
			Job.BRD => c.BRD, Job.MCH => c.MCH, Job.DNC => c.DNC,
			Job.BLM => c.BLM, Job.SMN => c.SMN, Job.RDM => c.RDM, Job.PCT => c.PCT,
			_ => false,
		};
	}
}
