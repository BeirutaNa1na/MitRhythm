using ECommons.DalamudServices;

namespace MitRhythm.Engine;

/// <summary>One planned action of a pull. About: what it was for, or what went wrong.</summary>
public sealed record RowResult(string Phase, float Start, string Action, uint Icon, Verdict Verdict, float? UsedAt, string About);

public sealed class PullResult
{
	public DateTime At;
	public string Duty = string.Empty;
	public string Job = string.Empty;
	public string Plan = string.Empty;
	public string LastPhase = string.Empty;
	public float Seconds;

	/// <summary>Planned actions in the whole fight.</summary>
	public int Planned;

	public List<RowResult> Rows = [];

	public int Count(Verdict verdict) => Rows.FindAll(r => r.Verdict == verdict).Count;

	/// <summary>Of the actions whose time came: "18 of 22 planned actions on time".</summary>
	public string Summary() => $"{Count(Verdict.Excellent)} of {Rows.Count - Count(Verdict.Skipped)} planned actions on time";

	/// <summary>"1 too early, 2 too late", or empty.</summary>
	public string Problems()
	{
		List<string> parts = [];
		foreach (var v in (ReadOnlySpan<Verdict>)[Verdict.Early, Verdict.Late])
		{
			if (Count(v) is > 0 and var n)
			{
				parts.Add($"{n} {PressCheck.Name(v).ToLowerInvariant()}");
			}
		}

		return string.Join(", ", parts);
	}
}

// The last pulls, kept in a file.
internal static class PullHistory
{
	private const int Keep = 50;

	private static List<PullResult>? _pulls;

	private static string FilePath => Path.Combine(Svc.PluginInterface.ConfigDirectory.FullName, "pulls.json");

	/// <summary>Newest first.</summary>
	public static List<PullResult> Pulls => _pulls ??= Read();

	public static void Add(FightPlan plan)
	{
		var rows = plan.Rows.FindAll(static r => r.Verdict != null && PressCheck.Counts(r));
		if (!rows.Exists(static r => r.Verdict != Verdict.Skipped))
		{
			return;
		}

		var pull = new PullResult
		{
			At = DateTime.Now,
			Duty = PlanFiles.Folders().Find(f => f.Path == plan.Folder)?.Name ?? Path.GetFileName(plan.Folder),
			Job = plan.Job.ToString(),
			Plan = plan.PlanName,
			LastPhase = FightClock.Phase ?? string.Empty,
			Seconds = (float)(DateTime.Now - FightClock.PullStart).TotalSeconds,
			Planned = plan.Rows.FindAll(PressCheck.Counts).Count,
			Rows = rows.ConvertAll(static r => new RowResult(r.Phase, r.Start, r.Action, r.Icon, r.Verdict!.Value, r.UsedAt, PressCheck.Why(r))),
		};
		Pulls.Insert(0, pull);
		if (Pulls.Count > Keep)
		{
			Pulls.RemoveRange(Keep, Pulls.Count - Keep);
		}

		Save();
		if (Plugin.Config.ChatSummary)
		{
			var problems = pull.Problems();
			Svc.Chat.Print($"{pull.Summary()}{(problems.Length > 0 ? $": {problems}" : string.Empty)}.", "MitRhythm");
		}
	}

	public static void Clear()
	{
		Pulls.Clear();
		Save();
	}

	private static List<PullResult> Read()
	{
		try
		{
			return File.Exists(FilePath) ? JsonConvert.DeserializeObject<List<PullResult>>(File.ReadAllText(FilePath)) ?? [] : [];
		}
		catch (Exception ex) when (ex is IOException or JsonException)
		{
			Svc.Log.Warning($"Couldn't read the last pulls: {ex.Message}");
			return [];
		}
	}

	private static void Save()
	{
		try
		{
			_ = Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
			File.WriteAllText(FilePath, JsonConvert.SerializeObject(Pulls));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Svc.Log.Warning($"Couldn't save the pulls: {ex.Message}");
		}
	}
}
