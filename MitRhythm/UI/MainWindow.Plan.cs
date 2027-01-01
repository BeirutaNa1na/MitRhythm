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

		if (PlanFiles.SharedAction(_job) is { } shared && PartyPositions.Get(_job, plan.Folder) is { } position && !plan.Rows.Exists(r => r.Info?.English == shared))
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
		var files = PlanFiles.JobPlans(folder.Path, _job);
		var used = PlanFiles.FindPlan(folder.Path, _job);
		var line = new Line();
		if (files.Count > 1)
		{
			var labels = files.ConvertAll(f => $"Plan: {PlanFiles.PlanLabel(f, _job)}{(PlanFiles.IsOwn(f) ? " (yours)" : string.Empty)}");
			var plan = files.IndexOf(PlanFiles.FindUsualPlan(folder.Path, _job));
			var width = MathF.Min(ImGui.GetContentRegionAvail().X, labels.Max(UiWidgets.ComboWidthFor));
			line.Next(width, UiWidgets.ComboHeight, GameParts.DropDown.Centre);
			if (UiWidgets.Combo("##plan", ref plan, labels, width) && plan >= 0)
			{
				PlanFiles.ChoosePlan(folder.Path, _job, files[plan]);
				FightClock.Reload();
			}
		}

		DrawPosition(line);
		DrawSheet(folder, line);
		DrawFileButtons(folder.Path, used, line);
		line.End();
		if (UsesSheet(folder) && SheetText(folder, used) is { Length: > 0 } sheet)
		{
			Muted(sheet);
		}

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
			var other = from != null && PartyPositions.RoleOf(_job) == Role.Ranged && Path.GetFileName(from.Value.Path).Split('.')[^3] is var name and not PlanFiles.PartyMit ? name : string.Empty;
			Muted($"Only {shared} is planned for {_job} here{(other.Length > 0 ? $", at the times of the {other} plan" : string.Empty)}.");
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space1));
	}

	// Controls side by side, their faces on one middle line whatever their shadows; a new line when one doesn't fit.
	private sealed class Line
	{
		private readonly Vector2 _start = ImGui.GetCursorScreenPos();
		private readonly float _width = ImGui.GetContentRegionAvail().X;
		private float _x;
		private float _y;

		private static float Gap => 16f * Scale;

		private static float Height => MathF.Max(UiWidgets.ButtonHeight, UiWidgets.ComboHeight);

		private static float Middle => MathF.Max(UiWidgets.ButtonHeight * GameParts.Button.Centre, UiWidgets.ComboHeight * GameParts.DropDown.Centre);

		/// <summary>What's left for the next control on this line.</summary>
		public float Room => _width - _x - (_x > 0f ? Gap : 0f);

		/// <summary>Puts the cursor where the next control goes. Centre: where its middle is, as a share of its height.</summary>
		public void Next(float width, float height, float centre, bool right = false)
		{
			if (_x > 0f && width > Room)
			{
				_x = 0f;
				_y += Height;
			}

			var x = right ? MathF.Max(0f, _width - width) : _x > 0f ? _x + Gap : 0f;
			ImGui.SetCursorScreenPos(_start + new Vector2(x, _y + Middle - (height * centre)));
			_x = x + width;
		}

		public void End()
		{
			ImGui.SetCursorScreenPos(_start);
			ImGui.Dummy(new Vector2(_width, _x > 0f ? _y + Height : 0f));
		}
	}

	private void DrawPosition(Line line)
	{
		var options = PartyPositions.Options(_job);
		if (options.Length < 2 || PartyPositions.Get(_job, _dutyPath) == null)
		{
			return;
		}

		var ranged = PartyPositions.RoleOf(_job) == Role.Ranged;
		var segments = Array.ConvertAll(options, o => new UiSegment(PartyPositions.Name(o), Tooltip: o switch
		{
			PartyPosition.MT or PartyPosition.OT => "Picks the tank plan.",
			PartyPosition.M1 or PartyPosition.M2 => "Picks which Feints are yours.",
			PartyPosition.R2 => "The caster's Addles are yours.",
			PartyPosition.R1 => "The ranged's party mitigation times are yours.",
			_ when ranged => "You take a melee's place as a second ranged, with party mitigation at other times than the first.",
			_ => "You take a melee's place as a second caster, with that one's Addles.",
		}));
		line.Next(UiWidgets.SegmentedWidth(segments), UiWidgets.SegmentedHeight, GameParts.Toggle.Centre);
		var picked = UiWidgets.SegmentedButtons("##position", segments, Array.IndexOf(options, PartyPositions.Get(_job) ?? options[0]));
		if (picked >= 0)
		{
			PartyPositions.Set(_job, options[picked]);
		}
	}

	// Tank plans don't follow a sheet.
	private bool UsesSheet(DutyFolder folder) => folder.Plans.Sheets.Count > 0 && PartyPositions.RoleOf(_job) is not (Role.Tank or Role.None);

	// Whose mit sheet the plan follows, where the fight has one.
	private void DrawSheet(DutyFolder folder, Line line)
	{
		if (!UsesSheet(folder))
		{
			return;
		}

		var segments = Array.ConvertAll(MitSheets.All, static s => new UiSegment(s.ToString(), Tooltip: (s switch
		{
			MitSheet.LPDU => "What Party Finder uses in Europe. Only Dancing Mad has it.",
			MitSheet.NAUR => "The sheet NAUR links for each fight, as Party Finder uses in North America.",
			_ => "\"ikuyamit\" or \"Ikuya Mitty\" in Party Finder. Only Dancing Mad has it.",
		}) + (s == MitSheets.ByServer ? " Usual in your region." : string.Empty) + " Applies to every fight."));
		const string Label = "Mit sheet";
		var label = ImGui.CalcTextSize(Label).X + Ui.Space2;
		line.Next(label + UiWidgets.SegmentedWidth(segments), UiWidgets.SegmentedHeight, GameParts.Toggle.Centre);
		var at = ImGui.GetCursorScreenPos();
		ImGui.GetWindowDrawList().AddText(at + new Vector2(0f, (UiWidgets.SegmentedHeight * GameParts.Toggle.Centre) - (ImGui.GetTextLineHeight() * 0.5f)),
			Ui.U32(Ui.Scheme.OnSurfaceVariant), Label);
		ImGui.SetCursorScreenPos(at + new Vector2(label, 0f));
		var picked = UiWidgets.SegmentedButtons("##sheet", segments, Array.IndexOf(MitSheets.All, MitSheets.Current));
		if (picked >= 0 && MitSheets.All[picked] != MitSheets.Current)
		{
			MitSheets.Pick(MitSheets.All[picked]);
		}
	}

	// Which sheet's times these are, when the button alone doesn't say.
	private string SheetText(DutyFolder folder, string used)
	{
		var sheet = MitSheets.Current;
		if (!folder.Plans.Sheets.Contains(sheet))
		{
			return $"No {sheet} mit sheet for this fight: these are the usual times.";
		}

		var from = PlanFiles.SharedAction(_job) == null ? null : PlanFiles.SharedPlan(folder.Path, _job, used);
		var path = from?.Path ?? used;
		var of = Path.GetFileName(path).Split('.') is { Length: >= 4 } parts ? parts[^3] : string.Empty;
		if (PlanFiles.BracketName(path, of) is { } name && MitSheets.IsName(name))
		{
			return name.Equals(sheet.ToString(), StringComparison.OrdinalIgnoreCase) ? string.Empty : $"{name}'s sheet, which {sheet} links for this fight.";
		}

		return path.Length == 0 ? string.Empty
			: PlanFiles.IsOwn(path) ? $"Your own plan is used, not the {sheet} sheet."
			: sheet == MitSheet.LPDU ? string.Empty // the plans without a name are LPDU's here
			: PartyPositions.Get(_job) == PartyPosition.FakeMelee ? "That sheet has nothing for a Fake melee: these are the usual times."
			: $"Not on the {sheet} sheet: these are the usual times.";
	}

	// At the end of the line: only their icons when the names don't fit.
	private static void DrawFileButtons(string folder, string used, Line line)
	{
		const string Folder = "Open my folder";
		const string Copy = "Copy this plan to edit";
		// Built-in files are replaced by updates, so changes go in a copy.
		var copies = used.Length > 0 && !PlanFiles.IsOwn(used);
		float Width(string open, string copy) => UiWidgets.ButtonWidth(FontAwesomeIcon.FolderOpen, open)
			+ (copies ? Ui.Space1 + UiWidgets.ButtonWidth(FontAwesomeIcon.Copy, copy) : 0f);
		var names = Width(Folder, Copy) <= line.Room;
		var (openLabel, copyLabel) = names ? (Folder, Copy) : (string.Empty, string.Empty);
		line.Next(Width(openLabel, copyLabel), UiWidgets.ButtonHeight, GameParts.Button.Centre, right: true);
		if (UiWidgets.Button("##open_own", openLabel, UiButtonStyle.Tonal, FontAwesomeIcon.FolderOpen,
			tooltip: (names ? string.Empty : $"{Folder}. ") + "Your own timeline and plans for this fight go here."))
		{
			OpenFolder(PlanFiles.OwnFolder(folder));
		}

		if (!copies)
		{
			return;
		}

		ImGui.SameLine(0f, Ui.Space1);
		if (UiWidgets.Button("##copy_plan", copyLabel, UiButtonStyle.Tonal, FontAwesomeIcon.Copy,
			tooltip: (names ? string.Empty : $"{Copy}. ") + "Puts a copy in your folder, which is used from then on. Edit it in any text editor or spreadsheet; delete it to get the built-in one back."))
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

	// Play and stop, the phases, and while previewing the speed and time.
	private void DrawTransport(FightPlan plan)
	{
		// Other picks while it's on: the preview goes on with those.
		if (FightClock.Preview && !FightClock.Previews(plan.Folder, plan.Job))
		{
			ShowPreview(plan, plan.Phases[0], LeadIn, FightClock.Playing);
			_phase = plan.Phases[0];
		}

		var line = new Line();
		DrawPreviewButtons(line, () => ShowPreview(plan, _phase, LeadIn, true));
		if (plan.Phases.Count > 1)
		{
			var phases = plan.Phases.ConvertAll(static p => new UiSegment(p)).ToArray();
			line.Next(UiWidgets.SegmentedWidth(phases), UiWidgets.SegmentedHeight, GameParts.Toggle.Centre);
			var phase = UiWidgets.SegmentedButtons("##phase", phases, plan.Phases.IndexOf(_phase), enabled: !Fighting);
			if (phase >= 0)
			{
				_phase = plan.Phases[phase];
				FightClock.Seek(_phase, LeadIn);
			}
		}

		if (FightClock.Preview)
		{
			DrawPreviewTime(plan, line);
		}

		line.End();
		ImGui.Dummy(new Vector2(0f, Ui.Space1));
	}

	// The speed, the clock, and a slider over what's left of the line.
	private void DrawPreviewTime(FightPlan plan, Line line)
	{
		var speeds = Array.ConvertAll(Speeds, static v => new UiSegment($"{v}x"));
		line.Next(UiWidgets.SegmentedWidth(speeds), UiWidgets.SegmentedHeight, GameParts.Toggle.Centre);
		var speed = UiWidgets.SegmentedButtons("##speed", speeds, Array.IndexOf(Speeds, FightClock.Speed));
		FightClock.Speed = speed >= 0 ? Speeds[speed] : FightClock.Speed;

		var clock = PlanSheet.Clock(FightClock.Time);
		var room = ImGui.CalcTextSize("-00:00.0").X + Ui.Space2;
		var least = room + (120f * Scale);
		line.Next(line.Room >= least ? line.Room : least, UiWidgets.ComboHeight, 0.5f);
		var at = ImGui.GetCursorScreenPos();
		var width = ImGui.GetContentRegionAvail().X - room;
		ImGui.GetWindowDrawList().AddText(at + new Vector2(room - Ui.Space2 - ImGui.CalcTextSize(clock).X, (UiWidgets.ComboHeight - ImGui.GetTextLineHeight()) * 0.5f), Ui.U32(Ui.Scheme.OnSurface), clock);
		ImGui.SetCursorScreenPos(at + new Vector2(room, 0f));
		var time = FightClock.Time;
		if (UiWidgets.Slider("##time", ref time, LeadIn, plan.PhaseEnd(_phase), string.Empty, MathF.Max(60f * Scale, width), step: 0.1f))
		{
			FightClock.Seek(_phase, time);
		}
	}

	// Start, or pause and stop.
	private static void DrawPreviewButtons(Line line, Action start)
	{
		if (!FightClock.Preview)
		{
			const string Label = "Preview timeline";
			line.Next(UiWidgets.ButtonWidth(FontAwesomeIcon.Play, Label), UiWidgets.ButtonHeight, GameParts.Button.Centre);
			if (UiWidgets.Button("##preview", Label, UiButtonStyle.Filled, FontAwesomeIcon.Play, enabled: !Fighting,
				tooltip: "Shows the lane as it goes in the fight, anywhere. A click on the sheet below shows that moment."))
			{
				start();
			}

			return;
		}

		var play = MathF.Max(UiWidgets.ButtonWidth(FontAwesomeIcon.Pause, "Pause"), UiWidgets.ButtonWidth(FontAwesomeIcon.Play, "Play"));
		line.Next(play + Ui.Space1 + UiWidgets.ButtonWidth(FontAwesomeIcon.Stop, "Stop"), UiWidgets.ButtonHeight, GameParts.Button.Centre);
		if (UiWidgets.Button("##play", FightClock.Playing ? "Pause" : "Play", UiButtonStyle.Filled, FightClock.Playing ? FontAwesomeIcon.Pause : FontAwesomeIcon.Play, play))
		{
			FightClock.Playing = !FightClock.Playing;
		}

		ImGui.SameLine(0f, Ui.Space1);
		if (UiWidgets.Button("##stop", "Stop", UiButtonStyle.Tonal, FontAwesomeIcon.Stop))
		{
			FightClock.StopPreview();
		}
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
