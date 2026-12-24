using ECommons.DalamudServices;
using Lumina.Excel.Sheets;

namespace MitRhythm.Logs;

// Which actions a log plan takes from each job, how long mitigation lasts, and how a pull's duty is named
// (tables shared with XIVA).
internal static class LogRules
{
	internal static readonly Dictionary<string, string> Jobs = new()
	{
		["SGE"] = "Sage", ["WHM"] = "WhiteMage", ["AST"] = "Astrologian", ["SCH"] = "Scholar",
		["VPR"] = "Viper", ["DRG"] = "Dragoon", ["RPR"] = "Reaper", ["SAM"] = "Samurai", ["MNK"] = "Monk", ["NIN"] = "Ninja",
		["RDM"] = "RedMage", ["BLM"] = "BlackMage", ["SMN"] = "Summoner", ["PCT"] = "Pictomancer",
		["BRD"] = "Bard", ["MCH"] = "Machinist", ["DNC"] = "Dancer",
		["PLD"] = "Paladin", ["WAR"] = "Warrior", ["DRK"] = "DarkKnight", ["GNB"] = "Gunbreaker",
	};

	// FFLogs subType ("Sage") -> job ("SGE").
	internal static readonly Dictionary<string, string> JobOfSubType = Invert(Jobs);

	internal static readonly HashSet<string> TankJobs = ["PLD", "WAR", "DRK", "GNB"];
	internal static readonly HashSet<string> MeleeJobs = ["VPR", "DRG", "RPR", "SAM", "MNK", "NIN"];
	internal static readonly HashSet<string> CasterJobs = ["RDM", "BLM", "SMN", "PCT"];
	internal static readonly HashSet<string> TankSubTypes = ["Paladin", "Warrior", "DarkKnight", "Gunbreaker"];

	// Shared mitigation profiles (<slot>.<action>.plan.csv): the player with more uses gets the first slot.
	internal static readonly string[] FeintSlots = ["M1", "M2"];
	internal static readonly string[] AddleSlots = ["R2", "FakeMelee"];

	// Casters often can't weave for a while, so their windows are wider (still up before the first hit they cover).
	internal const double CasterWindow = 6.0;

	// Actions that can go on the co-tank (or anyone): the plan row's Target says who, from the log.
	internal static readonly HashSet<string> PartnerActions =
		["Intervention", "Nascent Flash", "Heart of Corundum", "Heart of Stone", "The Blackest Night", "Oblation", "Shirk"];

	// Tank stance buffs: FFLogs status ID + 1000000 (Iron Will 79, Defiance 91, Grit 743, Royal Guard 1833).
	internal static readonly HashSet<long> StanceBuffIds = [1000079, 1000091, 1000743, 1001833];
	internal const double AggroGap = 600.0;           // aggro stays with the last tank hit until that enemy hits again
	internal const double AutoAttackSeconds = 3.0;    // how long one auto-attack (or Provoke) counts as holding
	internal const double StanceDeathWindow = 2.0;    // a stance removed this soon after a death isn't an Off
	internal const double StanceLead = 3.0;           // an On run starts this much early, so the stance is up before the pickup
	internal const double StanceMinRun = 5.0;         // shorter On / Off runs join the run before them

	// The actions the built-in plans schedule, per job (everything else is left to the rotation). The tanks' big
	// mitigation is listed under both names: Guardian, or Sentinel in a duty synced below level 92 (same for the others).
	// So are the actions a level 80 duty (TEA) still has the older version of: Holy Sheltron / Sheltron, Bloodwhetting /
	// Raw Intuition, Heart of Corundum / Heart of Stone, Tengentsu / Third Eye, Medica III / Medica II, Helios Conjunction /
	// Aspected Helios.
	internal static readonly Dictionary<string, HashSet<string>> Planned = new()
	{
		["SCH"] = ["Whispering Dawn", "Fey Illumination", "Fey Blessing", "Consolation", "Summon Seraph", "Seraphism",
			"Sacred Soil", "Expedient", "Indomitability", "Concitation", "Recitation", "Protraction",
			"Adloquium", "Deployment Tactics", "Excogitation"],
		["SGE"] = ["Kerachole", "Physis II", "Panhaima", "Holos", "Zoe", "Philosophia", "Ixochole"],
		["WHM"] = ["Afflatus Rapture", "Plenary Indulgence", "Asylum", "Temperance", "Divine Caress", "Medica III", "Medica II",
			"Liturgy of the Bell", "Cure III"],
		["AST"] = ["Earthly Star", "Collective Unconscious", "Helios Conjunction", "Aspected Helios", "Celestial Opposition", "Horoscope",
			"Sun Sign", "Neutral Sect", "Macrocosmos", "Lightspeed"],
		["VPR"] = ["Feint"],
		["DRG"] = ["Feint"],
		["RPR"] = ["Feint", "Arcane Crest"],
		["SAM"] = ["Feint", "Tengentsu", "Third Eye", "Meditate"],
		["MNK"] = ["Feint", "Mantra", "Riddle of Earth"],
		["NIN"] = ["Feint", "Shade Shift"],
		["RDM"] = ["Addle", "Magick Barrier"],
		["BLM"] = ["Addle", "Ley Lines", "Triplecast", "Manaward"],
		["SMN"] = ["Addle"],
		["PCT"] = ["Addle", "Tempera Grassa"],
		["BRD"] = ["Troubadour", "Nature's Minne", "Mage's Ballad", "Army's Paeon", "The Wanderer's Minuet"],
		["MCH"] = ["Tactician", "Dismantle", "Automaton Queen", "Queen Overdrive"],
		["DNC"] = ["Shield Samba", "Curing Waltz", "Improvisation"],
		["PLD"] = ["Divine Veil", "Holy Sheltron", "Sheltron", "Intervention", "Guardian", "Sentinel", "Bulwark", "Rampart", "Reprisal",
			"Passage of Arms", "Hallowed Ground", "Provoke", "Shirk"],
		["WAR"] = ["Shake It Off", "Damnation", "Vengeance", "Thrill of Battle", "Bloodwhetting", "Raw Intuition", "Nascent Flash", "Rampart",
			"Reprisal", "Holmgang", "Provoke", "Shirk"],
		["DRK"] = ["Dark Missionary", "Shadowed Vigil", "Shadow Wall", "Dark Mind", "The Blackest Night", "Oblation", "Rampart",
			"Reprisal", "Living Dead", "Provoke", "Shirk"],
		["GNB"] = ["Heart of Light", "Great Nebula", "Nebula", "Camouflage", "Heart of Corundum", "Heart of Stone", "Rampart", "Reprisal",
			"Superbolide", "Provoke", "Shirk"],
	};

	/// <summary>FFLogs doesn't translate every one.</summary>
	internal static readonly HashSet<string> AutoAttackNames = new(StringComparer.OrdinalIgnoreCase)
	{
		"Attack", "Attacke", "Attaque", "攻撃", "攻击", "공격",
	};

	// Mitigation / shields and how long they last (s): these rows are timed to be up before the first hit they cover
	// and still up for the last one.
	internal static readonly Dictionary<string, double> MitDuration = new()
	{
		["Sacred Soil"] = 15, ["Expedient"] = 20, ["Fey Illumination"] = 20, ["Concitation"] = 30, ["Consolation"] = 30,
		["Deployment Tactics"] = 30,
		["Kerachole"] = 15, ["Panhaima"] = 15, ["Holos"] = 20,
		["Temperance"] = 20, ["Divine Caress"] = 10, ["Liturgy of the Bell"] = 20,
		["Collective Unconscious"] = 5, ["Sun Sign"] = 15, ["Macrocosmos"] = 15,
		["Feint"] = 15, ["Riddle of Earth"] = 10, ["Tengentsu"] = 4, ["Third Eye"] = 4, ["Shade Shift"] = 20, ["Arcane Crest"] = 5,
		["Addle"] = 15, ["Magick Barrier"] = 10, ["Manaward"] = 20, ["Tempera Grassa"] = 10,
		["Troubadour"] = 15, ["Shield Samba"] = 15, ["Tactician"] = 15, ["Dismantle"] = 10,
		["Divine Veil"] = 30, ["Shake It Off"] = 30, ["Dark Missionary"] = 15, ["Heart of Light"] = 15, ["Reprisal"] = 15,
	};

	// Before level 98 (duties synced lower, e.g. DSR, TOP) these last 10s, not 15s.
	internal static readonly Dictionary<string, double> ShortBefore98 = new() { ["Feint"] = 10, ["Addle"] = 10, ["Reprisal"] = 10 };

	// Group GCD heals that get Target 'Precast' when cast right before a party hit.
	internal static readonly HashSet<string> PrecastGcds = ["Medica III", "Medica II", "Helios Conjunction", "Aspected Helios", "Cure III"];

	// NIN downtime mudra rows: a ninjutsu prepared before a boss turns targetable. The row opens this long before it
	// turns targetable and stays open this long after.
	internal static readonly HashSet<string> Ninjutsu =
		["Fuma Shuriken", "Katon", "Raiton", "Hyoton", "Huton", "Doton", "Suiton", "Goka Mekkyaku", "Hyosho Ranryu"];
	internal static readonly HashSet<string> Mudras = ["Ten", "Chi", "Jin"];
	internal const double DowntimeMudraLead = 5.0;
	internal const double DowntimeNinjutsuLate = 2.0;

	// Same action logged again within this many seconds = one press (bell procs, pet copies ...).
	internal static readonly Dictionary<string, double> RepeatGap = new() { ["Liturgy of the Bell"] = 25.0, ["Earthly Star"] = 9.0 };
	internal const double DefaultRepeatGap = 1.5;

	// Enemy IDs this high are invisible helpers; the game never shows them as casters to sync on.
	internal const long HelperIdFrom = 1_000_000;
	internal const int SavageDifficulty = 101;

	// Same as the plugin: a sync row is only looked for this many rows past the last one that fired.
	internal const int SyncLookahead = 4;
	internal const double PullPresentSeconds = 10.0;
	internal const double AbilityRefireSeconds = 3.0;
	internal static readonly HashSet<string> SyncWatches = ["CombatStart", "CastStart", "Ability", "Targetable", "Untargetable", "Gone"];

	internal const double MinCast = 2.0;  // shortest boss cast bar that becomes a sync row (s)
	internal const double Window = 3.0;   // plan window length (s)
	internal const string DraftSuffix = "Test";

	// Known duties: (keyword in the FFLogs fight name, savage only?, duty name for '# Duty:', folder).
	private static readonly (string Keyword, bool Savage, string Duty, string Folder)[] KnownDuties =
	[
		("vamp fatale", true, "AACHeavyweightM1Savage", "M9S Vamp Fatale"),
		("red hot", true, "AACHeavyweightM2Savage", "M10S The Xtremes"),
		("deep blue", true, "AACHeavyweightM2Savage", "M10S The Xtremes"),
		("tyrant", true, "AACHeavyweightM3Savage", "M11S The Tyrant"),
		("lindwurm ii", true, "AACHeavyweightM4Savage", "M12SP2 Lindwurm II"),
		("lindwurm", true, "AACHeavyweightM4Savage", "M12SP1 Lindwurm"),
		("futures rewritten", false, "FuturesRewrittenUltimate", "FuturesRewrittenUltimate"),
		("dancing mad", false, "DancingMadUltimate", "DancingMadUltimate"),
		("omega protocol", false, "TheOmegaProtocolUltimate", "TheOmegaProtocolUltimate"),
		("dragonsong", false, "DragonsongsRepriseUltimate", "DragonsongsRepriseUltimate"),
		("epic of alexander", false, "TheEpicofAlexanderUltimate", "TheEpicofAlexanderUltimate"),
		("weapon's refrain", false, "TheWeaponsRefrainUltimate", "TheWeaponsRefrainUltimate"),
		("unending coil", false, "TheUnendingCoilofBahamutUltimate", "TheUnendingCoilofBahamutUltimate"),
	];

	// FFLogs calls both halves of M12S "Lindwurm": only the encounter tells them apart.
	private const long LindwurmIIEncounter = 105;

	/// <summary>Whether a timeline folder is for the other half of a duty fought as two bosses. Mine: this half's folder.</summary>
	internal static bool IsOtherHalf(string folder, string duty, string mine) =>
		!folder.StartsWith(mine, StringComparison.OrdinalIgnoreCase) &&
		Array.Exists(KnownDuties, k => k.Duty == duty && k.Folder != mine && folder.StartsWith(k.Folder, StringComparison.OrdinalIgnoreCase));

	/// <summary>A duty from the game's data: its Duty Finder name, expansion and category folders, level sync (0 = none).</summary>
	internal sealed record DutyInfo(string Name, string Expansion, string Category, int LevelSync);

	// From the game's own sheets. Call on the
	// framework thread.
	internal static DutyInfo? LookUpDuty(uint territoryId)
	{
		if (territoryId == 0 || !Svc.Data.GetExcelSheet<TerritoryType>(Dalamud.Game.ClientLanguage.English).TryGetRow(territoryId, out var territory) ||
			territory.ContentFinderCondition.ValueNullable is not { } cfc)
		{
			return null;
		}

		var name = cfc.Name.ExtractText();
		if (string.IsNullOrEmpty(name))
		{
			return null;
		}

		var expansion = territory.ExVersion.ValueNullable?.Name.ExtractText();
		return new DutyInfo(name, Clean(string.IsNullOrEmpty(expansion) ? "Other" : expansion),
			Clean(Engine.PlanFiles.Category(cfc, name)), cfc.ClassJobLevelSync);
	}

	/// <summary>(duty for '# Duty:', folder name, guessed) of a pull, like the Python tool.</summary>
	internal static (string Duty, string Folder, bool Guessed) DutyFor(LogFight fight, DutyInfo? info)
	{
		var name = fight.EncounterId == LindwurmIIEncounter ? "lindwurm ii" : fight.Name.ToLowerInvariant();
		(string Keyword, bool Savage, string Duty, string Folder)? known = null;
		foreach (var k in KnownDuties)
		{
			if (name.Contains(k.Keyword, StringComparison.Ordinal) && (!k.Savage || fight.Difficulty == SavageDifficulty))
			{
				known = k;
				break;
			}
		}

		if (info != null)
		{
			string folder;
			if (known is { } kd)
			{
				folder = kd.Folder;
			}
			else
			{
				folder = Clean(char.ToUpperInvariant(info.Name[0]) + info.Name[1..]);
				// A duty with several bosses fought as separate pulls: keep them in separate folders.
				if (fight.Boss > 0)
				{
					folder += $" - {fight.Boss} {Clean(fight.Name)}";
				}
				else if (!Normalize(info.Name).Contains(Normalize(fight.Name), StringComparison.OrdinalIgnoreCase))
				{
					folder += $" - {Clean(fight.Name)}";
				}
			}

			return (Normalize(info.Name), folder, false);
		}

		if (known is { } k2)
		{
			return (k2.Duty, k2.Folder, false);
		}

		// No game data for this zone: guess from the fight alone.
		var savage = fight.Difficulty == SavageDifficulty ? " Savage" : string.Empty;
		return (Normalize(fight.Name + savage), Clean(fight.Name), true);
	}

	internal static string Normalize(string name) => Engine.PlanFiles.Normalize(name);

	internal const int PlanNameLength = 40;

	// A plan name typed on the FFLogs tab, as it goes into the file names: "MT (Static).WAR.plan.csv". No brackets, dots or
	// commas (they'd break the name in brackets the plugin reads back), nor characters Windows refuses.
	internal static string CleanPlanName(string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return string.Empty;
		}

		var invalid = Path.GetInvalidFileNameChars();
		var sb = new System.Text.StringBuilder(name.Length);
		foreach (var ch in name)
		{
			_ = sb.Append(ch is '(' or ')' or '.' or ',' || Array.IndexOf(invalid, ch) >= 0 ? ' ' : ch);
		}

		var cleaned = Clean(sb.ToString());
		return cleaned.Length > PlanNameLength ? cleaned[..PlanNameLength].TrimEnd() : cleaned;
	}

	// The plugin's CSV reader has no quoting: keep commas out of names, and squash whitespace.
	internal static string Clean(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}

		var sb = new System.Text.StringBuilder(text.Length);
		var space = false;
		foreach (var ch in text)
		{
			if (ch == ',' || char.IsWhiteSpace(ch))
			{
				space = sb.Length > 0;
				continue;
			}

			if (space)
			{
				_ = sb.Append(' ');
				space = false;
			}

			_ = sb.Append(ch);
		}

		return sb.ToString();
	}

	private static Dictionary<string, string> Invert(Dictionary<string, string> map)
	{
		var result = new Dictionary<string, string>();
		foreach (var (k, v) in map)
		{
			result[v] = k;
		}

		return result;
	}
}
