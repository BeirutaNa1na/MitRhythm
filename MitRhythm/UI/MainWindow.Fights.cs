using Dalamud.Interface.Utility.Raii;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using MitRhythm.Engine;

namespace MitRhythm.UI;

// The Fights tab: every fight there's a timeline for, which jobs have a plan in it, and the way to that plan.
internal sealed partial class MainWindow
{
	// The Duty Finder's pictures, without their faded edge.
	private const float PictureAspect = 1128f / 360f;
	private static readonly Vector2 PictureEdge = new(0.014f, 0.045f);

	private string _search = string.Empty;
	private string _category = string.Empty;
	private string _expansion = string.Empty;
	private bool _onlyMyJob;
	private Job _playerJob = Job.ADV;

	// Goes with the player: the job they change to, and the fight they enter.
	private void Follow()
	{
		if (Svc.Objects.LocalPlayer is { } player && (Job)player.ClassJob.RowId is var job && job != _playerJob)
		{
			_playerJob = job;
			_job = PartyPositions.RoleOf(job) != Role.None ? job : _job;
		}

		if (FightClock.Plan is { } live && !FightClock.Preview && _loadedSeen != $"{live.Folder}|{live.Job}")
		{
			_loadedSeen = $"{live.Folder}|{live.Job}";
			(_dutyPath, _job) = (live.Folder, live.Job);
			_tab = _tab == Tab.Fights ? Tab.Plan : _tab;
		}
	}

	private void DrawFights()
	{
		var all = PlanFiles.Folders();
		if (all.Count == 0)
		{
			_ = UiWidgets.EmptyState("##no_fights", "No fights yet", "Make a timeline and plans from a log on the FFLogs tab.", FontAwesomeIcon.Music);
			return;
		}

		DrawFilters(all);
		using var list = ImRaii.Child("##fights", new Vector2(-1f, -1f));
		if (!list)
		{
			return;
		}

		var found = Sorted(all.FindAll(Matches));
		var heading = string.Empty;
		foreach (var f in found)
		{
			var group = C.Sort switch { FightSort.Kind => f.Category, FightSort.Name => string.Empty, _ => f.Expansion };
			if (group != heading)
			{
				heading = group;
				UiWidgets.SectionLabel(heading);
			}

			DrawFight(f, all.Exists(o => o != f && o.Duty == f.Duty));
		}

		if (found.Count == 0)
		{
			_ = UiWidgets.EmptyState("##none_found", "Nothing found", _onlyMyJob ? $"No fight like that has a {_job} plan yet." : "No timeline for a fight like that yet.", FontAwesomeIcon.Search);
		}

		Gap();
		Muted("Missing one? Make its timeline and plans from a log on the FFLogs tab.");
	}

	private void DrawFilters(List<DutyFolder> all)
	{
		// The search, and only the fights with a plan for the job.
		var mine = $"{_job} plans only";
		var picture = Icons.Get(Icons.OfJob(_job));
		var chip = UiWidgets.ChipWidth(mine, texture: picture);
		var width = ImGui.GetContentRegionAvail().X;
		var start = ImGui.GetCursorScreenPos();
		_ = UiWidgets.TextInput("##search", "Search: name, FRU, Savage ...", ref _search, 60, MathF.Max(width - chip - Ui.Space2, 120f * Scale));
		ImGui.SetCursorScreenPos(start + new Vector2(width - chip, (UiWidgets.ComboHeight - UiWidgets.ChipHeight) * 0.5f));
		if (UiWidgets.Chip("##mine", mine, _onlyMyJob, tooltip: "Only fights with a plan for this job: yours, or the last one you picked.", texture: picture))
		{
			_onlyMyJob = !_onlyMyJob;
		}

		ImGui.SetCursorScreenPos(new Vector2(start.X, start.Y + UiWidgets.ComboHeight + Ui.Space1));

		// What kind, from when, and in what order.
		var line = new Line();
		List<string> kinds = [.. all.Select(static f => f.Category).Distinct().OrderBy(PlanFiles.Rank)];
		_category = kinds.Contains(_category) ? _category : string.Empty;
		if (kinds.Count > 1)
		{
			var segments = kinds.Select(static c => new UiSegment(c)).Prepend(new UiSegment("All")).ToArray();
			line.Next(UiWidgets.SegmentedWidth(segments), UiWidgets.SegmentedHeight, GameParts.Toggle.Centre);
			var picked = UiWidgets.SegmentedButtons("##category", segments, kinds.IndexOf(_category) + 1);
			_category = picked > 0 ? kinds[picked - 1] : picked == 0 ? string.Empty : _category;
		}

		List<string> expansions = [.. all.OrderByDescending(static f => f.ExpansionOrder).Select(static f => f.Expansion).Distinct()];
		_expansion = expansions.Contains(_expansion) ? _expansion : string.Empty;
		if (expansions.Count > 1)
		{
			List<string> labels = ["All expansions", .. expansions];
			_ = Pick("##expansion", line, labels, expansions.IndexOf(_expansion) + 1, out var picked);
			_expansion = picked > 0 ? expansions[picked - 1] : string.Empty;
		}

		if (Pick("##sort", line, SortNames, (int)C.Sort, out var sort))
		{
			C.Sort = (FightSort)sort;
			C.Save();
		}

		line.End();
		ImGui.Dummy(new Vector2(width, Ui.Space1));
	}

	private static readonly string[] SortNames = ["Newest first", "Oldest first", "By kind", "By name"];

	// A drop-down on the line of the one before, if it fits there. True when changed.
	private static bool Pick(string id, Line line, IReadOnlyList<string> labels, int current, out int picked)
	{
		var width = MathF.Min(labels.Max(UiWidgets.ComboWidthFor), ImGui.GetContentRegionAvail().X);
		line.Next(width, UiWidgets.ComboHeight, GameParts.DropDown.Centre);
		picked = current;
		return UiWidgets.Combo(id, ref picked, labels, width);
	}

	private static List<DutyFolder> Sorted(List<DutyFolder> fights)
	{
		var newest = fights.OrderByDescending(static f => f.ExpansionOrder).ThenByDescending(static f => f.Order).ThenBy(static f => f.Half);
		return C.Sort switch
		{
			FightSort.Oldest => [.. fights.OrderBy(static f => f.ExpansionOrder).ThenBy(static f => f.Order).ThenBy(static f => f.Half)],
			FightSort.Kind => [.. newest.OrderBy(static f => PlanFiles.Rank(f.Category)).ThenBy(static f => f.Category)],
			FightSort.Name => [.. fights.OrderBy(static f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(static f => f.Half)],
			_ => [.. newest],
		};
	}

	private bool Matches(DutyFolder f) =>
		(_category.Length == 0 || f.Category == _category) && (_expansion.Length == 0 || f.Expansion == _expansion) && (!_onlyMyJob || f.Plans.Any(_job)) &&
		_search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
			Array.Exists([f.Name, f.Short, f.Category, f.Expansion, f.Folder], t => t.Contains(word, StringComparison.OrdinalIgnoreCase)));

	// An icon in the list of who has a plan: a job, or all of the melee, ranged or casters that only have what their role
	// shares (or nothing) there.
	private readonly record struct Planned(Role Role, Job[] Jobs, uint Icon, bool Any, string Tooltip)
	{
		// The player's own job, when the icon stands for several.
		public Job Pick(Job current) => Array.IndexOf(Jobs, current) >= 0 ? current : Jobs[0];
	}

	private static List<Planned> PlannedIn(DutyFolder f)
	{
		List<Planned> result = [];
		foreach (var role in PartyPositions.Jobs.GroupBy(PartyPositions.RoleOf))
		{
			var shared = PlanFiles.SharedAction(role.First());
			foreach (var job in role)
			{
				if (shared == null || f.Plans.OwnPlan.Contains(job))
				{
					result.Add(new Planned(role.Key, [job], Icons.OfJob(job), f.Plans.Any(job), f.Plans.Files.TryGetValue(job, out var files)
						? $"{job}: {string.Join(", ", files.Select(p => PlanFiles.PlanLabel(p, job)))}" : $"No {job} plan yet"));
				}
			}

			Job[] rest = [.. role.Where(j => shared != null && !f.Plans.OwnPlan.Contains(j))];
			if (rest.Length > 0)
			{
				var any = f.Plans.Shared.Contains(role.Key) || Array.Exists(rest, f.Plans.Files.ContainsKey);
				result.Add(new Planned(role.Key, rest, Icons.OfRole(role.Key), any, any ? $"Only {(role.Key == Role.Ranged ? "party mitigation" : shared)}: {string.Join(", ", rest)}"
					: $"No plan yet: {string.Join(", ", rest)}"));
			}
		}

		return result;
	}

	// A fight: its picture and name, the jobs with those that have no plan dimmed, and a button to see it on the lane.
	private void DrawFight(DutyFolder f, bool several)
	{
		var s = Ui.Scheme;
		var dl = ImGui.GetWindowDrawList();
		var pad = Ui.Space2;
		var width = ImGui.GetContentRegionAvail().X;
		var picture = PictureSize(width >= 560f * Scale);
		var line = ImGui.GetTextLineHeight();
		var (icon, gap, play) = (30f * Scale, 2f * Scale, UiWidgets.IconButtonSize);
		var left = pad + (picture.X > 0f ? picture.X + Ui.Space3 : 0f);

		// Where each job's icon goes, a little apart between the roles and on a new line when they don't fit.
		List<(Planned Planned, Vector2 At)> places = [];
		var (x, y) = (left, line + Ui.Space1);
		var role = Role.Tank;
		foreach (var planned in PlannedIn(f))
		{
			x += planned.Role != role ? 6f * Scale : 0f;
			role = planned.Role;
			if (x + icon > width - pad - play - Ui.Space2)
			{
				(x, y) = (left, y + icon + gap);
			}

			places.Add((planned, new Vector2(x, y)));
			x += icon + gap;
		}

		var size = new Vector2(width, (pad * 2f) + MathF.Max(picture.Y, y + icon));
		var min = ImGui.GetCursorScreenPos();
		if (!ImGui.IsRectVisible(min, min + size))
		{
			ImGui.Dummy(size);
			ImGui.Dummy(new Vector2(0f, Ui.Space1 * 0.5f));
			return;
		}

		using var id = ImRaii.PushId(f.Path);
		var over = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, min + size);
		dl.AddRectFilled(min, min + size, Ui.U32(s.SurfaceContainerHighest, over ? 0.45f : 0.22f), Ui.ShapeSmall);
		if (FightClock.Plan is { } live && !FightClock.Preview && live.Folder == f.Path)
		{
			dl.AddRect(min, min + size, Ui.U32(s.Primary, 0.8f), Ui.ShapeSmall, ImDrawFlags.None, 1.5f * Scale); // the one they're in
		}

		DrawPicture(dl, f, min + new Vector2(pad, (size.Y - picture.Y) * 0.5f), picture);
		var text = min + new Vector2(left, pad);
		var room = width - left - pad - play - Ui.Space2;
		var name = UiDraw.Truncate(f.Name, room);
		dl.AddText(text, Ui.U32(s.OnSurface), name);
		var after = ImGui.CalcTextSize(name).X + Ui.Space3;
		var about = string.Join(", ", new[] { f.Short, several ? f.Folder : string.Empty, f.Own ? "yours" : string.Empty }.Where(static t => t.Length > 0));
		if (after + ImGui.CalcTextSize(about).X <= room)
		{
			dl.AddText(text + new Vector2(after, 0f), Ui.U32(s.OnSurfaceVariant), about);
		}

		foreach (var (planned, at) in places)
		{
			ImGui.SetCursorScreenPos(min + at + new Vector2(0f, pad));
			if (JobIcon(planned, icon))
			{
				Open(f, planned.Pick(_job), false);
			}
		}

		ImGui.SetCursorScreenPos(min + new Vector2(width - pad - play, (size.Y - play) * 0.5f));
		var hint = Fighting ? "Not during a pull" : f.Plans.Any(_job) ? $"Preview the {_job} plan on the lane"
			: $"No {_job} plan yet: previews only the mechanics";
		if (UiWidgets.IconButton("##play", FontAwesomeIcon.Play, hint, UiButtonStyle.Filled, enabled: !Fighting))
		{
			Open(f, _job, true);
		}

		// Under the smaller ones: the rest of it.
		ImGui.SetCursorScreenPos(min);
		if (ImGui.InvisibleButton("##fight", size))
		{
			Open(f, _job, false);
		}

		if (ImGui.IsItemHovered())
		{
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		ImGui.Dummy(new Vector2(0f, Ui.Space1 * 0.5f));
	}

	private void Open(DutyFolder f, Job job, bool preview)
	{
		(_dutyPath, _job, _phase, _tab) = (f.Path, job, string.Empty, Tab.Plan);
		if (preview && Shown() is { Phases.Count: > 0 } plan)
		{
			ShowPreview(plan, plan.Phases[0], LeadIn, true);
		}
	}

	private static Vector2 PictureSize(bool shown) => shown ? new Vector2(64f * PictureAspect, 64f) * Scale : Vector2.Zero;

	private static void DrawPicture(ImDrawListPtr dl, DutyFolder f, Vector2 min, Vector2 size)
	{
		if (size.X <= 0f)
		{
			return;
		}

		var round = 6f * Scale;
		if (Icons.Get(f.Image) is { } texture)
		{
			dl.AddImageRounded(texture.Handle, min, min + size, PictureEdge, Vector2.One - PictureEdge, Ui.U32(Vector4.One), round);
		}
		else
		{
			dl.AddRectFilled(min, min + size, Ui.U32(Ui.Scheme.SurfaceContainerHighest), round);
			UiDraw.IconCentered(dl, FontAwesomeIcon.Music, min, min + size, Ui.Scheme.OnSurfaceVariant);
		}

		dl.AddRect(min, min + size, Ui.U32(Ui.Scheme.OutlineVariant, 0.8f), round, ImDrawFlags.None, 1f * Scale);
	}

	// Returns true when clicked. The one in use has a ring.
	private bool JobIcon(in Planned planned, float size)
	{
		var clicked = ImGui.InvisibleButton($"##job_{planned.Icon}", new Vector2(size));
		var alpha = planned.Any ? 1f : 0.2f;
		var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
		var dl = ImGui.GetWindowDrawList();
		var hovered = ImGui.IsItemHovered();
		_ = UiActionIcon.Image(dl, Icons.Get(planned.Icon), min, max, 0f, hovered ? MathF.Max(alpha, 0.7f) : alpha);
		if (Array.IndexOf(planned.Jobs, _job) >= 0)
		{
			dl.AddRect(min, max, Ui.U32(Ui.Scheme.Primary), 5f * Scale, ImDrawFlags.None, 2f * Scale);
		}

		if (hovered)
		{
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
			UiTooltip.Show(planned.Tooltip);
		}

		return clicked;
	}
}
