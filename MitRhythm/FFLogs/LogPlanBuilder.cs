using System.Globalization;

namespace MitRhythm.Logs;

internal sealed class LogSyncRow
{
	public double T;
	public string Name = string.Empty;
	public string Watch = string.Empty;
	public string Caster = string.Empty;
	public long Oid;
	public string Ids = string.Empty;
}

internal sealed class LogPlanRow
{
	public string Phase = "P1";
	public double Start;
	public double End;
	public string Action = string.Empty;
	public string Target = string.Empty;
	public string Note = string.Empty;

	// When it was used in the log (s from the pull), and where it starts on the log's clock once moved onto a timeline.
	public double Orig;
	public double Abs;

	public LogPlanRow Copy() => (LogPlanRow)MemberwiseClone();
}

internal sealed class LogCast
{
	public string Name = string.Empty;
	public double T;
	public double Ct;
	public bool Self;
	public bool Tank;
}

internal readonly record struct LogHit(double T, string Name);

/// <summary>
/// A hit for a new timeline. Amount: % of max HP before mitigation, 0 when it isn't known (an invulnerable tank). Count,
/// Gap: lands so often, this far apart.
/// </summary>
internal sealed record LogDamage(double T, string Name, string Targets, int Amount, string Type, int Count = 1, double Gap = 0)
{
	private const int BusterFrom = 80;
	private const int HeavyFrom = 120;

	internal const string All = "All";
	internal const string NonTanks = "NonTanks";

	internal bool OnTanks => Targets is "MT" or "OT" or "Tank" or "Tanks";

	/// <summary>What it is in a timeline's Damage row.</summary>
	public string Kind => OnTanks ? Amount is 0 or >= BusterFrom ? "Tankbuster" : "Light" : Amount >= HeavyFrom ? "Heavy" : "Light";
}

internal readonly record struct LogPhase(string Label, double Origin);

// Builds a pull's sync rows and each player's plan rows.
internal sealed class LogPlanBuilder
{
	internal readonly LogFight Fight;
	private readonly LogReport _report;
	private readonly int _levelSync;
	private readonly double _t0;

	// The job whose plan is being built.
	internal string Job = string.Empty;

	// Only the logger (and maybe a friend) were real players, e.g. Duty Support: party hits are guessed from hits on them.
	internal bool FewPlayers;

	internal readonly Dictionary<int, LogActor> Actors;
	internal readonly HashSet<int> Players;

	private List<LogEvent> _damageTaken = [];
	private List<LogEvent> _enemyCasts = [];
	private List<LogEvent> _enemyTargetability = [];
	private List<LogEvent> _enemyDeaths = [];
	private List<LogEvent> _friendlyCasts = [];
	private List<LogEvent> _friendlyDeaths = [];
	private List<LogEvent> _stanceBuffs = [];
	private List<LogEvent> _combatantInfo = [];
	private List<LogSyncRow>? _sync;

	internal LogPlanBuilder(LogFight fight, LogReport report, int levelSync)
	{
		Fight = fight;
		_report = report;
		_levelSync = levelSync;
		_t0 = fight.StartTime;
		Actors = ActorMap(report);
		Players = RealPlayers(Actors, fight);
	}

	internal async Task Load(FflogsApi api, string code, bool tanks, Action<string> status, CancellationToken ct)
	{
		status("Reading boss casts...");
		_enemyCasts = Sorted(await api.Events(code, Fight, "Casts", "Enemies", null, ct).ConfigureAwait(false));
		_enemyTargetability = Sorted(await api.Events(code, Fight, "All", "Enemies", "type = \"targetabilityupdate\"", ct).ConfigureAwait(false));
		_enemyDeaths = Sorted(await api.Events(code, Fight, "Deaths", "Enemies", null, ct).ConfigureAwait(false));
		status("Reading damage taken...");
		_damageTaken = Sorted(await api.Events(code, Fight, "DamageTaken", "Friendlies", null, ct, true).ConfigureAwait(false));
		status("Reading the party's casts...");
		_friendlyCasts = Sorted(await api.Events(code, Fight, "Casts", "Friendlies", null, ct).ConfigureAwait(false));
		if (!tanks)
		{
			return;
		}

		status("Reading tank stances...");
		List<string> ids = [];
		foreach (var id in LogRules.StanceBuffIds)
		{
			ids.Add(id.ToString(CultureInfo.InvariantCulture));
		}

		ids.Sort(StringComparer.Ordinal);
		_stanceBuffs = Sorted(await api.Events(code, Fight, "Buffs", "Friendlies", $"ability.id in ({string.Join(",", ids)})", ct).ConfigureAwait(false));
		_friendlyDeaths = Sorted(await api.Events(code, Fight, "Deaths", "Friendlies", null, ct).ConfigureAwait(false));
		_combatantInfo = await api.Events(code, Fight, "CombatantInfo", "Friendlies", null, ct).ConfigureAwait(false);
	}

	#region Players

	internal static Dictionary<int, LogActor> ActorMap(LogReport report)
	{
		// Same as a Python dict: a repeated ID keeps its first place and its last value.
		var map = new Dictionary<int, LogActor>();
		foreach (var a in report.Actors)
		{
			map[a.Id] = a;
		}

		return map;
	}

	// Real party members only (FFLogs also lists a "Multiple Players" limit break actor).
	internal static HashSet<int> RealPlayers(Dictionary<int, LogActor> actors, LogFight fight)
	{
		var players = new HashSet<int>();
		foreach (var id in fight.FriendlyPlayers)
		{
			if (actors.TryGetValue(id, out var a) && a.SubType is not (null or "LimitBreak" or "Unknown"))
			{
				_ = players.Add(id);
			}
		}

		return players;
	}

	/// <summary>[(job, actor)] for every player of the pull with a plan job, sorted by job.</summary>
	internal static List<(string Job, LogActor Actor)> PlanPlayers(Dictionary<int, LogActor> actors, HashSet<int> players)
	{
		List<(string Job, LogActor Actor)> found = [];
		foreach (var a in actors.Values)
		{
			if (a.Type == "Player" && a.SubType != null && LogRules.JobOfSubType.TryGetValue(a.SubType, out var job) &&
				players.Contains(a.Id))
			{
				found.Add((job, a));
			}
		}

		StableSort(found, static (a, b) =>
		{
			var c = string.CompareOrdinal(a.Job, b.Job);
			return c != 0 ? c : a.Actor.Id.CompareTo(b.Actor.Id);
		});
		return found;
	}

	/// <summary>'SGE', or 'SGE #1' / 'SGE #2' when the pull has two of the same job. No character names.</summary>
	internal static List<string> PlayerLabels(List<(string Job, LogActor Actor)> found)
	{
		var counts = new Dictionary<string, int>();
		foreach (var (job, _) in found)
		{
			counts[job] = counts.GetValueOrDefault(job) + 1;
		}

		var seen = new Dictionary<string, int>();
		List<string> labels = [];
		foreach (var (job, _) in found)
		{
			seen[job] = seen.GetValueOrDefault(job) + 1;
			labels.Add(counts[job] > 1 ? $"{job} #{seen[job]}" : job);
		}

		return labels;
	}

	private HashSet<int> TankIds()
	{
		var tanks = new HashSet<int>();
		foreach (var a in Actors.Values)
		{
			if (a.Type == "Player" && Players.Contains(a.Id) && a.SubType != null && LogRules.TankSubTypes.Contains(a.SubType))
			{
				_ = tanks.Add(a.Id);
			}
		}

		return tanks;
	}

	/// <summary>{actor id: "MT" / "OT"}: MT is the tank the boss auto-attacks first in the pull.</summary>
	internal Dictionary<int, string> TankSlots()
	{
		List<int> tanks = [];
		foreach (var a in Actors.Values)
		{
			if (a.Type == "Player" && Players.Contains(a.Id) && a.SubType != null && LogRules.TankSubTypes.Contains(a.SubType))
			{
				tanks.Add(a.Id);
			}
		}

		var result = new Dictionary<int, string>();
		if (tanks.Count == 0)
		{
			return result;
		}

		var first = tanks[0];
		foreach (var e in _damageTaken)
		{
			if (tanks.Contains(e.TargetId) && IsAutoAttack(e.AbilityId))
			{
				first = e.TargetId;
				break;
			}
		}

		foreach (var t in tanks)
		{
			result[t] = t == first ? "MT" : "OT";
		}

		return result;
	}

	/// <summary>[(actor id, slot)] for the players of these jobs who used this action (Feint: M1 / M2, Addle: R2 /
	/// FakeMelee): the first slot is the one with more uses, ties go to whoever used it first.</summary>
	internal List<(int Id, string Slot)> DpsSlots(string action, HashSet<string> jobs, string[] names)
	{
		var players = new HashSet<int>();
		foreach (var a in Actors.Values)
		{
			if (a.Type == "Player" && Players.Contains(a.Id) && a.SubType != null &&
				LogRules.JobOfSubType.TryGetValue(a.SubType, out var job) && jobs.Contains(job))
			{
				_ = players.Add(a.Id);
			}
		}

		var first = new Dictionary<int, double>();
		var count = new Dictionary<int, int>();
		List<int> order = [];
		foreach (var e in _friendlyCasts)
		{
			if (players.Contains(e.SourceId) && e.Type == "cast" && Ability(e.AbilityId) == action)
			{
				if (first.TryAdd(e.SourceId, e.Timestamp))
				{
					order.Add(e.SourceId);
				}

				count[e.SourceId] = count.GetValueOrDefault(e.SourceId) + 1;
			}
		}

		StableSort(order, (a, b) => count[a] != count[b] ? count[b].CompareTo(count[a]) : first[a].CompareTo(first[b]));
		List<(int Id, string Slot)> result = [];
		for (var i = 0; i < order.Count; i++)
		{
			result.Add((order[i], i < names.Length ? names[i] : $"{names[^1]}{i}"));
		}

		return result;
	}

	#endregion

	#region Party hits and sync rows

	private double Sec(double ts) => (ts - _t0) / 1000.0;

	internal string Ability(long gid) =>
		LogRules.Clean(_report.Abilities.TryGetValue(gid, out var name) && !string.IsNullOrEmpty(name) ? name : $"Unknown {gid}");

	private bool IsAutoAttack(long gid) => LogRules.AutoAttackNames.Contains(Ability(gid));

	// Party hits (only used to time mitigation rows): a hit that lands on at least half the party within 2s.
	internal List<LogHit> PartyHits()
	{
		int need;
		if (Players.Count >= 4)
		{
			need = (int)Math.Ceiling(Players.Count * 0.5);
		}
		else
		{
			// Only the logger (and maybe a friend) are real players: any hit on them counts.
			need = 1;
			FewPlayers = true;
		}

		var byAbility = new Dictionary<long, List<(double T, int Target)>>();
		foreach (var e in _damageTaken)
		{
			if ((e.Type != "damage" && e.Type != "calculateddamage") || e.Tick || !Players.Contains(e.TargetId) ||
				IsAutoAttack(e.AbilityId))
			{
				continue;
			}

			if (!byAbility.TryGetValue(e.AbilityId, out var list))
			{
				byAbility[e.AbilityId] = list = [];
			}

			list.Add((Sec(e.Timestamp), e.TargetId));
		}

		List<LogHit> hits = [];
		var targets = new HashSet<int>();
		foreach (var (gid, evs) in byAbility)
		{
			evs.Sort(static (a, b) => a.T != b.T ? a.T.CompareTo(b.T) : a.Target.CompareTo(b.Target));
			var clusterStart = 0d;
			var clusterSize = 0;
			targets.Clear();
			for (var i = 0; i <= evs.Count; i++)
			{
				var t = i < evs.Count ? evs[i].T : double.PositiveInfinity;
				if (clusterSize > 0 && t - clusterStart > 2.0)
				{
					if (targets.Count >= need)
					{
						hits.Add(new LogHit(clusterStart, Ability(gid)));
					}

					clusterSize = 0;
					targets.Clear();
				}

				if (i < evs.Count)
				{
					if (clusterSize == 0)
					{
						clusterStart = t;
					}

					clusterSize++;
					_ = targets.Add(evs[i].Target);
				}
			}
		}

		hits.Sort(static (a, b) => a.T != b.T ? a.T.CompareTo(b.T) : string.CompareOrdinal(a.Name, b.Name));
		return hits;
	}

	// The same attack on several players within this is one landing. Twice on one player that quickly is from two enemies at
	// once, and different attacks within Together (a stack and spreads, say) are one hit to live through.
	private const double SameLanding = 0.9;
	private const double AtOnce = 0.3;
	private const double Together = 0.5;

	// Landings of the same attack up to this far apart, at an even pace, are one row ("8@1.1").
	private const double RowGap = 2.5;

	// From the start of a cast to its hit, at most.
	private const double CastToHit = 12;
	private const double UnevenGap = 0.3;

	// What a hit does to be worth a row (% of max HP), all its landings together.
	private const int TankFrom = 40;
	private const int PartyFrom = 15;

	// More isn't damage any more (an invulnerable tank's, for one).
	private const int MostAmount = 999;

	private sealed class Landing(double t, string type)
	{
		public readonly double T = t;
		public string Type = type;
		public bool Immune;

		// How many players each attack in it hit, and what each player took (0: not known).
		public readonly Dictionary<string, int> Attacks = [];
		public readonly Dictionary<int, int> Amounts = [];

		// The two that hit the most.
		public string Name => string.Join(" + ", Attacks.OrderByDescending(static a => a.Value).ThenBy(static a => a.Key, StringComparer.Ordinal)
			.Take(2).Select(static a => a.Key));

		// Of the players it hit: the middle one, tanks only when nobody else was.
		public int Amount(HashSet<int> tanks)
		{
			List<int> all = [.. Amounts.Where(a => a.Value > 0 && !tanks.Contains(a.Key)).Select(static a => a.Value)];
			all = all.Count > 0 ? all : [.. Amounts.Values];
			all.Sort();
			return all[all.Count / 2];
		}
	}

	/// <summary>
	/// The hits of the pull for a new timeline's Damage rows, by the time they land: those on half the party or more, and
	/// big ones on the tanks. Smaller ones are mostly mistakes.
	/// </summary>
	internal List<LogDamage> DamageRows()
	{
		var tanks = TankIds();
		var slots = TankSlots();
		var need = Players.Count >= 4 ? (Players.Count + 1) / 2 : 1;
		List<LogDamage> rows = [];
		List<Landing> party = [];
		foreach (var landing in Landings())
		{
			// On fewer: only what the tanks took of it matters.
			if (landing.Amounts.Count < need || (tanks.Count > 0 && !landing.Amounts.Keys.Except(tanks).Any()))
			{
				List<int> hit = [.. landing.Amounts.Keys.Where(tanks.Contains)];
				if (hit.Count > 0 && hit.Max(id => landing.Amounts[id]) is var amount && (amount >= TankFrom || (amount == 0 && landing.Immune)))
				{
					rows.Add(new LogDamage(landing.T, landing.Name,
						tanks.Count == 1 ? "Tank" : hit.Count > 1 ? "Tanks" : slots.GetValueOrDefault(hit[0], "Tank"), amount, landing.Type));
					continue;
				}
			}

			if (party.Count == 0 || landing.T - party[^1].T > Together)
			{
				party.Add(landing);
				continue;
			}

			var last = party[^1];
			last.Type = last.Type == landing.Type ? last.Type : string.Empty;
			foreach (var (name, count) in landing.Attacks)
			{
				last.Attacks[name] = last.Attacks.GetValueOrDefault(name) + count;
			}

			foreach (var (id, amount) in landing.Amounts)
			{
				last.Amounts[id] = last.Amounts.GetValueOrDefault(id) + amount;
			}
		}

		foreach (var landing in party)
		{
			var count = landing.Amounts.Count;
			if (count < need)
			{
				continue;
			}

			// One missing was dead.
			var targets = count >= Players.Count - 1 ? LogDamage.All
				: tanks.Count > 0 && count == Players.Count - tanks.Count && !landing.Amounts.Keys.Any(tanks.Contains) ? LogDamage.NonTanks
				: count.ToString(CultureInfo.InvariantCulture);
			rows.Add(new LogDamage(landing.T, landing.Name, targets, landing.Amount(tanks), landing.Type));
		}

		StableSort(rows, static (a, b) => a.T.CompareTo(b.T));
		return JoinRows(rows).FindAll(static r => r.OnTanks || r.Amount * r.Count >= PartyFrom);
	}

	// By name: an attack can have several IDs.
	private List<Landing> Landings()
	{
		List<Landing> result = [];
		var open = new Dictionary<string, Landing>();
		foreach (var e in _damageTaken)
		{
			// Not what players do to themselves (Superbolide).
			if (e.Type != "damage" || e.Tick || (e.Unmitigated <= 0 && !e.Immune) || e.MaxHp <= 0 || !Players.Contains(e.TargetId) ||
				Players.Contains(e.SourceId) || IsAutoAttack(e.AbilityId))
			{
				continue;
			}

			var (t, name) = (Sec(e.Timestamp), Ability(e.AbilityId));
			if (name.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase))
			{
				if (CastBefore(t) is not { } cast)
				{
					continue;
				}

				name = cast;
			}

			if (!open.TryGetValue(name, out var landing) || t - landing.T > SameLanding ||
				(landing.Amounts.ContainsKey(e.TargetId) && t - landing.T > AtOnce))
			{
				result.Add(landing = open[name] = new Landing(t, _report.DamageTypes.GetValueOrDefault(e.AbilityId, string.Empty)));
			}

			landing.Immune |= e.Immune;
			landing.Attacks[name] = landing.Attacks.GetValueOrDefault(name) + 1;
			landing.Amounts[e.TargetId] = Math.Min(MostAmount,
				landing.Amounts.GetValueOrDefault(e.TargetId) + (int)Math.Round(100 * e.Unmitigated / e.MaxHp));
		}

		return result;
	}

	// Some attacks have no name of their own: the cast they come from has one.
	private string? CastBefore(double t) => SyncEvents().FindLast(r => r.Watch == "CastStart" && r.T < t && t - r.T < CastToHit)?.Name;

	private static List<LogDamage> JoinRows(List<LogDamage> rows)
	{
		List<LogDamage> result = [];
		foreach (var row in rows)
		{
			var i = result.FindLastIndex(r => r.Name == row.Name && r.Kind == row.Kind);
			if (i >= 0)
			{
				var last = result[i];
				var gap = row.T - last.T - ((last.Count - 1) * last.Gap);
				if (gap <= RowGap && (last.Count == 1 || Math.Abs(gap - last.Gap) <= UnevenGap))
				{
					result[i] = last with
					{
						Count = last.Count + 1,
						Gap = (row.T - last.T) / last.Count,
						Amount = Math.Max(last.Amount, row.Amount),
						Targets = last.Targets == row.Targets ? last.Targets : last.OnTanks ? "Tanks" : LogDamage.All,
					};
					continue;
				}
			}

			result.Add(row);
		}

		return result;
	}

	// Sync rows: the start of each enemy cast with a cast bar, plus the boss turning targetable / untargetable.
	internal List<LogSyncRow> SyncEvents()
	{
		if (_sync != null)
		{
			return _sync;
		}

		List<LogSyncRow> rows = [];
		var lastSeen = new Dictionary<string, double>();
		foreach (var e in _enemyCasts)
		{
			if (e.Type != "begincast" || e.Duration < LogRules.MinCast * 1000 ||
				!Actors.TryGetValue(e.SourceId, out var actor) || actor.GameId == 0 || actor.GameId >= LogRules.HelperIdFrom ||
				actor.Type == "Pet")
			{
				continue;
			}

			var t = Sec(e.Timestamp);
			var name = Ability(e.AbilityId);
			if (lastSeen.TryGetValue(name, out var seen) && t - seen < 1.0)
			{
				continue; // several copies of the boss (or a pair of bosses) starting the same cast
			}

			lastSeen[name] = t;
			rows.Add(new LogSyncRow
			{
				T = t,
				Name = name,
				Watch = "CastStart",
				Caster = LogRules.Clean(actor.Name),
				Oid = actor.GameId,
				Ids = e.AbilityId.ToString(CultureInfo.InvariantCulture),
			});
		}

		var lastState = new Dictionary<string, (string State, double T)>();
		foreach (var e in _enemyTargetability)
		{
			if (!Actors.TryGetValue(e.SourceId, out var actor) || actor.SubType != "Boss" || actor.GameId == 0)
			{
				continue;
			}

			var t = Sec(e.Timestamp);
			var state = e.Targetable ? "Targetable" : "Untargetable";
			var key = LogRules.Clean(actor.Name); // by name, so a boss pair (two OIDs) gives one row
			if ((lastState.TryGetValue(key, out var prev) && prev.State == state && t - prev.T < 1.0) ||
				(state == "Targetable" && t < 1.0))
			{
				continue;
			}

			lastState[key] = (state, t);
			rows.Add(new LogSyncRow
			{
				T = t,
				Name = $"{key} {(state == "Targetable" ? "appears" : "disappears")}",
				Watch = state,
				Caster = key,
				Oid = actor.GameId,
			});
		}

		StableSort(rows, static (a, b) => a.T.CompareTo(b.T));
		return _sync = rows;
	}

	// [(t, kind, oid, ability)] in time order for playing an existing timeline against the pull: enemy cast starts and
	// casts, targetable / untargetable, deaths, and "gone" at each enemy's last cast.
	internal List<LogReplayEvent> ReplayEvents()
	{
		List<LogReplayEvent> ev = [];
		var lastCast = new Dictionary<int, (double T, long Oid)>();
		foreach (var e in _enemyCasts)
		{
			if (!Actors.TryGetValue(e.SourceId, out var a) || a.GameId == 0)
			{
				continue;
			}

			var t = Sec(e.Timestamp);
			lastCast[e.SourceId] = (t, a.GameId);
			if (e.Type == "begincast")
			{
				ev.Add(new LogReplayEvent(t, "cast", a.GameId, e.AbilityId));
			}
			else if (e.Type == "cast")
			{
				ev.Add(new LogReplayEvent(t, "ability", a.GameId, e.AbilityId));
			}
		}

		foreach (var (t, oid) in lastCast.Values)
		{
			ev.Add(new LogReplayEvent(t + 0.1, "gone", oid, 0));
		}

		foreach (var e in _enemyTargetability)
		{
			if (Actors.TryGetValue(e.SourceId, out var a) && a.GameId != 0)
			{
				ev.Add(new LogReplayEvent(Sec(e.Timestamp), e.Targetable ? "targetable" : "untargetable", a.GameId, 0));
			}
		}

		foreach (var e in _enemyDeaths)
		{
			if (Actors.TryGetValue(e.TargetId, out var a) && a.GameId != 0)
			{
				ev.Add(new LogReplayEvent(Sec(e.Timestamp), "death", a.GameId, 0));
			}
		}

		StableSort(ev, static (a, b) => a.T.CompareTo(b.T));
		return ev;
	}

	internal (string Name, long Oid) Boss(List<LogSyncRow> sync)
	{
		List<LogActor> bosses = [];
		foreach (var a in Actors.Values)
		{
			if (a.SubType == "Boss" && a.GameId != 0)
			{
				bosses.Add(a);
			}
		}

		foreach (var r in sync)
		{
			foreach (var b in bosses)
			{
				if (b.GameId == r.Oid)
				{
					return (LogRules.Clean(b.Name), b.GameId);
				}
			}
		}

		if (bosses.Count > 0)
		{
			return (LogRules.Clean(bosses[0].Name), bosses[0].GameId);
		}

		return sync.Count > 0 ? (sync[0].Caster, sync[0].Oid) : (string.Empty, 0);
	}

	// Phases: P1 starts at the pull; later phases start at their first sync row after FFLogs' phase change.
	internal List<LogPhase> Phases(List<LogSyncRow> sync)
	{
		List<double> bounds = [];
		for (var i = 1; i < Fight.PhaseStarts.Count; i++)
		{
			bounds.Add(Sec(Fight.PhaseStarts[i]));
		}

		List<LogPhase> origins = [new("P1", 0d)];
		for (var i = 0; i < bounds.Count; i++)
		{
			var start = bounds[i];
			var end = i + 1 < bounds.Count ? bounds[i + 1] : double.PositiveInfinity;
			foreach (var r in sync)
			{
				if (start <= r.T && r.T < end)
				{
					origins.Add(new LogPhase($"P{origins.Count + 1}", r.T));
					break;
				}
			}
		}

		return origins;
	}

	internal static LogPhase PhaseOf(List<LogPhase> origins, double t)
	{
		var result = origins[0];
		foreach (var o in origins)
		{
			if (t >= o.Origin)
			{
				result = o;
			}
		}

		return result;
	}

	#endregion

	#region Plan rows

	internal List<LogCast> PlayerCasts(LogActor me)
	{
		var ids = new HashSet<int> { me.Id };
		foreach (var a in Actors.Values)
		{
			if (a.PetOwner == me.Id)
			{
				_ = ids.Add(a.Id);
			}
		}

		var wanted = LogRules.Planned[Job];
		var begins = new Dictionary<string, double>();
		var last = new Dictionary<string, double>();
		List<LogCast> casts = [];
		foreach (var e in _friendlyCasts)
		{
			if (!ids.Contains(e.SourceId))
			{
				continue;
			}

			var name = Ability(e.AbilityId);
			if (!wanted.Contains(name))
			{
				continue;
			}

			var t = Sec(e.Timestamp);
			if (e.Type == "begincast")
			{
				begins[name] = t;
				continue;
			}

			if (e.Type != "cast")
			{
				continue;
			}

			var gap = LogRules.RepeatGap.TryGetValue(name, out var g) ? g : LogRules.DefaultRepeatGap;
			if (last.TryGetValue(name, out var previous) && t - previous < gap)
			{
				continue;
			}

			last[name] = t;
			var start = begins.Remove(name, out var begun) ? begun : t;
			if (t - start > 5)
			{
				start = t;
			}

			_ = Actors.TryGetValue(e.TargetId, out var target);
			casts.Add(new LogCast
			{
				Name = name,
				T = start,
				Ct = t - start,
				Self = e.TargetId == me.Id,
				Tank = target?.SubType != null && LogRules.TankSubTypes.Contains(target.SubType),
			});
		}

		return casts;
	}

	private double MitDuration(string name) =>
		_levelSync is > 0 and < 98 && LogRules.ShortBefore98.TryGetValue(name, out var shortDuration)
			? shortDuration
			: LogRules.MitDuration[name];

	internal List<LogPlanRow> PlanRows(List<LogCast> casts, List<LogHit> hits, List<LogPhase> origins)
	{
		const double minW = 2.5, margin = 0.6;
		var w = LogRules.Window;
		if (LogRules.CasterJobs.Contains(Job))
		{
			w = Math.Max(w, LogRules.CasterWindow);
		}

		List<LogPlanRow> rows = [];
		foreach (var c in casts)
		{
			var (name, t, ct) = (c.Name, c.T, c.Ct);
			if (t < 0)
			{
				continue; // countdown actions are handled by the opener settings
			}

			var target = string.Empty;
			var note = string.Empty;
			if (name == "Adloquium")
			{
				var deployed = false;
				foreach (var d in casts)
				{
					if (d.Name == "Deployment Tactics" && d.T - t >= 0 && d.T - t <= 8)
					{
						deployed = true;
						break;
					}
				}

				if (!(c.Self && deployed))
				{
					continue; // single-target heal, not part of a deployment
				}

				target = "Self";
			}
			else if (name == "Protraction")
			{
				if (!c.Self)
				{
					continue; // tank help, the rotation handles it
				}

				target = "Self";
			}
			else if (name == "Deployment Tactics")
			{
				target = c.Self ? "Self" : string.Empty;
			}
			else if (name == "Excogitation")
			{
				if (!c.Tank)
				{
					continue;
				}

				target = "TankWithAggro";
			}
			else if (LogRules.PartnerActions.Contains(name))
			{
				target = c.Self ? "Self" : c.Tank ? "OtherTank" : "LowHP";
			}

			var gcdExtra = ct > 0.5 ? 1.0 : 0.0;
			double start = t, end = t + w + gcdExtra;
			if (LogRules.MitDuration.ContainsKey(name))
			{
				var dur = MitDuration(name);
				var landed = t + ct;
				List<LogHit> covered = [];
				foreach (var h in hits)
				{
					if (landed < h.T && h.T <= landed + dur)
					{
						covered.Add(h);
					}
				}

				if (covered.Count > 0)
				{
					end = Math.Min(end, covered[0].T - ct - margin);          // up before the first hit
					start = Math.Min(start, end - Math.Max(w, minW + 0.1));   // window over 2.5s
					while (covered.Count > 0 && end - (minW + 0.1) + ct + dur < covered[^1].T + margin)
					{
						covered.RemoveAt(covered.Count - 1);                   // can't reach that late hit any more
					}

					if (covered.Count > 0)
					{
						start = Math.Max(start, covered[^1].T + margin - ct - dur);
						if (end - start <= minW)
						{
							start = end - (minW + 0.1);
						}
					}

					note = HitNote(covered);
				}
				else
				{
					note = "no party hit while active";
				}
			}
			else
			{
				LogHit? before = null, after = null;
				foreach (var h in hits)
				{
					if (t - 10 <= h.T && h.T <= t)
					{
						before = h;
					}

					if (after == null && t < h.T && h.T <= t + ct + 8)
					{
						after = h;
					}
				}

				if (LogRules.PrecastGcds.Contains(name) && after is { } a)
				{
					target = "Precast";
					note = $"before {a.Name}";
				}
				else if (before is { } b)
				{
					note = $"after {b.Name}";
				}
				else if (after is { } a2)
				{
					note = $"before {a2.Name}";
				}
			}

			var phase = PhaseOf(origins, Math.Max(start, 0d));
			rows.Add(new LogPlanRow
			{
				Phase = phase.Label,
				Start = Math.Max(0d, start - phase.Origin),
				End = end - phase.Origin,
				Action = name,
				Target = target,
				Note = note,
				Orig = t,
			});
		}

		// Recitation / Protraction / Adloquium follow their Deployment if it was moved earlier.
		foreach (var d in rows)
		{
			if (d.Action != "Deployment Tactics")
			{
				continue;
			}

			var shift = d.Start - (d.Orig - PhaseOf(origins, d.Orig).Origin);
			if (shift >= 0)
			{
				continue;
			}

			foreach (var r in rows)
			{
				if (r.Action is "Recitation" or "Protraction" or "Adloquium" && r.Phase == d.Phase &&
					d.Orig - r.Orig >= 0 && d.Orig - r.Orig <= 12)
				{
					r.Start = Math.Max(0d, r.Start + shift);
					r.End += shift;
				}
			}
		}

		SortByPhase(rows);
		return rows;
	}

	internal static string HitNote(List<LogHit> covered)
	{
		if (covered.Count == 0)
		{
			return "too early for the next hit";
		}

		List<(string Name, int Count)> names = [];
		foreach (var h in covered)
		{
			if (names.Count > 0 && names[^1].Name == h.Name)
			{
				names[^1] = (h.Name, names[^1].Count + 1);
			}
			else
			{
				names.Add((h.Name, 1));
			}
		}

		List<string> parts = [];
		foreach (var (n, c) in names)
		{
			parts.Add(c == 1 ? n : $"{n} x{c}");
		}

		return "covers " + string.Join(" + ", parts);
	}

	// NIN: a ninjutsu whose mudras went in before a boss came back and that went off right after it did.
	internal List<LogPlanRow> DowntimeNinjutsuRows(LogActor me, List<LogSyncRow> sync, List<LogPhase> origins)
	{
		List<(double T, string Who)> appear = [];
		foreach (var r in sync)
		{
			if (r.Watch == "Targetable")
			{
				appear.Add((r.T, r.Caster));
			}
		}

		List<(double T, string Name)> mine = [];
		foreach (var e in _friendlyCasts)
		{
			if (e.SourceId == me.Id && e.Type == "cast")
			{
				mine.Add((Sec(e.Timestamp), Ability(e.AbilityId)));
			}
		}

		List<LogPlanRow> rows = [];
		for (var i = 0; i < mine.Count; i++)
		{
			var (t, name) = mine[i];
			if (!LogRules.Ninjutsu.Contains(name))
			{
				continue;
			}

			(double T, string Who)? back = null;
			foreach (var a in appear)
			{
				if (t - a.T >= 0 && t - a.T <= LogRules.DowntimeNinjutsuLate)
				{
					back = a;
					break;
				}
			}

			if (back is not { } boss)
			{
				continue;
			}

			double? first = null;
			for (var j = i - 1; j >= 0 && LogRules.Mudras.Contains(mine[j].Name) && t - mine[j].T <= 8; j--)
			{
				first = mine[j].T;
			}

			if (first is not { } firstMudra || firstMudra >= boss.T)
			{
				continue; // not prepared during the downtime (or a Ten Chi Jin)
			}

			var start = boss.T - LogRules.DowntimeMudraLead;
			var end = boss.T + LogRules.DowntimeNinjutsuLate;
			var phase = PhaseOf(origins, Math.Max(start, 0d));
			rows.Add(new LogPlanRow
			{
				Phase = phase.Label,
				Start = Math.Max(0d, start - phase.Origin),
				End = end - phase.Origin,
				Action = name,
				Note = $"downtime mudra, before {boss.Who} appears",
				Orig = t,
			});
		}

		return rows;
	}

	#endregion

	#region Tank stance

	private List<double> MyDeaths(LogActor me)
	{
		List<double> deaths = [];
		foreach (var e in _friendlyDeaths)
		{
			if (e.TargetId == me.Id)
			{
				deaths.Add(Sec(e.Timestamp));
			}
		}

		return deaths;
	}

	// [(t, on)] changes of my stance buff, starting at 0. A removal at a death isn't a change (it comes back on raise).
	private List<(double T, bool On)> StanceBuff(LogActor me)
	{
		List<LogEvent> mine = [];
		foreach (var e in _stanceBuffs)
		{
			if (e.TargetId == me.Id && e.Type is "applybuff" or "removebuff")
			{
				mine.Add(e);
			}
		}

		var deaths = MyDeaths(me);
		var startOn = false;
		if (mine.Count > 0)
		{
			startOn = mine[0].Type == "removebuff";
		}
		else
		{
			foreach (var e in _combatantInfo)
			{
				if (e.SourceId != me.Id)
				{
					continue;
				}

				if (e.Auras != null)
				{
					foreach (var aura in e.Auras)
					{
						startOn |= LogRules.StanceBuffIds.Contains(LogReport.Long(aura["ability"]));
					}
				}

				break;
			}
		}

		List<(double T, bool On)> changes = [(0d, startOn)];
		foreach (var e in mine)
		{
			var t = Sec(e.Timestamp);
			var on = e.Type == "applybuff";
			if (!on)
			{
				var atDeath = false;
				foreach (var d in deaths)
				{
					if (t - d >= -0.5 && t - d <= LogRules.StanceDeathWindow)
					{
						atDeath = true;
						break;
					}
				}

				if (atDeath)
				{
					continue;
				}
			}

			if (on != changes[^1].On)
			{
				changes.Add((Math.Max(t, 0d), on));
			}
		}

		return changes;
	}

	// [(t, enemy, tank)] in time order: who each enemy is hitting (auto-attacks on a tank) and Provokes.
	private List<(double T, int Enemy, int Holder)> Aggro(LogActor me)
	{
		var tanks = TankIds();
		_ = tanks.Add(me.Id);
		List<(double T, int Enemy, int Holder)> output = [];
		foreach (var e in _damageTaken)
		{
			if (e.Type == "damage" && tanks.Contains(e.TargetId) && IsAutoAttack(e.AbilityId) && Actors.ContainsKey(e.SourceId))
			{
				output.Add((Sec(e.Timestamp), e.SourceId, e.TargetId));
			}
		}

		foreach (var e in _friendlyCasts)
		{
			if (e.Type == "cast" && tanks.Contains(e.SourceId) && Ability(e.AbilityId) == "Provoke" && Actors.ContainsKey(e.TargetId))
			{
				output.Add((Sec(e.Timestamp), e.TargetId, e.SourceId));
			}
		}

		output.Sort(static (a, b) => a.T != b.T ? a.T.CompareTo(b.T) : a.Enemy != b.Enemy ? a.Enemy.CompareTo(b.Enemy) : a.Holder.CompareTo(b.Holder));
		return output;
	}

	private sealed class StanceRun
	{
		public double Start;
		public double End;
		public bool On;
		public List<(double T, string Name)> Names = [];
	}

	// Tank: "Tank Stance" On / Off rows covering the whole fight. On while an enemy is on me (its auto-attacks hit me, or
	// I Provoked it), Off while the co-tank holds the enemies and none is on me. When nothing is auto-attacking
	// (downtime, the pull, after a death) my stance buff in the log decides. Split at phase changes.
	internal List<LogPlanRow> StanceRows(LogActor me, List<LogPhase> origins)
	{
		var endOfFight = Sec(Fight.EndTime);
		var buff = StanceBuff(me);
		var hits = Aggro(me);
		var deaths = MyDeaths(me);

		// Per enemy: (from, to, holder) spans; an enemy that stops attacking for a while holds no one.
		var byEnemy = new Dictionary<int, List<(double T, int Holder)>>();
		foreach (var (t, enemy, holder) in hits)
		{
			if (!byEnemy.TryGetValue(enemy, out var list))
			{
				byEnemy[enemy] = list = [];
			}

			list.Add((t, holder));
		}

		var spans = new Dictionary<int, List<(double From, double To, int Holder)>>();
		var starts = new Dictionary<int, List<double>>();
		foreach (var (enemy, hs) in byEnemy)
		{
			List<(double From, double To, int Holder)> list = [];
			List<double> from = [];
			for (var i = 0; i < hs.Count; i++)
			{
				var (t, holder) = hs[i];
				var to = i + 1 < hs.Count && hs[i + 1].T - t <= LogRules.AggroGap ? hs[i + 1].T : t + LogRules.AutoAttackSeconds;
				list.Add((t, to, holder));
				from.Add(t);
			}

			spans[enemy] = list;
			starts[enemy] = from;
		}

		List<int> held = [], others = [];

		// True / False with the enemies that say so, null when no enemy is attacking anyone.
		bool? State(double t)
		{
			held.Clear();
			others.Clear();
			foreach (var d in deaths)
			{
				if (t - d >= 0 && t - d <= LogRules.StanceDeathWindow)
				{
					return null;
				}
			}

			foreach (var (enemy, ss) in spans)
			{
				var i = UpperBound(starts[enemy], t) - 1;
				if (i >= 0 && t < ss[i].To)
				{
					(ss[i].Holder == me.Id ? held : others).Add(enemy);
				}
			}

			return held.Count > 0 ? true : others.Count > 0 ? false : (bool?)null;
		}

		const double step = 0.1;
		List<StanceRun> runs = [];
		var now = 0d;
		while (now < endOfFight)
		{
			var state = State(now);
			bool on;
			List<int>? enemies = null;
			if (state is { } s)
			{
				on = s;
				enemies = s ? held : others;
			}
			else
			{
				on = buff[0].On;
				for (var k = buff.Count - 1; k >= 0; k--)
				{
					if (buff[k].T <= now + 1e-9)
					{
						on = buff[k].On;
						break;
					}
				}
			}

			StanceRun run;
			if (runs.Count > 0 && runs[^1].On == on)
			{
				run = runs[^1];
				run.End = now + step;
			}
			else
			{
				run = new StanceRun { Start = now, End = now + step, On = on };
				runs.Add(run);
			}

			if (enemies != null)
			{
				foreach (var e in enemies)
				{
					run.Names.Add((now, LogRules.Clean(Actors[e].Name ?? "enemy")));
				}
			}

			now = Math.Round(now + step, 1);
		}

		// A blip shorter than StanceMinRun (an auto-attack landing on the other tank mid swap) joins the run before it.
		List<StanceRun> merged = [];
		foreach (var r in runs)
		{
			if (merged.Count > 0 && (r.End - r.Start < LogRules.StanceMinRun || merged[^1].On == r.On))
			{
				merged[^1].End = r.End;
				if (merged[^1].On == r.On)
				{
					merged[^1].Names.AddRange(r.Names);
				}
			}
			else
			{
				merged.Add(r);
			}
		}

		for (var i = 1; i < merged.Count; i++)
		{
			var (prev, r) = (merged[i - 1], merged[i]);
			if (r.On && !prev.On)
			{
				var lead = Math.Max(0d, Math.Min(LogRules.StanceLead, prev.End - prev.Start - 1.0));
				prev.End -= lead;
				r.Start -= lead;
			}
		}

		List<double> bounds = [];
		foreach (var o in origins)
		{
			bounds.Add(o.Origin);
		}

		bounds.Add(endOfFight);
		List<LogPlanRow> rows = [];
		foreach (var r in merged)
		{
			for (var k = 0; k < origins.Count; k++)
			{
				var (label, origin) = origins[k];
				var a = Math.Max(r.Start, origin);
				var z = Math.Min(r.End, bounds[k + 1]);
				if (z - a < 1.0)
				{
					continue;
				}

				var who = new SortedSet<string>(StringComparer.Ordinal);
				foreach (var (t, n) in r.Names)
				{
					if (a <= t && t < z)
					{
						_ = who.Add(n);
					}
				}

				var names = string.Join(" + ", who);
				var note = names.Length > 0
					? (r.On ? $"holds {names}" : $"co-tank holds {names}")
					: (r.On ? "stance on" : "stance off");
				rows.Add(new LogPlanRow
				{
					Phase = label,
					Start = Math.Round(a - origin, 1),
					End = Math.Round(z - origin, 1),
					Action = "Tank Stance",
					Target = r.On ? "On" : "Off",
					Note = note,
					Orig = a,
				});
			}
		}

		return rows;
	}

	#endregion

	#region Helpers

	private static int UpperBound(List<double> sorted, double value)
	{
		int lo = 0, hi = sorted.Count;
		while (lo < hi)
		{
			var mid = (lo + hi) >> 1;
			if (sorted[mid] <= value)
			{
				lo = mid + 1;
			}
			else
			{
				hi = mid;
			}
		}

		return lo;
	}

	private static List<LogEvent> Sorted(List<LogEvent> events)
	{
		StableSort(events, static (a, b) => a.Timestamp.CompareTo(b.Timestamp));
		return events;
	}

	internal static int PhaseNumber(string phase) =>
		phase.Length > 1 && int.TryParse(phase.AsSpan(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

	internal static void SortByPhase(List<LogPlanRow> rows) =>
		StableSort(rows, static (a, b) =>
		{
			var c = PhaseNumber(a.Phase).CompareTo(PhaseNumber(b.Phase));
			return c != 0 ? c : a.Start.CompareTo(b.Start);
		});

	// List.Sort isn't stable; the Python tool's sorts are, and ties keep their order there.
	internal static void StableSort<T>(List<T> list, Comparison<T> compare)
	{
		if (list.Count < 2)
		{
			return;
		}

		var keyed = new (T Item, int Index)[list.Count];
		for (var i = 0; i < keyed.Length; i++)
		{
			keyed[i] = (list[i], i);
		}

		Array.Sort(keyed, (a, b) =>
		{
			var c = compare(a.Item, b.Item);
			return c != 0 ? c : a.Index.CompareTo(b.Index);
		});
		for (var i = 0; i < keyed.Length; i++)
		{
			list[i] = keyed[i].Item;
		}
	}

	#endregion
}

internal readonly record struct LogReplayEvent(double T, string Kind, long Oid, long Ability);
