using ECommons.DalamudServices;
using ECommons.Logging;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MitRhythm.Engine;

namespace MitRhythm.Logs;

internal enum LogLineKind
{
	Info,
	Warn,
}

// What one boss pull makes: the files for one timeline folder, and what to tell the player about them.
internal sealed class LogOutput
{
	public string Title = string.Empty;

	// The folder written to (always inside the player's Timelines folder).
	public string Folder = string.Empty;
	public List<(string Name, string Content)> Files = [];

	// Files already in Folder that writing would replace.
	public List<string> Existing = [];
	public List<(string Text, LogLineKind Kind)> Lines = [];
}

internal sealed record LogExistingTimeline(string Folder, string Root, bool Own);

// The FFLogs tab: an FFLogs pull -> timeline.csv + CD plans in the player's Timelines folder, added to the duty's
// timeline when it already has one, without the
// questions: the tab picks the pull and players, and asks before replacing files.
internal static partial class LogImport
{
	private static CancellationTokenSource? _cts;
	private static volatile bool _busy;

	internal static bool Busy => _busy;

	// What the running task is doing.
	internal static string Status { get; private set; } = string.Empty;

	internal static string? Error { get; private set; }

	// The report read with ReadLog, its boss pulls, and the pull the link pointed at.
	internal static LogReport? Report { get; private set; }

	internal static string Code { get; private set; } = string.Empty;

	internal static List<LogFight> Pulls { get; private set; } = [];

	internal static int DefaultPull { get; private set; }

	// Goes up each time a new report is read, so the tab resets its picks.
	internal static int ReportVersion { get; private set; }

	// Built, but some files already exist: waiting for Replace.
	internal static List<LogOutput>? Pending { get; private set; }

	// Written.
	internal static List<LogOutput>? Done { get; private set; }

	#region Tab actions

	internal static void ReadLog(string url)
	{
		Run(async ct =>
		{
			var (code, fightId) = ParseUrl(url);
			var api = await Login(ct).ConfigureAwait(false);
			Status = "Reading the report...";
			var report = await api.Report(code, ct).ConfigureAwait(false);

			List<LogFight> pulls = report.Fights.FindAll(static f => f.EncounterId != 0);
			if (pulls.Count == 0)
			{
				throw new LogImportException("No boss fights in this report.");
			}

			// The tab draws from Report: set it last, once the rest is in place.
			Code = code;
			Pulls = pulls;
			DefaultPull = PickFight(pulls, fightId);
			ReportVersion++;
			Report = report;
		}, clearReport: true);
	}

	/// <summary>Makes the timeline and plans of one pull (each boss of a dungeon run, or only boss number
	/// <paramref name="boss"/>) for the players picked by actor ID. With a <paramref name="planName"/>, the plan files are
	/// "MT (name).WAR.plan.csv" and the like, so they sit next to the built-in plans instead of replacing them.</summary>
	internal static void Build(LogFight pull, int boss, HashSet<int> players, bool newTimeline, string planName)
	{
		planName = LogRules.CleanPlanName(planName);
		var report = Report;
		var code = Code;
		if (report == null)
		{
			return;
		}

		Run(async ct =>
		{
			var api = await Login(ct).ConfigureAwait(false);
			List<LogOutput> outputs = [];
			foreach (var fight in BossPulls(pull, boss))
			{
				outputs.Add(await RunFight(api, code, report, fight, players, newTimeline, planName, ct).ConfigureAwait(false));
			}

			foreach (var o in outputs)
			{
				if (o.Existing.Count > 0)
				{
					Pending = outputs;
					return;
				}
			}

			Write(outputs);
			Done = outputs;
		}, clearReport: false);
	}

	internal static void ConfirmReplace()
	{
		if (Pending is not { } pending || _busy)
		{
			return;
		}

		try
		{
			Write(pending);
			Done = pending;
		}
		catch (Exception ex)
		{
			PluginLog.Error($"[FFLogs] writing the plans failed: {ex}");
			Error = $"Couldn't write the files: {ex.Message}";
		}

		Pending = null;
	}

	internal static void DiscardPending() => Pending = null;

	internal static void Cancel() => _cts?.Cancel();

	internal static void Dispose()
	{
		_cts?.Cancel();
		FflogsApi.Shutdown();
	}

	private static void Run(Func<CancellationToken, Task> work, bool clearReport)
	{
		if (_busy)
		{
			return;
		}

		_busy = true;
		Error = null;
		Pending = null;
		Done = null;
		Status = "Logging in to FFLogs...";
		if (clearReport)
		{
			Report = null;
			Pulls = [];
		}

		_cts?.Dispose();
		_cts = new CancellationTokenSource();
		var ct = _cts.Token;
		_ = Task.Run(async () =>
		{
			try
			{
				await work(ct).ConfigureAwait(false);
			}
			catch (LogImportException ex)
			{
				Error = ex.Message;
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				Error = "Stopped.";
			}
			catch (TaskCanceledException)
			{
				Error = "FFLogs took too long to answer. Try again.";
			}
			catch (HttpRequestException ex)
			{
				Error = $"Couldn't reach FFLogs ({ex.Message}). Check your internet connection and try again.";
			}
			catch (JsonException ex)
			{
				PluginLog.Warning($"[FFLogs] unexpected answer: {ex}");
				Error = "FFLogs sent something unexpected. Try again in a minute.";
			}
			catch (Exception ex)
			{
				PluginLog.Error($"[FFLogs] {ex}");
				Error = $"Something went wrong: {ex.Message}. The details are in /xllog.";
			}
			finally
			{
				Status = string.Empty;
				_busy = false;
			}
		}, ct);
	}

	private static async Task<FflogsApi> Login(CancellationToken ct)
	{
		if (!FflogsCredentials.IsSet)
		{
			throw new LogImportException("Fill in your FFLogs client ID and secret first.");
		}

		Status = "Logging in to FFLogs...";
		return await FflogsApi.Login(FflogsCredentials.ClientId, FflogsCredentials.ClientSecret, ct).ConfigureAwait(false);
	}

	#endregion

	#region Pulls

	[GeneratedRegex(@"reports/((?:a:)?[A-Za-z0-9]+)")]
	private static partial Regex ReportLink();

	[GeneratedRegex(@"^\s*((?:a:)?[A-Za-z0-9]{12,})\s*$")]
	private static partial Regex ReportCode();

	[GeneratedRegex(@"fight=(\d+|last)")]
	private static partial Regex FightPart();

	/// <summary>(report code, "12" / "last" / null) of an FFLogs link (or a bare report code).</summary>
	internal static (string Code, string? Fight) ParseUrl(string url)
	{
		var m = ReportLink().Match(url);
		if (!m.Success)
		{
			m = ReportCode().Match(url);
		}

		if (!m.Success)
		{
			throw new LogImportException("That doesn't look like an FFLogs report link.");
		}

		var f = FightPart().Match(url);
		return (m.Groups[1].Value, f.Success ? f.Groups[1].Value : null);
	}

	// Index of the pull a link points at: #fight=12, fight=last, else the last kill (else the last pull).
	private static int PickFight(List<LogFight> pulls, string? wanted)
	{
		if (wanted == "last")
		{
			return pulls.Count - 1;
		}

		if (wanted != null)
		{
			for (var i = 0; i < pulls.Count; i++)
			{
				if (pulls[i].Id.ToString(CultureInfo.InvariantCulture) == wanted)
				{
					return i;
				}
			}

			throw new LogImportException($"Pull {wanted} isn't in the report (or isn't a boss pull).");
		}

		for (var i = pulls.Count - 1; i >= 0; i--)
		{
			if (pulls[i].Kill)
			{
				return i;
			}
		}

		return pulls.Count - 1;
	}

	internal static string PullLabel(LogFight f)
	{
		var seconds = (int)((f.EndTime - f.StartTime) / 1000);
		var result = f.Kill ? "kill" : $"wipe at {f.FightPercentage.ToString("0", CultureInfo.InvariantCulture)}%";
		return $"{f.Id}. {f.Name}  {seconds / 60}:{seconds % 60:00}  {result}";
	}

	/// <summary>The bosses of a dungeon run (criterion, variant, dungeon), or none for a normal pull.</summary>
	internal static List<string> BossNames(LogFight fight)
	{
		List<string> names = [];
		foreach (var p in fight.DungeonPulls)
		{
			if (p.EncounterId != 0)
			{
				names.Add(p.Name);
			}
		}

		return names;
	}

	// FFLogs logs a whole dungeon run as one fight: each boss in it is its own fight to the plugin (own clock, timeline
	// and plans). Trash is left out. boss 0 = every boss.
	private static List<LogFight> BossPulls(LogFight fight, int boss)
	{
		List<LogFight> pulls = [];
		var n = 0;
		foreach (var p in fight.DungeonPulls)
		{
			if (p.EncounterId == 0)
			{
				continue;
			}

			n++;
			if (boss == 0 || boss == n)
			{
				pulls.Add(fight with
				{
					Name = p.Name,
					StartTime = p.StartTime,
					EndTime = p.EndTime,
					Kill = p.Kill,
					PhaseStarts = [],
					Boss = n,
				});
			}
		}

		return n == 0 ? [fight] : pulls;
	}

	// FFLogs sometimes counts the trash before a dungeon boss as part of the boss pull. Start at the first hit on the boss then.
	private static async Task<LogFight> SkipMergedTrash(FflogsApi api, string code, LogReport report, LogFight fight,
		LogOutput output, CancellationToken ct)
	{
		if (fight.Boss == 0)
		{
			return fight;
		}

		var ids = new HashSet<int>();
		foreach (var a in report.Npcs)
		{
			if (string.Equals(a.Name, fight.Name, StringComparison.OrdinalIgnoreCase))
			{
				_ = ids.Add(a.Id);
			}
		}

		double? first = null;
		foreach (var e in await api.Events(code, fight, "Casts", "Friendlies", null, ct).ConfigureAwait(false))
		{
			if (ids.Contains(e.TargetId))
			{
				first = e.Timestamp;
				break;
			}
		}

		if (first is not { } start || start - fight.StartTime < 10000)
		{
			return fight;
		}

		output.Lines.Add(($"Skipped {((start - fight.StartTime) / 1000).ToString("0", CultureInfo.InvariantCulture)}s of trash that FFLogs counted as part of this pull.",
			LogLineKind.Info));
		return fight with { StartTime = start };
	}

	#endregion

	#region Existing timelines

	/// <summary>
	/// The timelines for this duty, at any depth: the player's Timelines folder first, then the built-in ones. Folder: what
	/// a new one would be called, which says which half of a duty with two.
	/// </summary>
	internal static List<LogExistingTimeline> ExistingTimelines(string duty, string folder)
	{
		List<LogExistingTimeline> found = [];
		foreach (var (root, own) in (ReadOnlySpan<(string, bool)>)[(PlanFiles.TimelineRoot, true), (PlanFiles.BundledRoot, false)])
		{
			List<string> hits = [];
			foreach (var dir in PlanFiles.FoldersWithTimeline(root))
			{
				string header;
				try
				{
					header = PlanFiles.TimelineHeader(Path.Combine(dir, "timeline.csv"), "Duty");
				}
				catch (IOException)
				{
					header = string.Empty;
				}

				if ((Path.GetFileName(dir).Equals(duty, StringComparison.OrdinalIgnoreCase) || header.Equals(duty, StringComparison.OrdinalIgnoreCase)) &&
					!LogRules.IsOtherHalf(Path.GetFileName(dir), duty, folder))
				{
					hits.Add(dir);
				}
			}

			hits.Sort(StringComparer.OrdinalIgnoreCase);
			foreach (var h in hits)
			{
				found.Add(new LogExistingTimeline(h, root, own));
			}
		}

		return found;
	}

	private static long? CombatStartOid(string timeline)
	{
		foreach (var r in LogTimelineAlign.ReadSyncRows(timeline))
		{
			if (r.Watch == "CombatStart")
			{
				return r.Oid;
			}
		}

		return null;
	}

	/// <summary>A folder as the player knows it: "Timelines\..." or "built-in ...".</summary>
	internal static string Display(string path)
	{
		var own = PlanFiles.TimelineRoot;
		if (path.StartsWith(own + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
		{
			return Path.Combine("Timelines", Path.GetRelativePath(own, path));
		}

		var bundled = PlanFiles.BundledRoot;
		return path.StartsWith(bundled + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
			? "built-in " + Path.GetRelativePath(bundled, path)
			: path;
	}

	/// <summary>What the tab says about a pull before it's made: the duty, and where its plans will go.</summary>
	internal static (string Duty, string Where) Preview(LogFight fight, bool newTimeline)
	{
		var info = LogRules.LookUpDuty(fight.GameZoneId);
		var dutyName = info != null ? char.ToUpperInvariant(info.Name[0]) + info.Name[1..] : fight.Name;
		if (BossNames(fight).Count > 0)
		{
			return (dutyName, "Each boss gets its own timeline and plans. A boss that already has a timeline gets the plans " +
				"added to it, timed on its phases.");
		}

		var (duty, folder, _) = LogRules.DutyFor(fight, info);
		var found = ExistingTimelines(duty, folder);
		if (found.Count > 0 && !newTimeline)
		{
			var where = found[0].Own
				? $"Adds the plans to your timeline {Display(found[0].Folder)}"
				: $"Adds the plans to the built-in timeline {Path.GetRelativePath(found[0].Root, found[0].Folder)} (into your Timelines folder, next to it)";
			return (dutyName, where + ", timed on its phases.");
		}

		var rel = Path.Combine(SafeFolder(info?.Expansion ?? "Other"), SafeFolder(info?.Category ?? "Other"),
			SafeFolder($"{folder} {LogRules.DraftSuffix}"));
		return (dutyName, $"Makes a new timeline in {Path.Combine("Timelines", rel)}." +
			(found.Count > 0 ? " " + OtherTimelineNote(found[0]) : string.Empty));
	}

	// A new timeline for a duty that already has one: a timeline in your own folder replaces the built-in one of the same
	// duty (PlanFiles.Folders); two of your own compete.
	private static string OtherTimelineNote(LogExistingTimeline other) => other.Own
		? $"You also have {Display(other.Folder)} for this duty. In game the plugin takes the one whose boss you're fighting, " +
			"else the first by name: move one out while testing."
		: $"While it's in your Timelines folder, it's used instead of the built-in timeline {Path.GetRelativePath(other.Root, other.Folder)} " +
			"and its plans.";

	#endregion

	#region Building

	private static async Task<LogOutput> RunFight(FflogsApi api, string code, LogReport report, LogFight fight,
		HashSet<int> chosen, bool newTimeline, string planName, CancellationToken ct)
	{
		var output = new LogOutput { Title = $"Pull {fight.Id}: {fight.Name} ({(fight.Kill ? "kill" : "wipe")})" };
		void Info(string text) => output.Lines.Add((text, LogLineKind.Info));
		void Warn(string text) => output.Lines.Add((text, LogLineKind.Warn));

		var info = await Svc.Framework.RunOnFrameworkThread(() => LogRules.LookUpDuty(fight.GameZoneId)).ConfigureAwait(false);
		var (duty, half, guessed) = LogRules.DutyFor(fight, info);
		var folder = SafeFolder($"{half} {LogRules.DraftSuffix}");

		Status = $"{fight.Name}: reading the pull...";
		fight = await SkipMergedTrash(api, code, report, fight, output, ct).ConfigureAwait(false);

		var b = new LogPlanBuilder(fight, report, info?.LevelSync ?? 0);
		List<(string Job, LogActor Me)> healers = [];
		foreach (var p in LogPlanBuilder.PlanPlayers(b.Actors, b.Players))
		{
			if (chosen.Contains(p.Actor.Id))
			{
				healers.Add(p);
			}
		}

		if (healers.Count == 0)
		{
			Warn("None of the picked players is in this pull, so nothing was made.");
			return output;
		}

		bool Picked(HashSet<string> jobs)
		{
			foreach (var (job, _) in healers)
			{
				if (jobs.Contains(job))
				{
					return true;
				}
			}

			return false;
		}

		await b.Load(api, code, Picked(LogRules.TankJobs), s => Status = $"{fight.Name}: {s}", ct).ConfigureAwait(false);

		// The duty's timeline, if it has one. In a dungeon run, the other bosses have timelines of the same duty: only
		// this boss's counts.
		var found = ExistingTimelines(duty, half);
		if (fight.Boss > 0)
		{
			var oid = b.Boss(b.SyncEvents()).Oid;
			found = found.FindAll(f => CombatStartOid(Path.Combine(f.Folder, "timeline.csv")) == oid);
		}

		var baseTimeline = !newTimeline && found.Count > 0 ? found[0] : null;
		string rel;
		if (baseTimeline != null)
		{
			folder = Path.GetFileName(baseTimeline.Folder);
			rel = Path.GetRelativePath(baseTimeline.Root, baseTimeline.Folder);
			Info(baseTimeline.Own
				? $"This duty already has your timeline {Display(baseTimeline.Folder)}. The plans are added to it, with their times moved onto its phases."
				: $"This duty already has a built-in timeline ({rel}). The plans go into your Timelines folder under the same path, without a timeline.csv, " +
					"with their times moved onto its phases. The built-in plans aren't changed.");
			for (var i = 1; i < found.Count; i++)
			{
				Info($"(also found: {Display(found[i].Folder)})");
			}
		}
		else
		{
			rel = Path.Combine(SafeFolder(info?.Expansion ?? "Other"), SafeFolder(info?.Category ?? "Other"), folder);
		}

		var path = Path.Combine(PlanFiles.TimelineRoot, rel);

		// A light party (4 players) has no slots to share out: one tank, and the DPS pairs differ too much for shared
		// Feint / Addle profiles, so those stay in the job plans.
		var light = b.Players.Count <= 4 && fight.Boss > 0;
		var feintSlots = !light && Picked(LogRules.MeleeJobs) ? b.DpsSlots("Feint", LogRules.MeleeJobs, LogRules.FeintSlots) : [];
		var addleSlots = !light && Picked(LogRules.CasterJobs) ? b.DpsSlots("Addle", LogRules.CasterJobs, LogRules.AddleSlots) : [];
		var tankSlots = !light && Picked(LogRules.TankJobs) ? b.TankSlots() : [];
		var slots = new Dictionary<int, string>();
		foreach (var (id, slot) in feintSlots)
		{
			slots[id] = slot;
		}

		foreach (var (id, slot) in addleSlots)
		{
			slots[id] = slot;
		}

		foreach (var (id, slot) in tankSlots)
		{
			slots[id] = slot;
		}

		// Job plan names: tanks keep their MT / OT slot; melee / casters are "Default" (their Feint / Addle slot is in the
		// shared plan), unless two players of the same job need telling apart.
		var jobCount = new Dictionary<string, int>();
		foreach (var (job, _) in healers)
		{
			jobCount[job] = jobCount.GetValueOrDefault(job) + 1;
		}

		string? JobSlot(string job, LogActor me)
		{
			if (light && jobCount[job] > 1)
			{
				var n = 0;
				foreach (var (j, m) in healers)
				{
					if (j == job)
					{
						n++;
						if (m.Id == me.Id)
						{
							break;
						}
					}
				}

				return $"Player {n}";
			}

			return LogRules.TankJobs.Contains(job) || jobCount[job] > 1 ? slots.GetValueOrDefault(me.Id) : null;
		}

		string JobOf(int id) => LogRules.JobOfSubType[b.Actors[id].SubType!];

		// Feint profiles need both melee (a lone melee = double caster comp); Addle: R2, plus Fake melee with two casters.
		List<(string Action, string Job, LogActor Me)> profilePlayers = [];
		if (feintSlots.Count == 2)
		{
			foreach (var (id, _) in feintSlots)
			{
				profilePlayers.Add(("Feint", JobOf(id), b.Actors[id]));
			}
		}

		foreach (var (id, slot) in addleSlots)
		{
			if (Array.IndexOf(LogRules.AddleSlots, slot) >= 0)
			{
				profilePlayers.Add(("Addle", JobOf(id), b.Actors[id]));
			}
		}

		Status = $"{fight.Name}: making the plans...";
		var sync = b.SyncEvents();
		var origins = b.Phases(sync);
		var hits = b.PartyHits();
		List<(string Job, LogActor Me, List<LogPlanRow> Rows)> plans = [];
		foreach (var (job, me) in healers)
		{
			b.Job = job;
			var rows = b.PlanRows(b.PlayerCasts(me), hits, origins);
			if (job == "NIN")
			{
				rows.AddRange(b.DowntimeNinjutsuRows(me, sync, origins));
				LogPlanBuilder.SortByPhase(rows);
			}

			if (LogRules.TankJobs.Contains(job))
			{
				rows.AddRange(b.StanceRows(me, origins));
				LogPlanBuilder.SortByPhase(rows);
			}

			plans.Add((job, me, rows));
		}

		List<(string Slot, string Action, string Job, List<LogPlanRow> Rows)> profiles = [];
		foreach (var (action, job, me) in profilePlayers)
		{
			b.Job = job;
			profiles.Add((slots[me.Id], action, job, b.PlanRows(b.PlayerCasts(me), hits, origins).FindAll(r => r.Action == action)));
		}

		LogPlanBuilder.StableSort(profiles, static (x, y) =>
		{
			var c = string.CompareOrdinal(x.Slot, y.Slot);
			c = c != 0 ? c : string.CompareOrdinal(x.Action, y.Action);
			return c != 0 ? c : string.CompareOrdinal(x.Job, y.Job);
		});

		// Feint / Addle written to a shared plan for this player: the job plan doesn't repeat them.
		var profiled = new HashSet<(int, string)>();
		foreach (var (action, _, me) in profilePlayers)
		{
			_ = profiled.Add((me.Id, action));
		}

		for (var i = 0; i < plans.Count; i++)
		{
			var (job, me, rows) = plans[i];
			plans[i] = (job, me, rows.FindAll(r => !profiled.Contains((me.Id, r.Action))));
		}

		List<string> unreached = [];
		if (baseTimeline != null)
		{
			Status = $"{fight.Name}: matching the pull to the existing timeline...";
			var baseRows = LogTimelineAlign.ReadSyncRows(Path.Combine(baseTimeline.Folder, "timeline.csv"));
			if (baseRows.Count == 0)
			{
				throw new LogImportException($"{Display(baseTimeline.Folder)} has no sync rows, so the plans can't be put on it. " +
					"Turn on 'New timeline' to make a separate one.");
			}

			var syncs = LogTimelineAlign.Replay(baseRows, b.ReplayEvents());
			var synced = new HashSet<string>();
			foreach (var s in syncs)
			{
				_ = synced.Add(s.Phase);
			}

			var phases = new HashSet<string>();
			foreach (var r in baseRows)
			{
				if (phases.Add(r.Phase) && !synced.Contains(r.Phase))
				{
					unreached.Add(r.Phase);
				}
			}

			for (var i = 0; i < plans.Count; i++)
			{
				var (job, me, rows) = plans[i];
				plans[i] = (job, me, LogTimelineAlign.ConvertRows(rows, origins, syncs));
			}

			for (var i = 0; i < profiles.Count; i++)
			{
				var (slot, action, job, rows) = profiles[i];
				profiles[i] = (slot, action, job, LogTimelineAlign.ConvertRows(rows, origins, syncs));
			}

			foreach (var (text, warn) in LogTimelineAlign.SyncReport(baseRows, syncs))
			{
				output.Lines.Add((text, warn ? LogLineKind.Warn : LogLineKind.Info));
			}
		}

		output.Folder = path;
		var damage = baseTimeline == null ? b.DamageRows() : [];
		if (baseTimeline == null)
		{
			output.Files.Add(("timeline.csv", TimelineCsv(duty, b, sync, damage, origins, code)));
		}

		// Unnamed: the usual names (Default.SCH, MT.WAR ...), titled after the folder. Named: "MT (name).WAR", titled like
		// the built-in variants ("MT (Alt P5) WAR"); the first line is what the Plan tab shows.
		var source = $"({ShortCode(code)} fight {fight.Id})";
		List<string> made = [];
		foreach (var (job, me, plan) in plans)
		{
			var slot = JobSlot(job, me);
			var file = PlanFile(job, slot, planName);

			// Named: written even with no rows of its own (a VPR's Feint is all in the shared plan), since picking it is
			// what brings the named shared plan.
			if (plan.Count > 0 || planName.Length > 0)
			{
				var title = planName.Length == 0
					? $"# {folder} Log {SlotSpace(slot)}{job} draft {source}"
					: $"# {(string.IsNullOrEmpty(slot) ? "Default" : slot)} ({planName}) {job} draft {source}";
				output.Files.Add((file, PlanCsv(title, plan)));
				made.Add(plan.Count > 0
					? $"{file}: {plan.Count} rows"
					: $"{file}: no rows of its own (its Feint / Addle is in the shared plan); pick it to use the '({planName})' shared plan");
			}
			else
			{
				made.Add($"{file}: not written (nothing left besides the shared Feint / Addle plan)");
			}
		}

		foreach (var (slot, action, job, rows) in profiles)
		{
			var file = ProfileFile(slot, action, planName);
			var title = planName.Length == 0
				? $"# {folder} Log {slot} {action} profile {source}"
				: $"# {slot} ({planName}) {action} profile {source}";
			output.Files.Add((file, PlanCsv(title, rows)));
			made.Add($"{file}: {rows.Count} {action} rows (from the {job})");
		}

		foreach (var (name, _) in output.Files)
		{
			if (File.Exists(Path.Combine(path, name)))
			{
				output.Existing.Add(name);
			}
		}

		Info($"Folder: {Display(path)}");
		Info(baseTimeline == null
			? $"timeline.csv: {sync.Count + 1} sync rows, {damage.Count} hits, {origins.Count} phase(s)"
			: baseTimeline.Own ? "timeline.csv: kept as it was" : "timeline.csv: none, the built-in one is used");
		foreach (var line in made)
		{
			Info(line);
		}

		// Notes worth reading. Your own plan file wins over a built-in one with the same name (PlanFiles.Files).
		if (baseTimeline is { Own: false })
		{
			List<string> shadowed = [];
			foreach (var (name, _) in output.Files)
			{
				if (File.Exists(Path.Combine(baseTimeline.Folder, name)))
				{
					shadowed.Add(name);
				}
			}

			if (shadowed.Count > 0)
			{
				Warn($"While they're in your Timelines folder, these are used instead of the built-in plans of the same name: " +
					$"{string.Join(", ", shadowed)}. Delete yours to get the built-in ones back.");
			}
		}

		if (feintSlots.Count == 1)
		{
			Warn("Only one melee used Feint in this pull (double caster?), so no M1 / M2 Feint profile was made. Its Feint " +
				"stays in its job plan: set 'Feint from' to Job plan to use it.");
		}

		if (guessed)
		{
			Warn($"Couldn't find this duty in the game data, so '# Duty: {duty}' is a guess. It must be the Duty Finder name " +
				"without spaces or symbols: fix line 1 of timeline.csv if the plan doesn't load.");
		}

		if (!fight.Kill)
		{
			Warn("This pull was a wipe, so the timeline stops where it ended. A kill works better.");
		}

		if (unreached.Count > 0)
		{
			Warn($"The timeline's {string.Join(", ", unreached)} never synced in this pull, so plan rows there are timed from " +
				"the phase before it. Check them, or use a pull that reaches it.");
		}

		if (baseTimeline == null && found.Count > 0)
		{
			Warn(OtherTimelineNote(found[0]));
		}

		if (b.FewPlayers)
		{
			Warn($"Only {b.Players.Count} real player(s) in this log (the rest are NPCs or weren't recorded), so raidwides are " +
				"guessed from hits on them.");
		}

		Info("It's a draft: " + (baseTimeline == null ? "delete sync rows for casts that don't happen every pull, and " : string.Empty) +
			"delete plan rows you don't want. Enter the duty as that job; out of combat the chat says '... loaded (N rows)'. " +
			(planName.Length > 0
				? $"Pick the '({planName})' plan for your job in the Plan tab; the built-in plans stay the default. With Feint / " +
					$"Addle from your position, the '({planName})' shared plan comes with it."
				: "If the duty has other plans for your job, pick yours in the Plan tab."));
		return output;
	}

	private static void Write(List<LogOutput> outputs)
	{
		var utf8 = new UTF8Encoding(false);
		foreach (var o in outputs)
		{
			if (o.Files.Count == 0)
			{
				continue;
			}

			_ = Directory.CreateDirectory(o.Folder);
			foreach (var (name, content) in o.Files)
			{
				File.WriteAllText(Path.Combine(o.Folder, name), content, utf8);
			}
		}

		PlanFiles.Rescan();
	}

	#endregion

	#region Files

	private static string TimelineCsv(string duty, LogPlanBuilder b, List<LogSyncRow> sync, List<LogDamage> damage, List<LogPhase> origins, string code)
	{
		var (bossName, bossOid) = b.Boss(sync);
		var sb = new StringBuilder();
		_ = sb.Append("# Duty: ").Append(duty).Append('\n');
		_ = sb.Append($"# Draft from FFLogs report {ShortCode(code)} fight {b.Fight.Id} ({LogRules.Clean(b.Fight.Name)} {(b.Fight.Kill ? "kill" : "wipe")})")
			.Append($" made {DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}\n");
		_ = sb.Append("# Damage rows are the hits: ActionIDs = Light / Heavy / Tankbuster, PhaseTime = when it lands, Targets = who it's on,\n");
		_ = sb.Append("# Amount = % of max HP before mitigation, Hits = how often it lands (4@1.1 = four times, 1.1s apart).\n");
		_ = sb.Append("Phase,Sync,Watch,Caster,OID,ActionIDs,Occurrence,PhaseTime,Targets,Amount,Hits,Type\n");
		foreach (var phase in origins)
		{
			_ = sb.Append($"# ===== {phase.Label} =====\n");
			if (phase == origins[0])
			{
				_ = sb.Append($"{phase.Label},Combat starts,CombatStart,{bossName},0x{bossOid:X},,1,0.0,,,,\n");
			}

			var seen = new Dictionary<string, int>();
			string Row(string name, string watch, string caster, string oid, string ids, double t, string rest)
			{
				seen[name] = seen.GetValueOrDefault(name) + 1;
				return $"{phase.Label},{name},{watch},{caster},{oid},{ids},{seen[name]},{Fmt(t - phase.Origin)},{rest}\n";
			}

			foreach (var r in sync)
			{
				if (LogPlanBuilder.PhaseOf(origins, r.T) == phase)
				{
					_ = sb.Append(Row(r.Name, r.Watch, r.Caster, $"0x{r.Oid:X}", r.Ids, r.T, ",,,"));
				}
			}

			seen.Clear();
			foreach (var d in damage)
			{
				if (LogPlanBuilder.PhaseOf(origins, d.T) == phase)
				{
					_ = sb.Append(Row(d.Name, "Damage", string.Empty, string.Empty, d.Kind, d.T,
						$"{d.Targets},{d.Amount},{(d.Count > 1 ? $"{d.Count}@{Fmt(d.Gap)}" : "1")},{d.Type}"));
				}
			}
		}

		return sb.ToString();
	}

	private static string PlanCsv(string header, List<LogPlanRow> rows)
	{
		var sb = new StringBuilder();
		_ = sb.Append(header).Append('\n');
		_ = sb.Append("Phase,Start,End,Action,Target,Note\n");
		foreach (var r in rows)
		{
			_ = sb.Append(string.Join(",", r.Phase, Fmt(r.Start), Fmt(r.End), r.Action, r.Target, LogRules.Clean(r.Note))).Append('\n');
		}

		return sb.ToString();
	}

	private static string PlanFile(string job, string? slot, string planName) =>
		$"{(string.IsNullOrEmpty(slot) ? "Default" : slot)}{Named(planName)}.{job}.plan.csv";

	// Named profiles are read with the job plan of the same name (PlanFiles.SharedPlan).
	private static string ProfileFile(string slot, string action, string planName) => $"{slot}{Named(planName)}.{action}.plan.csv";

	private static string Named(string planName) => planName.Length == 0 ? string.Empty : $" ({planName})";

	private static string SlotSpace(string? slot) => string.IsNullOrEmpty(slot) ? string.Empty : slot + " ";

	private static string Fmt(double x) => x.ToString("F1", CultureInfo.InvariantCulture);

	// The last 4 characters of the report code: enough to tell your own drafts apart, not enough to open the log
	// (the full code would show every player's name).
	private static string ShortCode(string code) => string.IsNullOrEmpty(code) ? string.Empty : $"...{(code.Length > 4 ? code[^4..] : code)}";

	// A folder name Windows accepts (duty names can have ':' and the like).
	private static string SafeFolder(string name)
	{
		var invalid = Path.GetInvalidFileNameChars();
		var sb = new StringBuilder(name.Length);
		foreach (var ch in name)
		{
			_ = sb.Append(Array.IndexOf(invalid, ch) >= 0 ? ' ' : ch);
		}

		var result = LogRules.Clean(sb.ToString()).TrimEnd('.', ' ');
		return result.Length > 0 ? result : "Other";
	}

	#endregion
}
