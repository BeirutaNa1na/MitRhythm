using ECommons.ExcelServices;
using System.Text.RegularExpressions;

namespace MitRhythm.Engine;

/// <summary>
/// One of the plans a job can use in a fight: a plan file with a mit sheet's times. Label: what tells it from the others
/// ("NAUR", "Alt P5", "Yours"). Detail: more about it, or empty.
/// </summary>
internal sealed record PlanPick(string Label, string Detail, string File, MitSheet Sheet, string PlanPath, string SharedPath);

// The plans to pick from on the lane, for the position played.
internal static partial class PlanPicks
{
	public const string Usual = "Default";

	/// <summary>Every plan that is different from the others here, in an order that stays the same whichever is used.</summary>
	public static List<PlanPick> For(string dir, Job job)
	{
		var sheets = PlanFiles.Folders().Find(f => f.Path == dir)?.Plans.Sheets ?? [];
		var position = PartyPositions.Get(job);
		var files = PlanFiles.JobPlans(dir, job).FindAll(f => PartyPositions.OfPlan(f, job) is var of && (of == null || of == position));
		if (files.Count == 0)
		{
			files.Add(PlanFiles.FindUsualPlan(dir, job)); // another position's, or none
		}

		List<PlanPick> picks = [];
		foreach (var file in files)
		{
			foreach (var sheet in MitSheets.All)
			{
				var path = PlanFiles.WithSheet(dir, file, job, sheet);
				var shared = PlanFiles.SharedPlan(dir, job, path, sheet)?.Path ?? string.Empty;
				// Sheets that come to the same files are one plan, under the name of the one in use.
				var same = picks.FindIndex(p => p.PlanPath == path && p.SharedPath == shared);
				if (same >= 0 && sheet != MitSheets.Current)
				{
					continue;
				}

				var pick = Describe(job, file, sheet, path, shared, sheets);
				if (same >= 0)
				{
					picks[same] = pick;
				}
				else
				{
					picks.Add(pick);
				}
			}
		}

		// Nothing planned with one sheet still counts when another has something.
		return picks.Exists(static p => p.PlanPath.Length > 0 || p.SharedPath.Length > 0) ? picks : [];
	}

	/// <summary>Uses a plan from now on. Its mit sheet then applies to every fight, as on the Plan tab.</summary>
	public static void Use(string dir, Job job, PlanPick pick)
	{
		if (pick.File.Length > 0 && pick.File != PlanFiles.FindUsualPlan(dir, job))
		{
			PlanFiles.ChoosePlan(dir, job, pick.File);
		}

		if (pick.Sheet != MitSheets.Current)
		{
			MitSheets.Pick(pick.Sheet);
		}

		FightClock.Reload();
	}

	private static PlanPick Describe(Job job, string file, MitSheet sheet, string path, string shared, HashSet<MitSheet> sheets)
	{
		if (path.Length == 0 && shared.Length == 0)
		{
			return new PlanPick("No plan", "Nothing is planned for you here with this mit sheet.", file, sheet, path, shared);
		}

		// The plan's own name, without the position (that's shown next to it): "MT (Alt P5)" is "Alt P5".
		var name = file.Length == 0 ? string.Empty : Start().Replace(PlanFiles.PlanLabel(file, job), string.Empty);
		name = name.StartsWith('(') && name.IndexOf(')') == name.Length - 1 ? name[1..^1].Trim() : name;
		name = name.Length == 0 && file.Length > 0 && PlanFiles.IsOwn(file) ? "Yours" : MitSheets.IsName(name) ? string.Empty : name;

		// Whose times: said by the name of the file they're from. The ones without a name are LPDU's where it has a sheet.
		var from = SheetOf(shared) ?? SheetOf(path);
		var times = shared.Length > 0 ? shared : path;
		var tank = PartyPositions.RoleOf(job) == Role.Tank;
		var of = from != null ? MitSheets.FileNames(sheet).Contains(from, StringComparer.OrdinalIgnoreCase) ? sheet.ToString() : from
			: !tank && sheet == MitSheet.LPDU && sheets.Contains(sheet) && !PlanFiles.IsOwn(times) ? sheet.ToString()
			: string.Empty;
		var detail = from != null && !from.Equals(of, StringComparison.OrdinalIgnoreCase) ? $"{from}'s sheet, which {of} links for this fight."
			: of.Length == 0 && !tank && sheets.Count > 0 && !PlanFiles.IsOwn(times) ? "The usual times, not a mit sheet's."
			: string.Empty;
		var label = string.Join(", ", new[] { name, of }.Where(static t => t.Length > 0));
		return new PlanPick(label.Length > 0 ? label : Usual, detail, file, sheet, path, shared);
	}

	// The mit sheet a file is named after, or null.
	private static string? SheetOf(string path) =>
		Path.GetFileName(path).Split('.') is { Length: >= 4 } parts && PlanFiles.BracketName(path, parts[^3]) is { } name && MitSheets.IsName(name) ? name : null;

	[GeneratedRegex("^(Default|MT|OT|M1|M2|R2|Fake ?Melee)(?![A-Za-z0-9])\\s*", RegexOptions.IgnoreCase)]
	private static partial Regex Start();
}
