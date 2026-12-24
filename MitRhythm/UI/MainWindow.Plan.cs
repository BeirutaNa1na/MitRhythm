using ECommons.ExcelServices;
using MitRhythm.Engine;

namespace MitRhythm.UI;

// The Plan tab: a fight's plan for a job, its timeline to look through, and what covers what in it.
internal sealed partial class MainWindow
{
	// A preview starts this long before a phase, so its first actions come down the lane.
	private const float LeadIn = -3f;

	private static readonly float[] Speeds = [0.5f, 1f, 2f, 4f];

	private readonly PlanSheet _sheet = new();
	private string _dutyPath = string.Empty;
	private Job _job = Job.SCH;
	private string _phase = string.Empty;
	private FightPlan? _shown;
	private long _shownStamp;
	private string _shownKey = string.Empty;
	private string _loadedSeen = string.Empty; // the fight and job last followed

	private static bool Fighting => FightClock.Phase != null && !FightClock.Preview;

	private void DrawPlan()
	{
		if (Picked() is not { } folder)
		{
			_ = UiWidgets.EmptyState("##no_duties", "No timelines", "Make one from a log on the FFLogs tab.", FontAwesomeIcon.Music);
			return;
		}

		DrawTitle(folder);
		using (Dalamud.Interface.Utility.Raii.ImRaii.Disabled(Fighting))
		{
			DrawPicks(folder);
		}

		if (Shown() is not { Phases.Count: > 0 } plan)
		{
			return;
		}

		if (plan.Unknown.Count > 0)
		{
			_ = UiWidgets.Banner("##unknown", $"Not actions of {plan.Job}, so they have no icon and aren't checked: {string.Join(", ", plan.Unknown)}",
				UiSeverity.Warning, FontAwesomeIcon.ExclamationTriangle);
		}

		if (PlanFiles.SharedAction(_job) is { } shared && PartyPositions.Get(_job) is { } position && !plan.Rows.Exists(r => r.Info?.English == shared))
		{
			Muted($"No {shared}s planned for the {PartyPositions.Name(position)} in this fight yet.");
		}

		// The phase in view goes with the preview, or the fight.
		var running = FightClock.Phase != null && FightClock.Plan is { } p && p.Folder == plan.Folder && p.Job == plan.Job;
		_phase = running ? FightClock.Phase! : plan.Phases.Contains(_phase) ? _phase : plan.Phases[0];
		DrawTransport(plan);
		if (plan.Hits.Count == 0)
		{
			Muted("This timeline doesn't list the boss's hits, so there's nothing to say about what covers what. One made from a log on the FFLogs tab does.");
		}

		PlanSheet.Legend([.. MarkIcons.All.Select(static m => m.Kind).Where(k => plan.Marks.Exists(m => m.Phase == _phase && m.Kind == k && PlanSheet.Lists(k)))]);
		ImGui.Dummy(new Vector2(0f, Ui.Space1));
		_sheet.Draw(plan, _phase, running ? FightClock.Time : null, running && (Fighting || FightClock.Playing) && !_overSheet, t =>
		{
			if (!Fighting)
			{
				ShowPreview(plan, _phase, t, false);
			}
		});
		_overSheet = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
	}

	// The mouse is on the sheet: it doesn't scroll away on its own.
	private bool _overSheet;

	// The fight in view, or the newest.
	private DutyFolder? Picked()
	{
		var folders = PlanFiles.Folders();
		var folder = folders.Find(f => f.Path == _dutyPath) ?? (folders.Count > 0 ? folders[0] : null);
		_dutyPath = folder?.Path ?? string.Empty;
		return folder;
	}

	#region Picks

	// The fight in view, and the way back to the others.
	private void DrawTitle(DutyFolder folder)
	{
		var s = Ui.Scheme;
		var dl = ImGui.GetWindowDrawList();
		var min = ImGui.GetCursorScreenPos();
		var width = ImGui.GetContentRegionAvail().X;
		var picture = PictureSize(width >= 560f * Scale);
		var height = MathF.Max(picture.Y, UiWidgets.ButtonHeight);
		var back = UiWidgets.ButtonWidth(FontAwesomeIcon.ArrowLeft, "All fights");
		DrawPicture(dl, folder, min, picture);

		var left = picture.X > 0f ? picture.X + Ui.Space3 : 0f;
		var room = width - left - back - Ui.Space2;
		var line = ImGui.GetTextLineHeight();
		var y = (height - (line * 2f) - Ui.Space1) * 0.5f;
		dl.AddText(min + new Vector2(left, y), Ui.U32(s.OnSurface), UiDraw.Truncate(folder.Name, room));
		dl.AddText(min + new Vector2(left, y + line + Ui.Space1), Ui.U32(s.OnSurfaceVariant), UiDraw.Truncate(Status(folder), room));

		ImGui.SetCursorScreenPos(min + new Vector2(width - back, (height - UiWidgets.ButtonHeight) * 0.5f));
		if (UiWidgets.Button("##all_fights", "All fights", UiButtonStyle.Tonal, FontAwesomeIcon.ArrowLeft))
		{
			_tab = Tab.Fights;
		}

		ImGui.SetCursorScreenPos(min);
		ImGui.Dummy(new Vector2(width, height));
		ImGui.Dummy(new Vector2(0f, Ui.Space1));
	}

	// How it's going in the fight the player is in, else what kind of fight it is.
	private static string Status(DutyFolder folder)
	{
		var kind = $"{(folder.Short.Length > 0 ? $"{folder.Short}, " : string.Empty)}{folder.Expansion}, {folder.Category}{(folder.Own ? ", yours" : string.Empty)}";
		return FightClock.Preview || FightClock.Plan is not { } plan || plan.Folder != folder.Path ? kind
			: Fighting ? $"{FightClock.Phase} {PlanSheet.Clock(FightClock.Time)}, last sync {FightClock.LastSync} ({FightClock.LastDrift:+0.0;-0.0}s)"
			: $"You're here. {plan.Rows.FindAll(PressCheck.Counts).Count} {plan.Job} actions, from the pull on.";
	}

	// The job, and the plan and position where there's a choice.
	private void DrawPicks(DutyFolder folder)
	{
		DrawJobs(folder);
		ImGui.Dummy(new Vector2(0f, Ui.Space1));
		var files = PlanFiles.Files(folder.Path, $"*.{_job}.plan.csv");
		var used = PlanFiles.FindPlan(folder.Path, _job);
		var first = true;
		if (files.Count > 1)
		{
			var labels = files.ConvertAll(f => $"Plan: {PlanFiles.PlanLabel(f, _job)}{(IsOwn(f) ? " (yours)" : string.Empty)}");
			var plan = files.IndexOf(used);
			var width = MathF.Min(ImGui.GetContentRegionAvail().X, labels.Max(UiWidgets.ComboWidthFor));
			first = false;
			if (UiWidgets.Combo("##plan", ref plan, labels, width) && plan >= 0)
			{
				PlanFiles.ChoosePlan(folder.Path, _job, files[plan]);
				FightClock.Reload();
			}
		}

		DrawPosition(ref first);
		DrawFileButtons(folder.Path, used, ref first);
		if (!folder.Plans.Any(_job) && files.Count == 0)
		{
			Muted($"No {_job} plan for this fight yet. Make one from a log on the FFLogs tab.");
		}
		else if (PartyPositions.RoleOf(_job) == Role.Tank && PartyPositions.Get(_job) is { } wanted && PartyPositions.OfPlan(used, _job) is { } made && made != wanted)
		{
			Muted($"No {wanted} plan for {_job} here yet: this is the {made} one.");
		}
		else if (PlanFiles.SharedAction(_job) is { } shared && PlanFiles.SharedPlan(folder.Path, _job, used) is var from && (from != null || used.Length > 0) && !folder.Plans.OwnPlan.Contains(_job))
		{
			var other = from != null && PartyPositions.RoleOf(_job) == Role.Ranged ? Path.GetFileName(from.Value.Path).Split('.')[^3] : string.Empty;
			Muted($"Only {shared} is planned for {_job} here{(other.Length > 0 ? $", at the times of the {other} plan" : string.Empty)}.");
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space1));
	}

	// On the line of the one before, if it fits there.
	private static void Next(ref bool first, float width)
	{
		if (!first && ImGui.GetItemRectMax().X + Ui.Space2 + width <= ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X)
		{
			ImGui.SameLine(0f, Ui.Space2);
		}

		first = false;
	}

	private static bool IsOwn(string file) => file.StartsWith(PlanFiles.TimelineRoot, StringComparison.OrdinalIgnoreCase);

	private void DrawPosition(ref bool first)
	{
		var options = PartyPositions.Options(_job);
		if (options.Length < 2)
		{
			return;
		}

		var segments = Array.ConvertAll(options, static o => new UiSegment(PartyPositions.Name(o), Tooltip: o switch
		{
			PartyPosition.MT or PartyPosition.OT => "Picks the tank plan.",
			PartyPosition.M1 or PartyPosition.M2 => "Picks which Feints are yours.",
			PartyPosition.R2 => "The caster's Addles are yours.",
			_ => "You take a melee's place as a second caster, with that one's Addles.",
		}));
		Next(ref first, UiWidgets.SegmentedWidth(segments));
		var picked = UiWidgets.SegmentedButtons("##position", segments, Array.IndexOf(options, PartyPositions.Get(_job) ?? options[0]));
		if (picked >= 0)
		{
			PartyPositions.Set(_job, options[picked]);
		}
	}

	private static void DrawFileButtons(string folder, string used, ref bool first)
	{
		const string Folder = "Open my folder";
		const string Copy = "Copy this plan to edit";
		Next(ref first, UiWidgets.ButtonWidth(FontAwesomeIcon.FolderOpen, Folder));
		if (UiWidgets.Button("##open_own", Folder, UiButtonStyle.Tonal, FontAwesomeIcon.FolderOpen,
			tooltip: "Your own timeline and plans for this fight go here."))
		{
			OpenFolder(PlanFiles.OwnFolder(folder));
		}

		// Built-in files are replaced by updates, so changes go in a copy.
		if (used.Length == 0 || IsOwn(used))
		{
			return;
		}

		Next(ref first, UiWidgets.ButtonWidth(FontAwesomeIcon.Copy, Copy));
		if (UiWidgets.Button("##copy_plan", Copy, UiButtonStyle.Tonal, FontAwesomeIcon.Copy,
			tooltip: "Puts a copy in your folder, which is used from then on. Edit it in any text editor or spreadsheet; delete it to get the built-in one back."))
		{
			var own = PlanFiles.OwnFolder(folder);
			_ = Directory.CreateDirectory(own);
			File.Copy(used, Path.Combine(own, Path.GetFileName(used)), false);
			PlanFiles.Rescan();
			FightClock.Reload();
			UiSnackbar.Show($"Copied {Path.GetFileName(used)}", "Open folder", () => OpenFolder(own));
		}
	}

	// The jobs as on the Fights tab, as many as fit in a row.
	private void DrawJobs(DutyFolder folder)
	{
		var size = 32f * Scale;
		var x = 0f;
		var width = ImGui.GetContentRegionAvail().X;
		foreach (var planned in PlannedIn(folder))
		{
			if (x > 0f && x + size <= width)
			{
				ImGui.SameLine(0f, Ui.Space1);
			}
			else
			{
				x = 0f;
			}

			x += size + Ui.Space1;
			if (JobIcon(planned, size))
			{
				_job = planned.Pick(_job);
			}
		}
	}

	#endregion

	#region Preview

	// Play, stop, speed and time, and the phases.
	private void DrawTransport(FightPlan plan)
	{
		// Other picks while it's on: the preview goes on with those.
		if (FightClock.Preview && !FightClock.Previews(plan.Folder, plan.Job))
		{
			ShowPreview(plan, plan.Phases[0], LeadIn, FightClock.Playing);
			_phase = plan.Phases[0];
		}

		if (PreviewButtons(() => ShowPreview(plan, _phase, LeadIn, true)))
		{
			ImGui.SameLine(0f, Ui.Space2);
			var speed = UiWidgets.SegmentedButtons("##speed", Array.ConvertAll(Speeds, static v => new UiSegment($"{v}x")), Array.IndexOf(Speeds, FightClock.Speed));
			FightClock.Speed = speed >= 0 ? Speeds[speed] : FightClock.Speed;
			ImGui.SameLine(0f, Ui.Space3);

			var clock = PlanSheet.Clock(FightClock.Time);
			var at = ImGui.GetCursorScreenPos();
			var room = ImGui.CalcTextSize("-00:00.0").X + Ui.Space2;
			ImGui.GetWindowDrawList().AddText(at + new Vector2(room - Ui.Space2 - ImGui.CalcTextSize(clock).X, (UiWidgets.ButtonHeight - ImGui.GetTextLineHeight()) * 0.5f), Ui.U32(Ui.Scheme.OnSurface), clock);
			ImGui.SetCursorScreenPos(at + new Vector2(room, (UiWidgets.ButtonHeight - UiWidgets.ComboHeight) * 0.5f));
			var time = FightClock.Time;
			if (UiWidgets.Slider("##time", ref time, LeadIn, plan.PhaseEnd(_phase), string.Empty, MathF.Max(60f * Scale, ImGui.GetContentRegionAvail().X), step: 0.1f))
			{
				FightClock.Seek(_phase, time);
			}
		}

		if (plan.Phases.Count > 1)
		{
			ImGui.Dummy(new Vector2(0f, Ui.Space1));
			var phase = UiWidgets.SegmentedButtons("##phase", plan.Phases.ConvertAll(static p => new UiSegment(p)).ToArray(), plan.Phases.IndexOf(_phase), enabled: !Fighting);
			if (phase >= 0)
			{
				_phase = plan.Phases[phase];
				FightClock.Seek(_phase, LeadIn);
			}
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space1));
	}

	// Start, or pause and stop. True while there is a preview.
	private static bool PreviewButtons(Action start)
	{
		if (!FightClock.Preview)
		{
			if (UiWidgets.Button("##preview", "Preview timeline", UiButtonStyle.Filled, FontAwesomeIcon.Play, enabled: !Fighting,
				tooltip: "Shows the lane as it goes in the fight, anywhere. A click on the sheet below shows that moment."))
			{
				start();
			}

			return false;
		}

		if (UiWidgets.Button("##play", FightClock.Playing ? "Pause" : "Play", UiButtonStyle.Filled, FightClock.Playing ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play,
			MathF.Max(UiWidgets.ButtonWidth(FontAwesomeIcon.Pause, "Pause"), UiWidgets.ButtonWidth(FontAwesomeIcon.Play, "Play"))))
		{
			FightClock.Playing = !FightClock.Playing;
		}

		ImGui.SameLine(0f, Ui.Space1);
		if (UiWidgets.Button("##stop", "Stop", UiButtonStyle.Tonal, FontAwesomeIcon.Stop))
		{
			FightClock.StopPreview();
		}

		return FightClock.Preview;
	}

	private static void ShowPreview(FightPlan plan, string phase, float time, bool play)
	{
		if (FightClock.Previews(plan.Folder, plan.Job))
		{
			FightClock.Seek(phase, time);
		}
		else
		{
			FightClock.StartPreview(plan.Folder, plan.Job, phase, time, play);
		}
	}

	#endregion

	// The picked plan, read again when it or its files change (looked at twice a second).
	private FightPlan? Shown()
	{
		if (_shown != null && _shown.Folder == _dutyPath && _shown.Job == _job && ImGui.GetFrameCount() % 30 != 0)
		{
			return _shown;
		}

		var path = PlanFiles.FindPlan(_dutyPath, _job);
		var shared = PlanFiles.SharedPlan(_dutyPath, _job, path);
		var key = $"{_dutyPath}|{_job}|{PartyPositions.Get(_job)}|{path}|{shared?.Path}";
		var stamp = FightPlan.Stamp(_dutyPath, path, shared?.Path ?? string.Empty);
		if (_shown == null || key != _shownKey || stamp != _shownStamp)
		{
			_shown = FightPlan.Load(_dutyPath, _job, path, shared?.Path ?? string.Empty, shared?.Action ?? string.Empty);
			(_shownKey, _shownStamp) = (key, stamp);
		}

		return _shown;
	}
}
