using Dalamud.Game;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using Lumina.Excel.Sheets;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MitRhythm.Engine;

/// <summary>
/// A timeline folder: what the duty is called, which of its bosses it's for when it's fought as two (1 or 2, else 0), the
/// picture the Duty Finder has for it, and what's planned for whom.
/// </summary>
internal sealed record DutyFolder(string Path, string Folder, string Duty, int Half, string Name, string Short, string Expansion,
	uint ExpansionOrder, string Category, uint Order, uint Image, bool Own, PlannedJobs Plans)
{
	/// <summary>Whether another timeline is for the same boss, so that only one of them is used.</summary>
	public bool SameBoss(DutyFolder other) =>
		Duty.Equals(other.Duty, StringComparison.OrdinalIgnoreCase) && (Half == other.Half || Half == 0 || other.Half == 0);
}

/// <summary>
/// The jobs a fight has something planned for. Files: each job's own plan files. OwnPlan: the jobs with more in those than
/// what their whole role has (Feint, Addle, the ranged's party mitigation). Shared: the roles that have that. Sheets: the
/// mit sheets there are times from. RangedPositions: a second physical ranged has other times than the first.
/// </summary>
internal sealed record PlannedJobs(Dictionary<Job, List<string>> Files, HashSet<Job> OwnPlan, HashSet<Role> Shared, HashSet<MitSheet> Sheets, bool RangedPositions)
{
	public bool Any(Job job) => OwnPlan.Contains(job) || Shared.Contains(PartyPositions.RoleOf(job));
}

// The timeline folders and plan files: the player's own Timelines folder (in the plugin's config folder) and the
// built-in one next to the DLL. A timeline of the player's own replaces the built-in one of the same duty; their plans for
// a built-in timeline go in the same path under their folder, and win over built-in plans of the same name.
//   <Expansion>/<Category>/<Duty>/timeline.csv, <name>.<JOB>.plan.csv, <slot>.<Feint|Addle>.plan.csv
// A mit sheet's versions have its name in brackets (MitSheets), and "R1 (<sheet>).PartyMit.plan.csv" for the ranged.
// "FakeMelee.PartyMit.plan.csv" is a second ranged's, in a melee's place.
internal static partial class PlanFiles
{
	private const uint UltimateContentType = 28;
	private const string Other = "Other";

	private sealed record DutyInfo(string Name, string Expansion, uint ExpansionOrder, string Category, int Level, uint Order, uint Image);

	// Most wanted first.
	private static readonly string[] Categories = ["Ultimate", "Savage", "Extreme", "Chaotic", "Unreal"];

	// Whether a plan file has more than what its role shares, how often it has that, and when it was written: read again only
	// after that changes.
	private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long Written, bool More, int Shared)> Contents = new();

	// What players call the Ultimates.
	private static readonly Dictionary<string, string> ShortNames = new(StringComparer.OrdinalIgnoreCase)
	{
		["TheUnendingCoilOfBahamutUltimate"] = "UCOB",
		["TheWeaponsRefrainUltimate"] = "UWU",
		["TheEpicOfAlexanderUltimate"] = "TEA",
		["DragonsongsRepriseUltimate"] = "DSR",
		["TheOmegaProtocolUltimate"] = "TOP",
		["FuturesRewrittenUltimate"] = "FRU",
		["DancingMadUltimate"] = "DMU",
	};

	private static readonly TimeSpan ScanEvery = TimeSpan.FromSeconds(3);

	// By name, as timelines have it. Read once.
	private static readonly Lazy<Dictionary<string, DutyInfo>> Duties = new(ReadDuties);

	private static List<DutyFolder>? _folders;
	private static Task<List<DutyFolder>>? _scan;
	private static DateTime _nextScan;
	private static volatile bool _changed;

	internal static string TimelineRoot => Path.Combine(Svc.PluginInterface.ConfigDirectory.FullName, "Timelines");

	internal static string BundledRoot => Path.Combine(Svc.PluginInterface.AssemblyLocation.DirectoryName ?? string.Empty, "Timelines");

	#region Duties

	/// <summary>The duty the player is in, as timelines name it (its English name, letters and digits only), or empty.</summary>
	internal static string DutyOf(uint territory) =>
		territory != 0 && Svc.Data.GetExcelSheet<TerritoryType>(ClientLanguage.English).TryGetRow(territory, out var row)
			? Normalize(row.ContentFinderCondition.ValueNullable?.Name.ExtractText())
			: string.Empty;

	internal static string Category(ContentFinderCondition row, string name)
	{
		if (row.ContentType.RowId == UltimateContentType)
		{
			return "Ultimate";
		}

		foreach (var tag in (ReadOnlySpan<string>)["Savage", "Extreme", "Unreal", "Chaotic"])
		{
			if (name.EndsWith($"({tag})", StringComparison.OrdinalIgnoreCase))
			{
				return tag;
			}
		}

		var type = row.ContentType.ValueNullable?.Name.ExtractText();
		return string.IsNullOrEmpty(type) ? Other : type;
	}

	private static Dictionary<string, DutyInfo> ReadDuties()
	{
		var duties = new Dictionary<string, DutyInfo>(StringComparer.OrdinalIgnoreCase);
		foreach (var row in Svc.Data.GetExcelSheet<ContentFinderCondition>(ClientLanguage.English))
		{
			var name = row.Name.ExtractText();
			if (string.IsNullOrEmpty(name))
			{
				continue;
			}

			var ex = row.TerritoryType.ValueNullable?.ExVersion.ValueNullable;
			var expansion = ex?.Name.ExtractText();
			_ = duties.TryAdd(Normalize(name), new DutyInfo(char.ToUpperInvariant(name[0]) + name[1..],
				string.IsNullOrEmpty(expansion) ? Other : expansion, ex?.RowId ?? 0, Category(row, name), row.ClassJobLevelSync,
				row.RowId, row.Image));
		}

		return duties;
	}

	/// <summary>The level a timeline's duty is synced to (100 when it isn't known).</summary>
	internal static int LevelOf(string dir)
	{
		var file = Path.Combine(dir, "timeline.csv");
		var duty = File.Exists(file) ? TimelineHeader(file, "Duty") : string.Empty;
		return Duties.Value.GetValueOrDefault(Normalize(duty.Length > 0 ? duty : Path.GetFileName(dir)))?.Level is > 0 and var level ? level : 100;
	}

	// "AAC Cruiserweight M4 (Savage)" is M8S. Empty when there's no such name.
	private static string ShortName(string duty)
	{
		if (ShortNames.TryGetValue(duty, out var known))
		{
			return known;
		}

		var arcadion = ArcadionName().Match(duty);
		var before = arcadion.Groups[1].Value switch { "Light" => 0, "Cruiser" => 4, _ => 8 };
		return arcadion.Success ? $"M{before + int.Parse(arcadion.Groups[2].Value)}S" : string.Empty;
	}

	// "M12SP1 Lindwurm": the first of a duty's two bosses, each a pull of its own.
	private static int HalfOf(string folder) => HalfName().Match(folder) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

	[GeneratedRegex(@"^M\d+SP([12])\b")]
	private static partial Regex HalfName();

	[GeneratedRegex("^AAC(Light|Cruiser|Heavy)[a-z]+M([1-4])Savage$")]
	private static partial Regex ArcadionName();

	/// <summary>
	/// Every timeline folder: newest expansion first, in it Ultimates, Savage and so on, and of those the newest first.
	/// Looked through again every few seconds so new files show up, in the background: there can be many, and this is asked
	/// for in every fight.
	/// </summary>
	internal static List<DutyFolder> Folders()
	{
		if (_changed)
		{
			(_changed, _folders, _scan) = (false, null, null);
		}

		if (_scan is { IsCompleted: true } done)
		{
			_folders = done.IsCompletedSuccessfully ? done.Result : _folders;
			(_scan, _nextScan) = (null, DateTime.Now + ScanEvery);
		}

		if (_folders == null)
		{
			(_folders, _nextScan) = (FindFolders(), DateTime.Now + ScanEvery);
		}
		else if (_scan == null && DateTime.Now >= _nextScan)
		{
			_scan = Task.Run(FindFolders);
		}

		return _folders;
	}

	/// <summary>Starts looking for the folders, so the first to ask for them doesn't have to wait.</summary>
	internal static void Prepare() => _scan ??= Task.Run(FindFolders);

	/// <summary>Files were added: they're there the next time the folders are asked for. Can be called from any thread.</summary>
	internal static void Rescan() => _changed = true;

	private static List<DutyFolder> FindFolders()
	{
		var own = Scan(TimelineRoot, true);
		List<DutyFolder> all = [.. own];
		foreach (var f in Scan(BundledRoot, false))
		{
			if (!own.Exists(f.SameBoss))
			{
				all.Add(f);
			}
		}

		all.Sort(static (a, b) =>
		{
			var c = b.ExpansionOrder.CompareTo(a.ExpansionOrder);
			c = c != 0 ? c : Rank(a.Category).CompareTo(Rank(b.Category));
			c = c != 0 ? c : string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
			c = c != 0 ? c : b.Order.CompareTo(a.Order);
			return c != 0 ? c : string.Compare(a.Folder, b.Folder, StringComparison.OrdinalIgnoreCase);
		});
		return all;
	}

	/// <summary>Where a kind of duty goes in a list: the most wanted first.</summary>
	internal static int Rank(string category) => Array.IndexOf(Categories, category) is >= 0 and var i ? i : Categories.Length;

	private static List<DutyFolder> Scan(string root, bool own)
	{
		List<DutyFolder> result = [];
		foreach (var dir in FoldersWithTimeline(root))
		{
			try
			{
				var folder = Path.GetFileName(dir);
				var duty = TimelineHeader(Path.Combine(dir, "timeline.csv"), "Duty");
				duty = Normalize(duty.Length > 0 ? duty : folder);
				var info = Duties.Value.GetValueOrDefault(duty) ?? new DutyInfo(folder, Other, 0, Other, 0, 0, 0);
				var half = HalfOf(folder);
				var name = (ShortName(duty) + (half > 0 ? $" P{half}" : string.Empty)).TrimStart();
				result.Add(new DutyFolder(dir, folder, duty, half, info.Name, name, info.Expansion, info.ExpansionOrder,
					info.Category, info.Order, info.Image, own, PlansIn(dir)));
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				// Being written: the next scan gets it.
			}
		}

		return result;
	}

	internal static List<string> FoldersWithTimeline(string root)
	{
		List<string> result = [];
		if (!Directory.Exists(root))
		{
			return result;
		}

		try
		{
			foreach (var file in Directory.EnumerateFiles(root, "timeline.csv", SearchOption.AllDirectories))
			{
				result.Add(Path.GetDirectoryName(file)!);
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Svc.Log.Warning($"Couldn't list {root}: {ex.Message}");
		}

		return result;
	}

	#endregion

	#region Plans

	/// <summary>Where a timeline folder's plans are: the player's own for it first, then the folder itself.</summary>
	private static List<string> PlanDirs(string dir)
	{
		List<string> dirs = [];
		if (dir.StartsWith(BundledRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
		{
			var own = OwnFolder(dir);
			if (Directory.Exists(own))
			{
				dirs.Add(own);
			}
		}

		if (Directory.Exists(dir))
		{
			dirs.Add(dir);
		}

		return dirs;
	}

	/// <summary>The player's folder for a timeline: the folder itself, or the same path in their Timelines folder.</summary>
	internal static string OwnFolder(string dir) =>
		dir.StartsWith(BundledRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
			? Path.Combine(TimelineRoot, Path.GetRelativePath(BundledRoot, dir))
			: dir;

	/// <summary>Plan files matching a pattern, by name; the player's file wins over a built-in one of the same name.</summary>
	internal static List<string> Files(string dir, string pattern)
	{
		var byName = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var d in PlanDirs(dir))
		{
			foreach (var file in Directory.GetFiles(d, pattern))
			{
				_ = byName.TryAdd(Path.GetFileName(file), file);
			}
		}

		return [.. byName.Values];
	}

	private static PlannedJobs PlansIn(string dir)
	{
		Dictionary<Job, List<string>> plans = [];
		HashSet<Job> more = [];
		HashSet<Role> shared = [];
		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		var rangedPositions = false;
		foreach (var file in Files(dir, "*.plan.csv"))
		{
			var parts = Path.GetFileName(file).Split('.');
			rangedPositions |= parts.Length >= 4 && parts[^3] == PartyMit && parts[0].StartsWith(nameof(PartyPosition.FakeMelee), StringComparison.OrdinalIgnoreCase);
			if (parts.Length >= 4 && BracketName(file, parts[^3]) is { } sheet && MitSheets.IsName(sheet))
			{
				_ = names.Add(sheet);
			}

			if (parts.Length >= 4 && parts[^3] is "Feint" or "Addle" or PartyMit)
			{
				_ = shared.Add(parts[^3] switch { "Feint" => Role.Melee, "Addle" => Role.Caster, _ => Role.Ranged });
				continue;
			}

			if (parts.Length < 4 || !Enum.TryParse<Job>(parts[^3], true, out var job) || PartyPositions.RoleOf(job) == Role.None)
			{
				continue;
			}

			if (!plans.TryGetValue(job, out var list))
			{
				plans[job] = list = [];
			}

			list.Add(file);
			var (hasMore, sharedRows) = Content(file, job);
			_ = hasMore && more.Add(job);
			_ = sharedRows > 0 && PartyPositions.RoleOf(job) == Role.Ranged && shared.Add(Role.Ranged);
		}

		// "# Mits: LPDU" in the timeline: the plans without a name follow that sheet.
		var usual = TimelineHeader(Path.Combine(dir, "timeline.csv"), "Mits");
		return new PlannedJobs(plans, more, shared, [.. MitSheets.All.Where(s =>
			usual.Equals(s.ToString(), StringComparison.OrdinalIgnoreCase) || Array.Exists(MitSheets.FileNames(s), names.Contains))], rangedPositions);
	}

	private static (bool More, int Shared) Content(string file, Job job)
	{
		if (SharedAction(job) is not { } shared)
		{
			return (true, 0);
		}

		var written = File.GetLastWriteTimeUtc(file).Ticks;
		if (!Contents.TryGetValue(file, out var known) || known.Written != written)
		{
			List<string[]> rows = [.. ReadCsv(file).Where(static c => c.Length > 3 && FightPlan.IsAction(c[3]))];
			var same = rows.Count(c => IsShared(c[3], shared));
			known = (written, rows.Count > same, same);
			Contents[file] = known;
		}

		return (known.More, known.Shared);
	}

	// Without the position for physical ranged: it only changes their party mitigation, not the plan.
	private static string ChoiceKey(string dir, Job job, PartyPosition? position) =>
		$"{Path.GetFileName(dir)}|{job}|{(PartyPositions.RoleOf(job) == Role.Ranged ? null : position)}";

	/// <summary>Whether a second physical ranged has times of its own in this fight.</summary>
	internal static bool HasRangedPositions(string dir) => Folders().Find(f => f.Path == dir)?.Plans.RangedPositions ?? false;

	/// <summary>A job's plans to pick from: all but the mit sheet versions of another plan, which the sheet in use picks.</summary>
	internal static List<string> JobPlans(string dir, Job job)
	{
		var files = Files(dir, $"*.{job}.plan.csv");
		HashSet<string> names = new(files.Select(static f => Path.GetFileName(f)), StringComparer.OrdinalIgnoreCase);
		_ = files.RemoveAll(f => BracketName(f, job.ToString()) is { } name && MitSheets.IsName(name) &&
			names.Contains(Path.GetFileName(f).Replace($" ({name}).", ".", StringComparison.OrdinalIgnoreCase)));
		return files;
	}

	/// <summary>The plan used for a job: the one picked (FindUsualPlan), or its version for the mit sheet in use.</summary>
	internal static string FindPlan(string dir, Job job) => WithSheet(dir, FindUsualPlan(dir, job), job, MitSheets.Current);

	/// <summary>A plan's version for a mit sheet, or the plan itself where the sheet has none.</summary>
	internal static string WithSheet(string dir, string plan, Job job, MitSheet sheet) =>
		plan.Length == 0 ? plan : SheetVersion(dir, plan, $".{job}.plan.csv", sheet) ?? plan;

	// The mit sheet's version of a plan ("Default (NAUR).WHM.plan.csv" for "Default.WHM.plan.csv"), or null. A file of the
	// player's own is only replaced by another of theirs.
	private static string? SheetVersion(string dir, string plan, string suffix, MitSheet sheet)
	{
		var name = Path.GetFileName(plan);
		return name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
			? SheetFile(dir, name[..^suffix.Length], suffix, IsOwn(plan), sheet)
			: null;
	}

	private static string? SheetFile(string dir, string name, string suffix, bool onlyOwn, MitSheet of)
	{
		foreach (var sheet in MitSheets.FileNames(of))
		{
			if (Files(dir, $"{name} ({sheet}){suffix}") is { Count: > 0 } files && (!onlyOwn || IsOwn(files[0])))
			{
				return files[0];
			}
		}

		return null;
	}

	/// <summary>Whether a file is in the player's own folder, not a built-in one.</summary>
	internal static bool IsOwn(string file) => file.StartsWith(TimelineRoot, StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// The plan for a job before the mit sheet: the player's pick for their position, else the one made for it, else any.
	/// </summary>
	internal static string FindUsualPlan(string dir, Job job)
	{
		var files = JobPlans(dir, job);
		var position = PartyPositions.Get(job);
		if (Plugin.Config.PlanChoice.TryGetValue(ChoiceKey(dir, job, position), out var chosen) &&
			files.Find(f => Path.GetFileName(f).Equals(chosen, StringComparison.OrdinalIgnoreCase)) is { } picked)
		{
			return picked;
		}

		// "MT.WAR" before its variants like "MT (Alt P5).WAR", then plans for any position.
		return files.Find(f => Path.GetFileName(f).Equals($"{position}.{job}.plan.csv", StringComparison.OrdinalIgnoreCase))
			?? files.Find(f => position != null && PartyPositions.OfPlan(f, job) == position)
			?? files.Find(f => PartyPositions.OfPlan(f, job) == null)
			?? (files.Count > 0 ? files[0] : string.Empty);
	}

	/// <summary>Picks a plan; one made for another position (OT ...) also changes the position.</summary>
	internal static void ChoosePlan(string dir, Job job, string file)
	{
		if (PartyPositions.OfPlan(file, job) is { } position)
		{
			Plugin.Config.Positions[job] = position;
		}

		Plugin.Config.PlanChoice[ChoiceKey(dir, job, PartyPositions.Get(job))] = Path.GetFileName(file);
		Plugin.Config.Save();
	}

	// A mit sheet's party mitigation for the physical ranged: "R1 (<sheet>).PartyMit.plan.csv", with rows that say "Party Mit".
	internal const string PartyMit = "PartyMit";

	// The same action under three names, on the same cooldown: a plan for one is good for the others.
	private static readonly string[] RangedMitigation = ["Troubadour", "Tactician", "Shield Samba", "Party Mit"];

	/// <summary>
	/// The action a job's whole role has, so that a plan for it can be shared: Feint and Addle (one plan for each position),
	/// the physical ranged's party mitigation, or none.
	/// </summary>
	internal static string? SharedAction(Job job) => PartyPositions.RoleOf(job) switch
	{
		Role.Melee => "Feint",
		Role.Caster => "Addle",
		Role.Ranged => job switch { Job.BRD => "Troubadour", Job.MCH => "Tactician", _ => "Shield Samba" },
		_ => null,
	};

	/// <summary>Whether a plan row is a use of this shared action, by its own name or another ranged job's.</summary>
	internal static bool IsShared(string name, string shared) => name.Equals(shared, StringComparison.OrdinalIgnoreCase) ||
		(RangedMitigation.Contains(shared, StringComparer.OrdinalIgnoreCase) && RangedMitigation.Contains(name, StringComparer.OrdinalIgnoreCase));

	/// <summary>
	/// The plan a job's shared action comes from, or none: the Feints / Addles of the position played ("M1.Feint.plan.csv"),
	/// each in the mit sheet's version if there is one. For a physical ranged: the sheet's party mitigation (a second one's is "FakeMelee.PartyMit.plan.csv"), or without a plan,
	/// the one of another with the most in it. Of: the mit sheet, or null for the one in use.
	/// </summary>
	internal static (string Path, string Action)? SharedPlan(string dir, Job job, string planPath, MitSheet? of = null)
	{
		var wanted = of ?? MitSheets.Current;
		if (PartyPositions.RoleOf(job) == Role.Ranged)
		{
			// A plan the player made or named keeps its own times.
			if (!IsOwn(planPath) && Variant(planPath, job) == null)
			{
				const string Suffix = $".{PartyMit}.plan.csv";
				const string Second = nameof(PartyPosition.FakeMelee);
				var second = PartyPositions.Get(job) != PartyPosition.FakeMelee ? null
					: SheetFile(dir, Second, Suffix, false, wanted) ?? (Files(dir, $"{Second}{Suffix}") is { Count: > 0 } own ? own[0] : null);
				if ((second ?? SheetFile(dir, "R1", Suffix, false, wanted)) is { } sheet)
				{
					return (sheet, SharedAction(job)!);
				}
			}

			var (best, most) = (string.Empty, 0);
			foreach (var other in planPath.Length > 0 ? [] : Array.FindAll(PartyPositions.Jobs, static j => PartyPositions.RoleOf(j) == Role.Ranged))
			{
				if (WithSheet(dir, FindUsualPlan(dir, other), other, wanted) is { Length: > 0 } file && Content(file, other).Shared is var count && count > most)
				{
					(best, most) = (file, count);
				}
			}

			return most > 0 ? (best, SharedAction(job)!) : null;
		}

		if (SharedAction(job) is not { } action || PartyPositions.Get(job) is not { } slot)
		{
			return null;
		}

		// A plan named "Default (Static)" takes "M1 (Static)" first.
		if (Variant(planPath, job) is { } variant && Files(dir, $"{slot} ({variant}).{action}.plan.csv") is { Count: > 0 } named)
		{
			return (named[0], action);
		}

		var usual = Files(dir, $"{slot}.{action}.plan.csv") is { Count: > 0 } files ? files[0] : string.Empty;
		var used = SheetFile(dir, slot.ToString(), $".{action}.plan.csv", IsOwn(usual), wanted) ?? usual;
		return used.Length > 0 ? (used, action) : null;
	}

	// The player's name for a job plan ("Static" for "Default (Static).VPR.plan.csv"), or null: a mit sheet's isn't one.
	private static string? Variant(string planPath, Job job) =>
		BracketName(planPath, job.ToString()) is { } name && !MitSheets.IsName(name) ? name : null;

	/// <summary>The name in the last brackets of a plan's file name, or null. For: its job, or the action of a shared one.</summary>
	internal static string? BracketName(string planPath, string of)
	{
		var name = Path.GetFileName(planPath);
		var suffix = $".{of}.plan.csv";
		if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}

		name = name[..^suffix.Length].TrimEnd();
		var open = name.LastIndexOf('(');
		return name.EndsWith(')') && open >= 0 && open < name.Length - 2 ? name[(open + 1)..^1].Trim() : null;
	}

	/// <summary>A plan as the player knows it: its file name without the job ("MT (Alt P5)").</summary>
	internal static string PlanLabel(string path, Job job)
	{
		var name = Path.GetFileName(path);
		var suffix = $".{job}.plan.csv";
		return name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? name[..^suffix.Length] : name;
	}

	#endregion

	#region CSV

	internal static string TimelineHeader(string path, string key)
	{
		foreach (var line in File.ReadLines(path))
		{
			if (!line.StartsWith('#'))
			{
				break;
			}

			var colon = line.IndexOf(':');
			if (colon > 1 && line[1..colon].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
			{
				return line[(colon + 1)..].Trim();
			}
		}

		return string.Empty;
	}

	/// <summary>The rows under the heading row; lines starting with # are notes. No quoting: names can't have commas.</summary>
	internal static IEnumerable<string[]> ReadCsv(string path)
	{
		var first = true;
		foreach (var line in File.ReadAllLines(path))
		{
			if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line))
			{
				continue;
			}

			if (first)
			{
				first = false;
				continue;
			}

			yield return line.Split(',', StringSplitOptions.TrimEntries);
		}
	}

	internal static string Normalize(string? name)
	{
		var sb = new System.Text.StringBuilder();
		foreach (var ch in name ?? string.Empty)
		{
			if (char.IsLetterOrDigit(ch))
			{
				_ = sb.Append(ch);
			}
		}

		return sb.ToString();
	}

	internal static uint UInt(string s) =>
		s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
			? uint.TryParse(s[2..], NumberStyles.HexNumber, null, out var h) ? h : 0
			: uint.TryParse(s, out var d) ? d : 0;

	internal static float Float(string s) =>
		float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0f;

	#endregion
}
