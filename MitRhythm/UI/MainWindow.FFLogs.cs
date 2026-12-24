using Dalamud.Interface.Utility.Raii;
using MitRhythm.Logs;

namespace MitRhythm.UI;

// FFLogs tab: paste a pull's link and get a timeline and CD plans for it in the Timelines folder, added to the duty's
// timeline when it has one. Logs are read with the player's own FFLogs API client.
internal sealed partial class MainWindow
{
	private const string FflogsClientsUrl = "https://www.fflogs.com/api/clients";

	private static string _logUrl = string.Empty;
	private static bool _logClientLoaded;
	private static string _logClientId = string.Empty;
	private static string _logClientSecret = string.Empty;
	private static bool _logNewTimeline;
	private static string _logPlanName = string.Empty;
	private static int _logBoss;
	private static readonly HashSet<int> _logPlayers = [];
	private static readonly LogPick _logPick = new();

	// What the tab shows for the picked pull, worked out once per pick.
	private sealed class LogPick
	{
		public int Version = -1;
		public int Pull = -1;
		public bool NewTimeline;
		public string[] PullLabels = [];
		public string[] BossLabels = [];
		public List<(string Label, int Id)> Players = [];
		public string Duty = string.Empty;
		public string Where = string.Empty;
	}

	private static void DrawFFLogs()
	{
		using (UiSection.Begin("fflogs_client", "FFLogs API client"))
		{
			DrawFflogsClient();
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space2));

		using (UiSection.Begin("fflogs_log", "Plans from a log"))
		{
			DrawFflogsLog();
		}
	}

	private static void DrawFflogsClient()
	{
		if (!_logClientLoaded)
		{
			_logClientLoaded = true;
			_logClientId = FflogsCredentials.ClientId;
			_logClientSecret = FflogsCredentials.ClientSecret;
		}

		Muted("MitRhythm reads logs with your own free FFLogs API client. On fflogs.com, Create Client: any name, redirect URL " +
			"https://localhost, Public Client unticked. Paste its client ID and secret here (the secret is only shown once). " +
			"They're kept on this PC in fflogs.json in MitRhythm's config folder.");
		ImGui.Dummy(new Vector2(0f, Ui.Space1));

		var width = MathF.Min(360f * Scale, UiRow.MaxControlWidth());
		var changed = false;

		var row = UiRow.Begin("Client ID", null, new Vector2(width, UiWidgets.ComboHeight));
		ImGui.SetCursorScreenPos(row.ControlPosition);
		_ = UiWidgets.TextInput("##fflogs_client_id", "Client ID", ref _logClientId, 128, width);
		changed |= ImGui.IsItemDeactivatedAfterEdit();
		UiRow.End(row);

		row = UiRow.Begin("Client secret", null, new Vector2(width, UiWidgets.ComboHeight));
		ImGui.SetCursorScreenPos(row.ControlPosition);
		_ = UiWidgets.TextInput("##fflogs_client_secret", "Client secret", ref _logClientSecret, 128, width, ImGuiInputTextFlags.Password);
		changed |= ImGui.IsItemDeactivatedAfterEdit();
		UiRow.End(row);

		if (changed)
		{
			SaveFflogsClient();
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space1));
		if (UiWidgets.Button("##fflogs_clients", "Open FFLogs API clients", UiButtonStyle.Tonal, FontAwesomeIcon.ExternalLinkAlt,
			tooltip: FflogsClientsUrl))
		{
			Dalamud.Utility.Util.OpenLink(FflogsClientsUrl);
		}

		ImGui.SameLine(0f, Ui.Space3);
		ImGui.AlignTextToFramePadding();
		using (ImRaii.PushColor(ImGuiCol.Text, FflogsCredentials.IsSet ? Ui.Scheme.OnSurfaceVariant : Ui.Scheme.Tertiary))
		{
			ImGui.TextUnformatted(FflogsCredentials.IsSet ? "Saved." : "Not set yet.");
		}
	}

	private static void SaveFflogsClient() => FflogsCredentials.Set(_logClientId, _logClientSecret);

	private static void DrawFflogsLog()
	{
		Muted("Paste the link of a pull: open the report on fflogs.com, click the pull, copy the address bar. Use a kill: " +
			"a wipe cuts the timeline short. The plans take the mitigation and party heals each player used in that pull, " +
			"and go straight into your Timelines folder.");
		ImGui.Dummy(new Vector2(0f, Ui.Space1));

		var busy = LogImport.Busy;
		const string readLabel = "Read log";
		var buttonWidth = UiWidgets.ButtonHeight + ImGui.CalcTextSize(readLabel).X + (Ui.Space3 * 2f);
		var urlWidth = MathF.Max(120f * Scale, ImGui.GetContentRegionAvail().X - buttonWidth - Ui.Space2);
		var enter = UiWidgets.TextInput("##fflogs_url", "https://www.fflogs.com/reports/...#fight=12", ref _logUrl, 512, urlWidth,
			ImGuiInputTextFlags.EnterReturnsTrue);
		ImGui.SameLine(0f, Ui.Space2);
		using (ImRaii.Disabled(busy || string.IsNullOrWhiteSpace(_logUrl)))
		{
			if ((UiWidgets.Button("##fflogs_read", readLabel, UiButtonStyle.Filled, FontAwesomeIcon.Download,
				tooltip: "Reads the report's pulls and players.") || enter) && !busy && !string.IsNullOrWhiteSpace(_logUrl))
			{
				SaveFflogsClient();
				LogImport.ReadLog(_logUrl.Trim());
			}
		}

		if (busy)
		{
			ImGui.Dummy(new Vector2(0f, Ui.Space1));
			var dots = new string('.', 1 + (int)(ImGui.GetTime() * 2 % 3));
			ImGui.TextUnformatted($"{LogImport.Status.TrimEnd('.')}{dots}");
			if (UiWidgets.Button("##fflogs_cancel", "Stop", UiButtonStyle.Tonal, FontAwesomeIcon.Stop))
			{
				LogImport.Cancel();
			}
		}

		if (LogImport.Error is { } error)
		{
			ImGui.Dummy(new Vector2(0f, Ui.Space1));
			_ = UiWidgets.Banner("##fflogs_error", error, UiSeverity.Error, FontAwesomeIcon.ExclamationTriangle);
		}

		if (LogImport.Report == null)
		{
			return;
		}

		UiWidgets.Divider(6f);
		using (ImRaii.Disabled(busy))
		{
			DrawFflogsPicks();
		}

		DrawFflogsPending();
		DrawFflogsDone();
	}

	private static void DrawFflogsPicks()
	{
		var pulls = LogImport.Pulls;
		if (pulls.Count == 0)
		{
			return;
		}

		// A new report: start from the pull the link points at, every player picked.
		var pick = _logPick;
		if (pick.Version != LogImport.ReportVersion)
		{
			pick.Version = LogImport.ReportVersion;
			pick.Pull = -1;
			pick.PullLabels = new string[pulls.Count];
			for (var i = 0; i < pulls.Count; i++)
			{
				pick.PullLabels[i] = LogImport.PullLabel(pulls[i]);
			}

			SelectFflogsPull(Math.Clamp(LogImport.DefaultPull, 0, pulls.Count - 1));
		}

		var width = ComboWidthFor(pick.PullLabels);
		var row = UiRow.Begin("Pull", "A kill works best.", new Vector2(width, UiWidgets.ComboHeight));
		ImGui.SetCursorScreenPos(row.ControlPosition);
		var index = pick.Pull;
		if (UiWidgets.Combo("##fflogs_pull", ref index, pick.PullLabels, width) && index != pick.Pull)
		{
			SelectFflogsPull(index);
		}

		UiRow.End(row);
		var pull = pulls[Math.Clamp(pick.Pull, 0, pulls.Count - 1)];

		if (pick.BossLabels.Length > 1)
		{
			width = ComboWidthFor(pick.BossLabels);
			row = UiRow.Begin("Boss", "FFLogs logs a dungeon run as one pull; each boss gets its own timeline.",
				new Vector2(width, UiWidgets.ComboHeight));
			ImGui.SetCursorScreenPos(row.ControlPosition);
			_ = UiWidgets.Combo("##fflogs_boss", ref _logBoss, pick.BossLabels, width);
			UiRow.End(row);
		}

		var on = _logNewTimeline;
		row = UiRow.Begin("New timeline", "Make a separate timeline, with this pull's hits, even when the duty already has one.", UiRow.ToggleSize());
		ImGui.SetCursorScreenPos(row.ControlPosition);
		if (UiRow.Toggle("##fflogs_new_timeline", ref on))
		{
			_logNewTimeline = on;
		}

		UiRow.End(row);

		var name = LogRules.CleanPlanName(_logPlanName);
		var nameWidth = MathF.Min(240f * Scale, UiRow.MaxControlWidth());
		row = UiRow.Begin("Plan name", name.Length == 0
			? "Empty: the plans get the usual names (Default.SCH, MT.WAR ...), so they're used right away, replacing built-in plans " +
				"of the same name."
			: $"Files like MT ({name}).WAR.plan.csv. Pick them in the Plan tab; the built-in plans stay the default.",
			new Vector2(nameWidth, UiWidgets.ComboHeight));
		ImGui.SetCursorScreenPos(row.ControlPosition);
		_ = UiWidgets.TextInput("##fflogs_plan_name", "e.g. Static", ref _logPlanName, 128, nameWidth);
		UiRow.End(row);

		if (pick.NewTimeline != _logNewTimeline)
		{
			RefreshFflogsPreview(pull);
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space1));
		ImGui.TextUnformatted(pick.Duty);
		Muted(pick.Where);

		ImGui.Dummy(new Vector2(0f, Ui.Space2));
		if (pick.Players.Count == 0)
		{
			Muted("Nobody in this pull plays a job with CD plans.");
			return;
		}

		ImGui.TextUnformatted("Make plans for");
		var avail = ImGui.GetContentRegionAvail().X;
		var used = 0f;
		foreach (var (label, id) in pick.Players)
		{
			var selected = _logPlayers.Contains(id);
			var icon = selected ? FontAwesomeIcon.Check : FontAwesomeIcon.None;
			var chipWidth = UiWidgets.ChipWidth(label, icon);
			if (used > 0f && used + Ui.Space1 + chipWidth <= avail)
			{
				ImGui.SameLine(0f, Ui.Space1);
				used += Ui.Space1 + chipWidth;
			}
			else
			{
				used = chipWidth;
			}

			if (UiWidgets.Chip($"##fflogs_player_{id}", label, selected, icon, string.Empty))
			{
				if (!_logPlayers.Remove(id))
				{
					_ = _logPlayers.Add(id);
				}
			}
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space2));
		using (ImRaii.Disabled(_logPlayers.Count == 0))
		{
			if (UiWidgets.Button("##fflogs_make", "Make timeline and plans", UiButtonStyle.Filled, FontAwesomeIcon.Magic,
				tooltip: "Reads the pull and writes the files into your Timelines folder. Asks first if a file is already there.") &&
				_logPlayers.Count > 0 && !LogImport.Busy)
			{
				LogImport.Build(pull, pick.BossLabels.Length > 1 ? _logBoss : 0, [.. _logPlayers], _logNewTimeline, _logPlanName);
			}
		}
	}

	private static void SelectFflogsPull(int index)
	{
		var pick = _logPick;
		var pulls = LogImport.Pulls;
		if (LogImport.Report is not { } report || index < 0 || index >= pulls.Count)
		{
			return;
		}

		pick.Pull = index;
		var pull = pulls[index];

		var bosses = LogImport.BossNames(pull);
		pick.BossLabels = new string[bosses.Count > 0 ? bosses.Count + 1 : 0];
		if (bosses.Count > 0)
		{
			pick.BossLabels[0] = "Every boss";
			for (var i = 0; i < bosses.Count; i++)
			{
				pick.BossLabels[i + 1] = $"{i + 1}. {bosses[i]}";
			}
		}

		_logBoss = 0;

		var actors = LogPlanBuilder.ActorMap(report);
		var found = LogPlanBuilder.PlanPlayers(actors, LogPlanBuilder.RealPlayers(actors, pull));
		var labels = LogPlanBuilder.PlayerLabels(found);
		pick.Players = new List<(string Label, int Id)>(found.Count);
		_logPlayers.Clear();
		for (var i = 0; i < found.Count; i++)
		{
			pick.Players.Add((labels[i], found[i].Actor.Id));
			_ = _logPlayers.Add(found[i].Actor.Id);
		}

		RefreshFflogsPreview(pull);
	}

	private static void RefreshFflogsPreview(LogFight pull)
	{
		var pick = _logPick;
		pick.NewTimeline = _logNewTimeline;
		try
		{
			(pick.Duty, pick.Where) = LogImport.Preview(pull, _logNewTimeline);
		}
		catch (Exception ex)
		{
			pick.Duty = pull.Name;
			pick.Where = $"Couldn't look for the duty's timeline: {ex.Message}";
		}
	}

	// Built, but some files are already there: replace them or keep them.
	private static void DrawFflogsPending()
	{
		if (LogImport.Pending is not { } pending)
		{
			return;
		}

		List<string> files = [];
		foreach (var o in pending)
		{
			foreach (var name in o.Existing)
			{
				files.Add(Path.Combine(LogImport.Display(o.Folder), name));
			}
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space2));
		_ = UiWidgets.Banner("##fflogs_replace", $"Already there: {string.Join(", ", files)}. Replace them with the new ones?",
			UiSeverity.Warning, FontAwesomeIcon.ExclamationTriangle);
		ImGui.Dummy(new Vector2(0f, Ui.Space1));
		if (UiWidgets.Button("##fflogs_replace_yes", "Replace", UiButtonStyle.Filled, FontAwesomeIcon.Check))
		{
			LogImport.ConfirmReplace();
		}

		ImGui.SameLine(0f, Ui.Space2);
		if (UiWidgets.Button("##fflogs_replace_no", "Keep the old ones", UiButtonStyle.Tonal, FontAwesomeIcon.Times))
		{
			LogImport.DiscardPending();
		}

		DrawFflogsOutputs(pending, written: false);
	}

	private static void DrawFflogsDone()
	{
		if (LogImport.Done is not { } done)
		{
			return;
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space2));
		DrawFflogsOutputs(done, written: true);
	}

	private static void DrawFflogsOutputs(List<LogOutput> outputs, bool written)
	{
		for (var i = 0; i < outputs.Count; i++)
		{
			var o = outputs[i];
			UiWidgets.Divider(6f);
			ImGui.TextUnformatted(written && o.Files.Count > 0 ? $"{o.Title}: done" : o.Title);
			foreach (var (text, kind) in o.Lines)
			{
				using (ImRaii.PushColor(ImGuiCol.Text, kind == LogLineKind.Warn ? Ui.Scheme.Tertiary : Ui.Scheme.OnSurfaceVariant))
				{
					ImGui.TextWrapped(text);
				}
			}

			if (written && o.Files.Count > 0)
			{
				ImGui.Dummy(new Vector2(0f, Ui.Space1));
				if (UiWidgets.Button($"##fflogs_open_{i}", "Open folder", UiButtonStyle.Tonal, FontAwesomeIcon.FolderOpen, tooltip: o.Folder))
				{
					OpenFolder(o.Folder);
				}
			}
		}
	}
}
