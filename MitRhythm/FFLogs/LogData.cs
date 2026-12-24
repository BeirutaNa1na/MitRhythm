using Newtonsoft.Json.Linq;

namespace MitRhythm.Logs;

// What the FFLogs tab reads from a report: the pulls, the actors (player and pet names are never downloaded) and the
// ability names. 

/// <summary>A problem to show the player as it is (bad link, rejected login, no such pull ...).</summary>
internal sealed class LogImportException(string message) : Exception(message)
{
}

internal sealed class LogActor
{
	public int Id;

	// NPCs only: players and pets are fetched without their names.
	public string? Name;
	public string Type = string.Empty;
	public string? SubType;
	public long GameId;
	public int? PetOwner;
}

internal sealed record LogDungeonPull(int Id, string Name, double StartTime, double EndTime, bool Kill, long EncounterId);

internal sealed record LogFight
{
	public int Id { get; init; }
	public string Name { get; init; } = string.Empty;
	public long EncounterId { get; init; }
	public int Difficulty { get; init; }
	public bool Kill { get; init; }
	public double FightPercentage { get; init; }
	public double StartTime { get; init; }
	public double EndTime { get; init; }
	public List<int> FriendlyPlayers { get; init; } = [];
	public uint GameZoneId { get; init; }

	// FFLogs' phase changes (report time, sorted). None for a boss inside a dungeon run.
	public List<double> PhaseStarts { get; init; } = [];
	public List<LogDungeonPull> DungeonPulls { get; init; } = [];

	// A boss of a dungeon run (criterion, variant, dungeon): its number in the run. 0 for a normal pull.
	public int Boss { get; init; }
}

internal sealed class LogReport
{
	public string Title = string.Empty;
	public List<LogFight> Fights = [];
	public List<LogActor> Npcs = [];

	// NPCs, players and pets, in the report's order.
	public List<LogActor> Actors = [];
	public Dictionary<long, string> Abilities = [];

	/// <summary>Magic, Physical or Darkness, for the abilities that are one of those.</summary>
	public Dictionary<long, string> DamageTypes = [];

	internal static LogReport Parse(JObject report)
	{
		var result = new LogReport { Title = Str(report["title"]) };
		if (report["fights"] is JArray fights)
		{
			foreach (var token in fights)
			{
				if (token is JObject f)
				{
					result.Fights.Add(ParseFight(f));
				}
			}
		}

		if (report["masterData"] is JObject md)
		{
			foreach (var kind in (ReadOnlySpan<string>)["npcs", "players", "pets"])
			{
				if (md[kind] is not JArray actors)
				{
					continue;
				}

				foreach (var token in actors)
				{
					if (token is not JObject a)
					{
						continue;
					}

					var actor = new LogActor
					{
						Id = Int(a["id"]),
						Name = a["name"] is { Type: JTokenType.String } n ? (string?)n : null,
						Type = Str(a["type"]),
						SubType = a["subType"] is { Type: JTokenType.String } s ? (string?)s : null,
						GameId = Long(a["gameID"]),
						PetOwner = a["petOwner"] is { Type: JTokenType.Integer } p ? (int)p : null,
					};
					result.Actors.Add(actor);
					if (kind == "npcs")
					{
						result.Npcs.Add(actor);
					}
				}
			}

			if (md["abilities"] is JArray abilities)
			{
				foreach (var token in abilities)
				{
					if (token is JObject a)
					{
						result.Abilities[Long(a["gameID"])] = Str(a["name"]);
						if (Str(a["type"]) switch { "128" => "Physical", "1024" => "Magic", "32" => "Darkness", _ => null } is { } type)
						{
							result.DamageTypes[Long(a["gameID"])] = type;
						}
					}
				}
			}
		}

		return result;
	}

	private static LogFight ParseFight(JObject f)
	{
		List<int> friendly = [];
		if (f["friendlyPlayers"] is JArray players)
		{
			foreach (var p in players)
			{
				friendly.Add(Int(p));
			}
		}

		List<double> phases = [];
		if (f["phaseTransitions"] is JArray transitions)
		{
			foreach (var p in transitions)
			{
				phases.Add(Double(p["startTime"]));
			}

			phases.Sort();
		}

		List<LogDungeonPull> pulls = [];
		if (f["dungeonPulls"] is JArray dungeon)
		{
			foreach (var p in dungeon)
			{
				pulls.Add(new LogDungeonPull(Int(p["id"]), Str(p["name"]), Double(p["startTime"]), Double(p["endTime"]),
					Bool(p["kill"]), Long(p["encounterID"])));
			}
		}

		return new LogFight
		{
			Id = Int(f["id"]),
			Name = Str(f["name"]),
			EncounterId = Long(f["encounterID"]),
			Difficulty = Int(f["difficulty"]),
			Kill = Bool(f["kill"]),
			FightPercentage = Double(f["fightPercentage"]),
			StartTime = Double(f["startTime"]),
			EndTime = Double(f["endTime"]),
			FriendlyPlayers = friendly,
			GameZoneId = (uint)Long(f["gameZone"]?["id"]),
			PhaseStarts = phases,
			DungeonPulls = pulls,
		};
	}

	internal static string Str(JToken? t) => t is { Type: JTokenType.String } ? (string)t! : string.Empty;

	internal static int Int(JToken? t) => (int)Long(t);

	internal static long Long(JToken? t) => t?.Type switch
	{
		JTokenType.Integer => (long)t,
		JTokenType.Float => (long)(double)t,
		_ => 0,
	};

	internal static double Double(JToken? t) => t?.Type is JTokenType.Integer or JTokenType.Float ? (double)t : 0d;

	internal static bool Bool(JToken? t) => t?.Type switch
	{
		JTokenType.Boolean => (bool)t,
		JTokenType.Integer => (long)t != 0,
		_ => false,
	};
}

internal sealed class LogEvent
{
	public double Timestamp;
	public string Type = string.Empty;

	// -1 when the event has none.
	public int SourceId = -1;
	public int TargetId = -1;
	public long AbilityId;
	public bool Tick;
	public double Duration;
	public bool Targetable;

	// Damage: before mitigation and shields, and what the player hit has at most (only when asked for).
	public double Unmitigated;
	public double MaxHp;
	public bool Immune;

	// CombatantInfo: the statuses the player had as the pull started.
	public JArray? Auras;

	private const int ImmuneHit = 10;

	// FFLogs leaves it out when shields took the whole hit.
	private static double BeforeMitigation(JObject o)
	{
		var full = LogReport.Double(o["unmitigatedAmount"]);
		var multiplier = LogReport.Double(o["multiplier"]);
		return full > 0 ? full : (LogReport.Double(o["amount"]) + LogReport.Double(o["absorbed"])) / (multiplier > 0 ? multiplier : 1);
	}

	internal static LogEvent From(JObject o) => new()
	{
		Timestamp = LogReport.Double(o["timestamp"]),
		Type = LogReport.Str(o["type"]),
		SourceId = o["sourceID"] is { Type: JTokenType.Integer } s ? (int)s : -1,
		TargetId = o["targetID"] is { Type: JTokenType.Integer } t ? (int)t : -1,
		AbilityId = LogReport.Long(o["abilityGameID"]),
		Tick = LogReport.Bool(o["tick"]),
		Duration = LogReport.Double(o["duration"]),
		Targetable = LogReport.Bool(o["targetable"]),
		Unmitigated = BeforeMitigation(o),
		MaxHp = LogReport.Double(o["targetResources"]?["maxHitPoints"]),
		Immune = LogReport.Int(o["hitType"]) == ImmuneHit,
		Auras = o["auras"] as JArray,
	};
}
