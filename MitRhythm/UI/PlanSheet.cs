using MitRhythm.Engine;

namespace MitRhythm.UI;

/// <summary>
/// What covers what in one phase of a plan, as a mitigation sheet: time runs down, the boss's hits are the lines, and
/// every action has a column with a bar for as long as it lasts and a dot on each hit it's there for. A click shows that
/// moment on the lane; one on an action leaves it out.
/// </summary>
internal sealed class PlanSheet
{
	// What happens at one moment: hits (one can also push), or the start of a window.
	private sealed class Line(float time, Mark mark)
	{
		public float Time { get; } = time;
		public Mark Mark { get; } = mark;
		public List<Hit> Hits { get; } = [];

		/// <summary>At 100%. Two at the same time are still under each other.</summary>
		public float Y { get; set; }

		public string Name => Hits is [{ Number: > 1 } hit, ..] ? $"{Mark.Short} ({hit.Number})" : Mark.Short;
		public string Detail => Hits.Count > 0 ? Amount(Mark) : Mark.End > Mark.Start ? $"to {Clock(Mark.End)}" : string.Empty;
		public bool Covered => Hits.Exists(static h => h.CoveredBy.Exists(PressCheck.Active));
	}

	private sealed class Column(string name)
	{
		public string Name { get; } = name;
		public List<PlanRow> Rows { get; } = [];
	}

	// Sizes at 100%.
	private const float LineHeight = 25f;
	private const float MarkHeight = 23f;
	private const float IconSize = 26f;
	private const float LabelHeight = 13f;
	private const float PerSecond = 5f;
	private const float MaxGap = 70f;
	private const float MinColumn = 30f;
	private const float MaxColumn = 44f;
	private const float MarkWidth = 26f;
	private const float EndGap = 6f;
	private const float DetailGap = 8f;

	private readonly List<Line> _lines = [];
	private readonly Dictionary<Hit, Line> _lineOf = [];
	private readonly List<Column> _columns = [];

	// Where a moment is on the sheet: the lines and presses, in time order, further apart than the time between them when
	// they need the room.
	private readonly List<(float Time, float Y)> _points = [];

	private (FightPlan? Plan, string Phase) _built;

	private static float Scale => Ui.Scale;

	public void Draw(FightPlan plan, string phase, float? now, bool follow, Action<float> show)
	{
		if (_built != (plan, phase))
		{
			Build(plan, phase);
			_built = (plan, phase);
		}

		using var child = Dalamud.Interface.Utility.Raii.ImRaii.Child("##sheet",
			new Vector2(-1f, MathF.Max(ImGui.GetContentRegionAvail().Y, 240f * Scale)), false, ImGuiWindowFlags.HorizontalScrollbar);
		if (!child)
		{
			return;
		}

		var s = Ui.Scheme;
		var dl = ImGui.GetWindowDrawList();
		var view = ImGui.GetWindowPos();
		var size = ImGui.GetWindowSize();
		var origin = ImGui.GetCursorScreenPos();
		var header = (IconSize + 10f) * Scale;

		var room = ImGui.GetContentRegionAvail().X;
		var (names, details) = NamesWidth(room - (_columns.Count * MinColumn * Scale));
		var column = Math.Clamp((room - names) / Math.Max(1, _columns.Count), MinColumn * Scale, MaxColumn * Scale);
		var width = names + (column * _columns.Count);
		var end = plan.PhaseEnd(phase);
		var height = header + Y(end) + (LineHeight * Scale);
		var top = origin.Y + header;
		if (follow && now is { } t)
		{
			ImGui.SetScrollY(MathF.Max(0f, header + Y(t) - (size.Y * 0.45f)));
		}

		var clicked = ImGui.InvisibleButton("##sheet_area", new Vector2(MathF.Max(width, room), MathF.Max(height, size.Y - (4f * Scale))));
		var mouse = ImGui.IsItemHovered() ? ImGui.GetIO().MousePos : new Vector2(-1e6f);
		var onHeader = mouse.Y < view.Y + header;
		var half = IconSize * Scale * 0.5f;
		float X(int i) => origin.X + names + (column * (i + 0.5f));

		// What the mouse is on: an action's bar or icon, or a hit.
		PlanRow? overRow = null;
		Column? overColumn = null;
		Line? overLine = null;
		if (mouse.X >= origin.X + names && (int)((mouse.X - origin.X - names) / column) is var at && at < _columns.Count)
		{
			overColumn = onHeader ? _columns[at] : null;
			foreach (var r in _columns[at].Rows)
			{
				var from = top + Y(r.Start);
				if (!onHeader && MathF.Abs(mouse.X - X(at)) <= half && mouse.Y >= from - (IconSize * Scale) && mouse.Y <= MathF.Max(from + (LabelHeight * Scale), top + Y(Until(r))))
				{
					overRow = r;
				}
			}
		}

		if (!onHeader && overRow == null)
		{
			overLine = _lines.Find(l => l.Hits.Count > 0 && MathF.Abs(mouse.Y - top - (l.Y * Scale)) <= LineHeight * Scale * 0.5f);
		}

		DrawLines(dl, view, size, origin, names, details, width, top, overRow, overLine);
		for (var i = 0; i < _columns.Count; i++)
		{
			if (i % 2 == 1)
			{
				dl.AddRectFilled(new Vector2(X(i) - (column * 0.5f), top), new Vector2(X(i) + (column * 0.5f), origin.Y + height), Ui.U32(s.OnSurface, 0.035f));
			}

			foreach (var r in _columns[i].Rows)
			{
				DrawBar(dl, r, X(i), top, overLine != null && overLine.Hits.Exists(h => h.CoveredBy.Contains(r)));
			}
		}

		for (var i = 0; i < _columns.Count; i++)
		{
			foreach (var r in _columns[i].Rows)
			{
				DrawPress(dl, r, new Vector2(X(i), top + Y(r.Start)), overRow == r);
			}
		}

		if (now is { } playhead)
		{
			var y = top + Y(playhead);
			dl.AddLine(new Vector2(origin.X, y), new Vector2(origin.X + MathF.Max(width, room), y), Ui.U32(s.Primary), 2f * Scale);
			dl.AddTriangleFilled(new Vector2(origin.X, y - (6f * Scale)), new Vector2(origin.X + (8f * Scale), y), new Vector2(origin.X, y + (6f * Scale)), Ui.U32(s.Primary));
		}

		// The columns' icons stay on top while the sheet scrolls under them.
		dl.AddRectFilled(new Vector2(view.X, view.Y), new Vector2(view.X + size.X, view.Y + header), Ui.U32(s.SurfaceContainerHigh with { W = 1f }));
		dl.AddLine(new Vector2(view.X, view.Y + header), new Vector2(view.X + size.X, view.Y + header), Ui.U32(s.OutlineVariant), 1f * Scale);
		for (var i = 0; i < _columns.Count; i++)
		{
			var c = new Vector2(X(i), view.Y + (header * 0.5f));
			DrawIcon(dl, _columns[i].Rows[0], c, IconSize * Scale, _columns[i].Rows.Exists(PressCheck.Active) ? 1f : 0.3f);
			if (overColumn == _columns[i])
			{
				dl.AddRect(c - new Vector2(half), c + new Vector2(half), Ui.U32(s.Primary), 4f * Scale, ImDrawFlags.None, 2f * Scale);
			}
		}

		if (overRow != null || overColumn != null || overLine != null)
		{
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
			UiTooltip.Show(overRow != null ? Describe(overRow) : overColumn != null ? Describe(overColumn) : Describe(overLine!));
		}

		if (!clicked)
		{
			return;
		}

		if (overRow != null)
		{
			Leave([overRow]);
		}
		else if (overColumn != null)
		{
			Leave(plan.Rows.FindAll(r => r.Action == overColumn.Name));
		}
		else if (!onHeader)
		{
			show(TimeAt(mouse.Y - top));
		}
	}

	#region Layout

	private void Build(FightPlan plan, string phase)
	{
		_lines.Clear();
		_lineOf.Clear();
		_columns.Clear();
		_points.Clear();
		foreach (var h in plan.Hits)
		{
			if (h.Mark.Phase != phase)
			{
				continue;
			}

			var at = _lines.Find(l => l.Hits[0].IsSameMoment(h));
			if (at == null)
			{
				_lines.Add(at = new Line(h.Time, h.Mark));
			}

			at.Hits.Add(h);
			_lineOf[h] = at;
		}

		foreach (var m in plan.Marks)
		{
			if (m.Phase == phase && !Mark.Lands(m.Kind) && Lists(m.Kind))
			{
				_lines.Add(new Line(m.Start, m));
			}
		}

		_lines.Sort((a, b) => a.Time.CompareTo(b.Time));

		// Columns: what covers hits first, then healing, then the rest; the same order in every phase.
		static int Group(PlanRow r) => r.Effect is { Covers: true } ? 0 : r.Effect != null ? 1 : 2;
		foreach (var r in plan.Rows.OrderBy(Group))
		{
			var column = _columns.Find(c => c.Name == r.Action);
			if (column == null)
			{
				_columns.Add(column = new Column(r.Action));
			}

			if (r.Phase == phase)
			{
				column.Rows.Add(r);
			}
		}

		_ = _columns.RemoveAll(static c => c.Rows.Count == 0);

		// Time to height, at 100%.
		List<(float Time, PlanRow? Row, Line? Line)> events = [.. _lines.Select(static l => (l.Time, (PlanRow?)null, (Line?)l)),
			.. _columns.SelectMany(static c => c.Rows).Select(static r => (r.Start, (PlanRow?)r, (Line?)null))];
		events.Sort(static (a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : (a.Row == null).CompareTo(b.Row == null));
		var (y, time, line, press) = (IconSize, events.Count > 0 ? events[0].Time : 0f, float.MinValue, float.MinValue);
		Dictionary<string, float> last = [];
		foreach (var e in events)
		{
			y += MathF.Min((e.Time - time) * PerSecond, MaxGap);
			time = e.Time;
			if (e.Row == null)
			{
				y = MathF.Max(y, MathF.Max(line + LineHeight, press + LabelHeight));
				e.Line!.Y = line = y;
			}
			else
			{
				y = MathF.Max(y, last.GetValueOrDefault(e.Row.Action, float.MinValue) + IconSize + LabelHeight);
				press = last[e.Row.Action] = y;
			}

			_points.Add((time, y));
		}

		if (_points.Count == 0)
		{
			_points.Add((0f, y));
		}
	}

	private float Y(float time)
	{
		var (first, last) = (_points[0], _points[^1]);
		if (time <= first.Time)
		{
			return (first.Y - MathF.Min((first.Time - time) * PerSecond, first.Y)) * Scale;
		}

		for (var i = 1; i < _points.Count; i++)
		{
			var (a, b) = (_points[i - 1], _points[i]);
			if (time <= b.Time && b.Time > a.Time)
			{
				return (a.Y + ((b.Y - a.Y) * (time - a.Time) / (b.Time - a.Time))) * Scale;
			}
		}

		return (last.Y + MathF.Min((time - last.Time) * PerSecond, MaxGap)) * Scale;
	}

	private float TimeAt(float y)
	{
		y /= Scale;
		var (first, last) = (_points[0], _points[^1]);
		if (y <= first.Y)
		{
			return first.Time - ((first.Y - y) / PerSecond);
		}

		for (var i = 1; i < _points.Count; i++)
		{
			var (a, b) = (_points[i - 1], _points[i]);
			if (y <= b.Y && b.Y > a.Y)
			{
				return a.Time + ((b.Time - a.Time) * (y - a.Y) / (b.Y - a.Y));
			}
		}

		return last.Time + ((y - last.Y) / PerSecond);
	}

	// When its effect is gone: run out, used up by the hit it's for, or renewed by the next use.
	private float Until(PlanRow r)
	{
		if (r.Effect is not { } effect)
		{
			return r.Start;
		}

		var end = effect.UsedUp && r.Hits.Count > 0 ? r.Hits[^1].Time : r.UpUntil(r.Start + r.Cast);
		foreach (var other in _columns.Find(c => c.Name == r.Action)!.Rows)
		{
			end = other.Start > r.Start && PressCheck.Active(other) ? MathF.Min(end, MathF.Max(other.Start, r.Hits.Count > 0 ? r.Hits[^1].Time : 0f)) : end;
		}

		return end;
	}

	private static float TimeWidth => ImGui.CalcTextSize("00:00.0").X + (4f * Scale);

	// What the columns leave, for the names first: the damage is in the tooltip too.
	private (float Width, bool Details) NamesWidth(float room)
	{
		var (name, detail) = (0f, 0f);
		foreach (var l in _lines)
		{
			name = MathF.Max(name, ImGui.CalcTextSize(l.Name).X);
			detail = MathF.Max(detail, ImGui.CalcTextSize(l.Detail).X);
		}

		name = MathF.Min(name, 200f * Scale);
		var rest = TimeWidth + ((MarkWidth + EndGap) * Scale);
		var all = rest + name + (DetailGap * Scale) + detail;
		return room >= all ? (all, true) : (rest + Math.Clamp(room - rest, MathF.Min(name, 110f * Scale), name), false);
	}

	#endregion

	#region Drawing

	private void DrawLines(ImDrawListPtr dl, Vector2 view, Vector2 size, Vector2 origin, float names, bool details, float width, float top, PlanRow? overRow, Line? overLine)
	{
		var s = Ui.Scheme;
		var time = TimeWidth;
		foreach (var l in _lines)
		{
			var y = top + (l.Y * Scale);
			if (y < view.Y - (LineHeight * Scale) || y > view.Y + size.Y + (LineHeight * Scale))
			{
				continue;
			}

			var color = LaneWindow.ColorOf(l.Mark.Kind);
			var (hit, covered) = (l.Hits.Count > 0, l.Covered);
			var lit = overLine == l || (overRow != null && l.Hits.Exists(overRow.Hits.Contains));
			if (lit)
			{
				dl.AddRectFilled(new Vector2(origin.X, y - (LineHeight * Scale * 0.5f)), new Vector2(origin.X + names, y + (LineHeight * Scale * 0.5f)), Ui.U32(s.Primary, 0.2f), 4f * Scale);
			}

			dl.AddLine(new Vector2(origin.X + names, y), new Vector2(origin.X + width, y), Ui.U32(color, lit ? 0.9f : hit ? 0.4f : 0.2f), 1f * Scale);
			var text = y - (ImGui.GetTextLineHeight() * 0.5f);
			var clock = Clock(l.Time);
			dl.AddText(new Vector2(origin.X + time - ImGui.CalcTextSize(clock).X, text), Ui.U32(s.OnSurfaceVariant), clock);
			MarkIcons.Draw(dl, l.Mark.Kind, new Vector2(origin.X + time + (MarkWidth * 0.5f * Scale), y), MarkHeight * Scale, covered || !hit ? 1f : 0.4f);
			var left = origin.X + time + (MarkWidth * Scale);
			var right = origin.X + names - (EndGap * Scale);
			if (details && l.Detail is { Length: > 0 } detail)
			{
				right -= ImGui.CalcTextSize(detail).X;
				dl.AddText(new Vector2(right, text), Ui.U32(s.OnSurfaceVariant), detail);
				right -= DetailGap * Scale;
			}

			var name = UiDraw.Truncate(l.Name, right - left + 1f);
			dl.AddText(new Vector2(left, text), Ui.U32(covered || lit ? s.OnSurface : s.OnSurfaceVariant), name);

			// What else it is: a raidwide that pushes.
			left += ImGui.CalcTextSize(name).X + (MarkWidth * 0.5f * Scale);
			if (l.Hits.Find(h => h.Mark.Kind != l.Mark.Kind) is { } also && left + (MarkWidth * 0.5f * Scale) <= right)
			{
				MarkIcons.Draw(dl, also.Mark.Kind, new Vector2(left, y), MarkHeight * Scale, covered ? 1f : 0.4f);
			}
		}
	}

	private static Vector4 ColorOf(EffectKind kind) => kind switch
	{
		EffectKind.Mitigation => Ui.Scheme.Info,
		EffectKind.Shield => Ui.Scheme.Warning,
		EffectKind.Healing => Ui.Scheme.Success,
		_ => Ui.Scheme.Tertiary,
	};

	private void DrawBar(ImDrawListPtr dl, PlanRow r, float x, float top, bool lit)
	{
		if (r.Effect is not { } effect || !PressCheck.Active(r))
		{
			return;
		}

		var (from, to) = (top + Y(r.Start + r.Cast), top + Y(Until(r)));
		to = r.Hits.Count > 0 ? MathF.Max(to, top + (_lineOf[r.Hits[^1]].Y * Scale)) : to;
		var color = ColorOf(effect.Kind);
		var half = (effect.Covers ? 6f : 2.5f) * Scale;
		dl.AddRectFilled(new Vector2(x - half, from), new Vector2(x + half, MathF.Max(to, from + (3f * Scale))), Ui.U32(color, lit ? 1f : effect.Covers ? 0.75f : 0.55f), 3f * Scale);
		foreach (var h in r.Hits)
		{
			var at = new Vector2(x, top + (_lineOf[h].Y * Scale));
			dl.AddCircleFilled(at, 5.5f * Scale, Ui.U32(Ui.Scheme.Surface));
			dl.AddCircleFilled(at, 4f * Scale, Ui.U32(LaneWindow.ColorOf(h.Mark.Kind)));
		}
	}

	// The icon ends at the moment it's used, with the time under it.
	private static void DrawPress(ImDrawListPtr dl, PlanRow r, Vector2 at, bool over)
	{
		var s = Ui.Scheme;
		var size = IconSize * Scale;
		var on = PressCheck.Active(r);
		var center = at - new Vector2(0f, size * 0.5f);
		DrawIcon(dl, r, center, size, on ? 1f : 0.3f);
		if (over)
		{
			dl.AddRect(center - new Vector2(size * 0.5f), center + new Vector2(size * 0.5f), Ui.U32(s.Primary), 4f * Scale, ImDrawFlags.None, 2f * Scale);
		}

		ImGui.PushFont(Ui.LabelSmall);
		var text = Clock(r.Start, false);
		var width = ImGui.CalcTextSize(text);
		var min = at + new Vector2(-width.X * 0.5f, 0f);
		dl.AddRectFilled(min - new Vector2(2f * Scale, 0f), min + width + new Vector2(2f * Scale, 0f), Ui.U32(s.Surface, 0.8f), 3f * Scale);
		dl.AddText(min, Ui.U32(s.OnSurface, on ? 1f : 0.5f), text);
		ImGui.PopFont();
	}

	private static void DrawIcon(ImDrawListPtr dl, PlanRow r, Vector2 center, float size, float alpha)
	{
		var (min, max) = (center - new Vector2(size * 0.5f), center + new Vector2(size * 0.5f));
		if (UiActionIcon.Image(dl, Icons.Get(r.Icon), min, max, size * 0.14f, alpha))
		{
			_ = UiActionIcon.Frame(dl, min, max, alpha);
			return;
		}

		dl.AddRectFilled(min, max, Ui.U32(Ui.Scheme.SurfaceContainerHighest, alpha), size * 0.14f);
		var letter = r.Action.Length > 0 ? r.Action[..1] : "?";
		dl.AddText(center - (ImGui.CalcTextSize(letter) * 0.5f), Ui.U32(Ui.Scheme.OnSurface, alpha), letter);
	}

	/// <summary>Whether the sheet has a line for these.</summary>
	public static bool Lists(MarkKind kind) => kind is not (MarkKind.Move or MarkKind.BossCast);

	/// <summary>What the colours and the icons of these mechanics mean, as many on a line as fit.</summary>
	public static void Legend(List<MarkKind> kinds)
	{
		var s = Ui.Scheme;
		var dl = ImGui.GetWindowDrawList();
		var start = ImGui.GetCursorScreenPos();
		var width = ImGui.GetContentRegionAvail().X;
		var line = MathF.Max(ImGui.GetTextLineHeight(), MarkHeight * Scale);
		var (x, y) = (0f, 0f);
		void Item(string text, float mark, Action<Vector2> draw, string? tooltip = null)
		{
			var size = mark + (5f * Scale) + ImGui.CalcTextSize(text).X;
			if (x > 0f && x + size > width)
			{
				(x, y) = (0f, y + line + (2f * Scale));
			}

			var at = start + new Vector2(x, y);
			draw(at + new Vector2(mark * 0.5f, line * 0.5f));
			dl.AddText(at + new Vector2(mark + (5f * Scale), (line - ImGui.GetTextLineHeight()) * 0.5f), Ui.U32(s.OnSurfaceVariant), text);
			if (tooltip != null && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(at, at + new Vector2(size, line)))
			{
				UiTooltip.Show(tooltip);
			}

			x += size + (16f * Scale);
		}

		foreach (var kind in kinds)
		{
			var m = MarkIcons.Of(kind);
			Item(m.Name, MarkHeight * Scale, c => MarkIcons.Draw(dl, kind, c, MarkHeight * Scale), m.Meaning);
		}

		foreach (var (kind, text) in (ReadOnlySpan<(EffectKind, string)>)[(EffectKind.Mitigation, "Mitigation"), (EffectKind.Shield, "Shield"), (EffectKind.Invulnerability, "Immunity"), (EffectKind.Healing, "Healing")])
		{
			var half = new Vector2(kind == EffectKind.Healing ? 2.5f : 6f, 6f) * Scale;
			Item(text, half.X * 2f, c => dl.AddRectFilled(c - half, c + half, Ui.U32(ColorOf(kind), 0.8f), 3f * Scale));
		}

		Item("A hit it's for", 11f * Scale, c =>
		{
			dl.AddCircleFilled(c, 5.5f * Scale, Ui.U32(s.Surface));
			dl.AddCircleFilled(c, 4f * Scale, Ui.U32(LaneWindow.ColorOf(MarkKind.Raidwide)));
		});
		ImGui.Dummy(new Vector2(width, y + line));
	}

	#endregion

	#region Text

	private static void Leave(List<PlanRow> rows)
	{
		var off = rows.Exists(static r => !Plugin.Config.RowsOff.Contains(r.Key));
		foreach (var r in rows)
		{
			_ = off ? Plugin.Config.RowsOff.Add(r.Key) : Plugin.Config.RowsOff.Remove(r.Key);
		}

		Plugin.Config.Save();
	}

	private static string LeaveHint(bool off, string where = "") => off ? "Left out. Click to put it back." : $"Click to leave it out{where}.";

	private static string Describe(PlanRow r)
	{
		List<string> lines = [r.Who.Length > 0 ? $"{r.Action} ({r.Who})" : r.Action];
		if (r.Hits.Count > 0)
		{
			lines.Add($"Use at {Clock(r.Start)}. From {Clock(r.Earliest)} to {Clock(r.Latest)} covers it all.");
			lines.Add($"For {string.Join(", ", r.Hits.GroupBy(static h => h.Mark.Short).Select(static g => $"{g.Key} {string.Join(", ", g.Select(static h => Clock(h.Time)))}"))}");
		}
		else
		{
			lines.Add($"Use from {Clock(r.Start)} to {Clock(r.End)}.");
			if (r.Effect is { Covers: true })
			{
				lines.Add("No hit in the timeline is near.");
			}
		}

		if (r.Effect is { } effect)
		{
			lines.Add($"Lasts {effect.Seconds:0}s{(effect.UsedUp ? ", or until it's used up" : string.Empty)}{(r.Cast > 0f ? $", after a {r.Cast:0.0}s cast" : string.Empty)}.");
		}

		if (r.Optional)
		{
			lines.Add("Only in some pulls.");
		}

		lines.Add(LeaveHint(Plugin.Config.RowsOff.Contains(r.Key)));
		return string.Join("\n", lines);
	}

	private static string Describe(Column c) =>
		$"{c.Name}\n{(c.Rows.Count == 1 ? "Once" : $"{c.Rows.Count} times")} in this phase.\n{LeaveHint(c.Rows.TrueForAll(static r => Plugin.Config.RowsOff.Contains(r.Key)), " of the whole plan")}";

	private static string Describe(Line l)
	{
		List<PlanRow> by = [.. l.Hits.SelectMany(static h => h.CoveredBy).Distinct().Where(PressCheck.Active)];
		var on = l.Mark.On switch
		{
			HitOn.Tank => "On a tank",
			HitOn.MainTank => "On the MT",
			HitOn.OffTank => "On the OT",
			HitOn.NonTanks => "On everyone but the tanks",
			_ => string.Empty,
		};
		List<string> lines = [l.Mark.Name, string.Join(", ", new[] { Clock(l.Time), on, Amount(l.Mark) }.Where(static t => t.Length > 0))];
		lines.Add(by.Count > 0 ? $"Covered by {string.Join(", ", by.Select(static r => $"{r.Action} ({Clock(r.Start)})"))}" : "Nothing in this plan covers it.");
		return string.Join("\n", lines);
	}

	private static string Amount(Mark m) => m.Amount > 0f ? $"{m.Amount:0}%{(m.Type.Length > 0 ? $" {m.Type.ToLowerInvariant()}" : string.Empty)}" : m.Type.ToLowerInvariant();

	internal static string Clock(float seconds, bool tenths = true)
	{
		var t = MathF.Round(MathF.Abs(seconds), 1);
		return $"{(seconds < -0.05f ? "-" : string.Empty)}{(int)t / 60}:{(tenths ? (t % 60f).ToString("00.0") : ((int)t % 60).ToString("00"))}";
	}

	#endregion
}
