using Dalamud.Interface.Utility.Raii;

namespace MitRhythm.UI;

public enum UiDensity
{
	Comfortable,
	Compact,
	Tight,
}

/// <summary>
/// The ImGui style of a MitRhythm window: colours from the scheme, spacing for the density, and the game's AXIS font for
/// all text. Push it in PreDraw and dispose it in PostDraw.
/// </summary>
internal static class UiStyle
{
	public readonly struct Scope(int colors, int vars, bool font, UiDensity previous) : IDisposable
	{
		public void Dispose()
		{
			if (colors > 0)
			{
				Density = previous;
			}

			if (font)
			{
				ImGui.PopFont();
			}

			if (vars > 0)
			{
				ImGui.PopStyleVar(vars);
			}

			if (colors > 0)
			{
				ImGui.PopStyleColor(colors);
			}
		}
	}

	/// <summary>Density MitRhythm's windows use.</summary>
	public static UiDensity DefaultDensity { get; set; } = UiDensity.Compact;

	public static UiDensity Density { get; private set; } = UiDensity.Comfortable;

	public static Scope Push(UiDensity density = UiDensity.Comfortable)
	{
		var dense = density != UiDensity.Comfortable;
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var pad = Ui.PaddingScale;
		var colors = 0;
		var vars = 0;

		void Color(ImGuiCol target, Vector4 value)
		{
			ImGui.PushStyleColor(target, value);
			colors++;
		}

		void Num(ImGuiStyleVar target, float value)
		{
			ImGui.PushStyleVar(target, value);
			vars++;
		}

		void Vec(ImGuiStyleVar target, Vector2 value)
		{
			ImGui.PushStyleVar(target, value);
			vars++;
		}

		Color(ImGuiCol.Text, s.OnSurface);
		Color(ImGuiCol.TextDisabled, Ui.Alpha(s.OnSurfaceVariant, 0.38f));
		Color(ImGuiCol.WindowBg, Ui.Alpha(s.Surface, 0.97f));
		Color(ImGuiCol.ChildBg, Vector4.Zero);
		Color(ImGuiCol.PopupBg, Ui.Alpha(s.SurfaceContainerHigh, 0.99f));
		Color(ImGuiCol.Border, Ui.Alpha(s.OutlineVariant, 0.8f));
		Color(ImGuiCol.BorderShadow, Vector4.Zero);
		Color(ImGuiCol.FrameBg, Ui.Alpha(s.SurfaceContainerHighest, 0.9f));
		Color(ImGuiCol.FrameBgHovered, Ui.StateLayer(s.SurfaceContainerHighest, s.OnSurface, true, false));
		Color(ImGuiCol.FrameBgActive, Ui.StateLayer(s.SurfaceContainerHighest, s.Primary, true, true));
		Color(ImGuiCol.TitleBg, s.SurfaceContainerLow);
		Color(ImGuiCol.TitleBgActive, s.SurfaceContainer);
		Color(ImGuiCol.TitleBgCollapsed, Ui.Alpha(s.SurfaceContainerLow, 0.85f));
		Color(ImGuiCol.MenuBarBg, s.SurfaceContainer);
		Color(ImGuiCol.ScrollbarBg, Vector4.Zero);
		Color(ImGuiCol.ScrollbarGrab, Ui.Alpha(s.Outline, 0.45f));
		Color(ImGuiCol.ScrollbarGrabHovered, Ui.Alpha(s.Outline, 0.7f));
		Color(ImGuiCol.ScrollbarGrabActive, Ui.Alpha(s.Primary, 0.8f));
		Color(ImGuiCol.CheckMark, s.Primary);
		Color(ImGuiCol.SliderGrab, s.Primary);
		Color(ImGuiCol.SliderGrabActive, s.PrimaryFixedDim);
		Color(ImGuiCol.Button, Ui.Alpha(s.SecondaryContainer, 0.85f));
		Color(ImGuiCol.ButtonHovered, Ui.StateLayer(s.SecondaryContainer, s.OnSecondaryContainer, true, false));
		Color(ImGuiCol.ButtonActive, Ui.StateLayer(s.SecondaryContainer, s.OnSecondaryContainer, true, true));
		Color(ImGuiCol.Header, Ui.Alpha(s.SecondaryContainer, 0.55f));
		Color(ImGuiCol.HeaderHovered, Ui.Alpha(s.OnSurface, 0.08f));
		Color(ImGuiCol.HeaderActive, Ui.Alpha(s.Primary, 0.18f));
		Color(ImGuiCol.Separator, Ui.Alpha(s.OutlineVariant, 0.7f));
		Color(ImGuiCol.SeparatorHovered, Ui.Alpha(s.Primary, 0.6f));
		Color(ImGuiCol.SeparatorActive, s.Primary);
		Color(ImGuiCol.ResizeGrip, Vector4.Zero);
		Color(ImGuiCol.ResizeGripHovered, Ui.Alpha(s.Primary, 0.35f));
		Color(ImGuiCol.ResizeGripActive, Ui.Alpha(s.Primary, 0.65f));
		Color(ImGuiCol.Tab, Ui.Alpha(s.SurfaceContainer, 0.9f));
		Color(ImGuiCol.TabHovered, Ui.Alpha(s.SecondaryContainer, 0.9f));
		Color(ImGuiCol.TabActive, s.SecondaryContainer);
		Color(ImGuiCol.TabUnfocused, Ui.Alpha(s.SurfaceContainerLow, 0.9f));
		Color(ImGuiCol.TabUnfocusedActive, Ui.Alpha(s.SecondaryContainer, 0.7f));
		Color(ImGuiCol.PlotLines, s.Primary);
		Color(ImGuiCol.PlotLinesHovered, s.PrimaryFixedDim);
		Color(ImGuiCol.PlotHistogram, s.Tertiary);
		Color(ImGuiCol.PlotHistogramHovered, s.TertiaryContainer);
		Color(ImGuiCol.TableHeaderBg, s.SurfaceContainerHigh);
		Color(ImGuiCol.TableBorderStrong, Ui.Alpha(s.Outline, 0.55f));
		Color(ImGuiCol.TableBorderLight, Ui.Alpha(s.OutlineVariant, 0.55f));
		Color(ImGuiCol.TableRowBg, Vector4.Zero);
		Color(ImGuiCol.TableRowBgAlt, Ui.Alpha(s.OnSurface, 0.035f));
		Color(ImGuiCol.TextSelectedBg, Ui.Alpha(s.Primary, 0.35f));
		Color(ImGuiCol.DragDropTarget, s.Tertiary);
		Color(ImGuiCol.NavHighlight, Ui.Alpha(s.Primary, 0.7f));
		Color(ImGuiCol.NavWindowingHighlight, Ui.Alpha(s.OnSurface, 0.35f));
		Color(ImGuiCol.NavWindowingDimBg, Ui.Alpha(s.Scrim, 0.35f));
		Color(ImGuiCol.ModalWindowDimBg, Ui.Alpha(s.Scrim, 0.55f));

		Vec(ImGuiStyleVar.WindowPadding, density switch
		{
			UiDensity.Tight => new Vector2(6f, 6f),
			UiDensity.Compact => new Vector2(10f, 8f),
			_ => new Vector2(16f, 14f),
		} * pad);
		Vec(ImGuiStyleVar.FramePadding, (dense ? new Vector2(6f, 3f) : new Vector2(10f, 6f)) * scale);
		Vec(ImGuiStyleVar.CellPadding, (dense ? new Vector2(4f, 2f) : new Vector2(8f, 6f)) * pad);
		Vec(ImGuiStyleVar.ItemSpacing, (dense ? new Vector2(5f, 4f) : new Vector2(8f, 8f)) * pad);
		Vec(ImGuiStyleVar.ItemInnerSpacing, (dense ? new Vector2(4f, 3f) : new Vector2(8f, 6f)) * pad);
		Vec(ImGuiStyleVar.SelectableTextAlign, new Vector2(0f, 0.5f));
		Vec(ImGuiStyleVar.WindowTitleAlign, new Vector2(0f, 0.5f));
		Vec(ImGuiStyleVar.ButtonTextAlign, new Vector2(0.5f, 0.5f));
		Num(ImGuiStyleVar.IndentSpacing, 20f * scale);
		Num(ImGuiStyleVar.ScrollbarSize, 10f * scale);
		Num(ImGuiStyleVar.GrabMinSize, 18f * scale);
		Num(ImGuiStyleVar.WindowBorderSize, 0f);
		Num(ImGuiStyleVar.ChildBorderSize, 0f);
		Num(ImGuiStyleVar.PopupBorderSize, 1f * scale);
		Num(ImGuiStyleVar.FrameBorderSize, 0f);
		Num(ImGuiStyleVar.WindowRounding, dense ? Ui.ShapeMedium : Ui.ShapeLarge);
		Num(ImGuiStyleVar.ChildRounding, Ui.ShapeMedium);
		Num(ImGuiStyleVar.FrameRounding, Ui.ShapeSmall);
		Num(ImGuiStyleVar.PopupRounding, Ui.ShapeMedium);
		Num(ImGuiStyleVar.ScrollbarRounding, Ui.ShapeFull);
		Num(ImGuiStyleVar.GrabRounding, Ui.ShapeFull);
		Num(ImGuiStyleVar.TabRounding, Ui.ShapeSmall);

		ImGui.PushFont(Ui.Body);

		var previous = Density;
		Density = density;
		return new Scope(colors, vars, true, previous);
	}

	public static float Spacing(float regular, float tight)
	{
		return (Density == UiDensity.Tight ? tight : regular) * Ui.PaddingScale;
	}
}

/// <summary>Short messages at the bottom of the settings window, one at a time, each for a few seconds.</summary>
internal static class UiSnackbar
{
	private sealed record Entry(string Message, string? ActionLabel, Action? OnAction, float Duration, UiSeverity Severity);

	private const int MaxQueued = 8;
	private const float FadeDuration = 0.15f;

	private static readonly Lock QueueLock = new();
	private static readonly Queue<Entry> Queue = new();

	private static Entry? _current;
	private static float _age;
	private static float _remaining;
	private static bool _hovered;
	private static int _lastFrame = -1;

	public static void Show(string message, string? actionLabel = null, Action? onAction = null, float duration = 4f,
		UiSeverity severity = UiSeverity.Neutral)
	{
		if (string.IsNullOrEmpty(message))
		{
			return;
		}

		lock (QueueLock)
		{
			while (Queue.Count >= MaxQueued)
			{
				_ = Queue.Dequeue();
			}

			Queue.Enqueue(new Entry(message, actionLabel, onAction, float.IsFinite(duration) ? MathF.Max(1f, duration) : 4f, severity));
		}
	}

	public static void Clear()
	{
		lock (QueueLock)
		{
			Queue.Clear();
			_current = null;
			_hovered = false;
		}
	}

	/// <summary>Draws the current message centred at the bottom of areaMin..areaMax.</summary>
	public static void Draw(Vector2 areaMin, Vector2 areaMax)
	{
		Entry? entry;
		lock (QueueLock)
		{
			entry = _current;
			if (entry == null)
			{
				if (!Queue.TryDequeue(out entry))
				{
					return;
				}

				_current = entry;
				_age = 0f;
				_remaining = entry.Duration;
			}
		}

		var frame = ImGui.GetFrameCount();
		if (frame != _lastFrame)
		{
			_lastFrame = frame;
			var dt = ImGui.GetIO().DeltaTime;
			_age += dt;
			if (!_hovered || _remaining <= 0f)
			{
				_remaining -= dt;
			}
		}

		if (_remaining <= -FadeDuration)
		{
			lock (QueueLock)
			{
				if (ReferenceEquals(_current, entry))
				{
					_current = null;
				}
			}

			_hovered = false;
			return;
		}

		var alpha = MathF.Min(Math.Clamp(_age / FadeDuration, 0f, 1f), Math.Clamp(1f + (_remaining / FadeDuration), 0f, 1f));
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var margin = 16f * scale;
		var pad = 8f * scale;
		var inset = 16f * scale;
		var areaWidth = areaMax.X - areaMin.X;
		var maxWidth = MathF.Min(560f * scale, areaWidth - (margin * 2f));
		if (maxWidth < 96f * scale)
		{
			_hovered = false;
			return;
		}

		var hasAction = !string.IsNullOrEmpty(entry.ActionLabel);
		var actionWidth = hasAction ? UiWidgets.ButtonWidth(FontAwesomeIcon.None, entry.ActionLabel!) : 0f;
		var closeSize = UiWidgets.IconButtonSize;
		var trailing = actionWidth + closeSize + (8f * scale);
		var icon = Ui.SeverityIcon(entry.Severity);
		var iconWidth = icon == FontAwesomeIcon.None ? 0f : UiDraw.MeasureIcon(icon).X + (12f * scale);
		var textWidth = MathF.Max(32f * scale, maxWidth - inset - iconWidth - trailing);
		var textSize = ImGui.CalcTextSize(entry.Message, false, textWidth);
		var width = MathF.Min(maxWidth, MathF.Max(280f * scale, inset + iconWidth + textSize.X + (16f * scale) + trailing));
		var height = MathF.Max(48f * scale, textSize.Y + (28f * scale));
		var min = new Vector2(areaMin.X + ((areaWidth - width) * 0.5f), areaMax.Y - margin - height);
		var max = min + new Vector2(width, height);

		ImGui.SetCursorScreenPos(min - new Vector2(pad));
		using var child = ImRaii.Child("##mr_snackbar", new Vector2(width, height) + new Vector2(pad * 2f), false,
			ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground
			| ImGuiWindowFlags.NoSavedSettings);
		if (!child)
		{
			_hovered = false;
			return;
		}

		_hovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem | ImGuiHoveredFlags.ChildWindows);
		using var fade = ImRaii.PushStyle(ImGuiStyleVar.Alpha, alpha);
		var drawList = ImGui.GetWindowDrawList();
		drawList.AddRectFilled(min + new Vector2(0f, 2f * scale), max + new Vector2(0f, 3f * scale), Ui.U32(s.Shadow, 0.25f), Ui.ShapeExtraSmall);
		drawList.AddRectFilled(min, max, Ui.U32(s.InverseSurface), Ui.ShapeExtraSmall);
		if (icon != FontAwesomeIcon.None)
		{
			UiDraw.IconCentered(drawList, icon, new Vector2(min.X + inset, min.Y), new Vector2(min.X + inset + iconWidth - (12f * scale), max.Y),
				Ui.SeverityContainer(entry.Severity));
		}

		_ = UiDraw.WrappedText(entry.Message, new Vector2(min.X + inset + iconWidth, min.Y + ((height - textSize.Y) * 0.5f)), textWidth,
			s.InverseOnSurface);

		var done = false;
		var x = max.X - (4f * scale) - closeSize;
		if (hasAction)
		{
			x -= actionWidth;
			ImGui.SetCursorScreenPos(new Vector2(x, min.Y + ((height - UiWidgets.ButtonHeight) * 0.5f)));
			if (UiWidgets.Button("##mr_snackbar_action", entry.ActionLabel!, UiButtonStyle.Text, width: actionWidth) && _remaining > 0f)
			{
				entry.OnAction?.Invoke();
				done = true;
			}

			x += actionWidth;
		}

		ImGui.SetCursorScreenPos(new Vector2(x, min.Y + ((height - closeSize) * 0.5f)));
		if (UiWidgets.IconButton("##mr_snackbar_close", FontAwesomeIcon.Times, null, UiButtonStyle.Text, s.InverseOnSurface))
		{
			done = true;
		}

		if (done)
		{
			_remaining = MathF.Min(_remaining, 0f);
			_hovered = false;
		}
	}
}

/// <summary>A card with a clickable header that opens and closes it; the body is drawn while open.</summary>
internal static class UiExpandableCard
{
	public readonly struct Scope(uint id, Vector2 min, float width, float indent, bool expanded) : IDisposable
	{
		public bool Expanded => expanded;

		public void Dispose()
		{
			if (width <= 0f)
			{
				return;
			}

			var bottom = ImGui.GetCursorScreenPos().Y;
			if (expanded)
			{
				ImGui.PopTextWrapPos();
			}

			if (indent > 0f)
			{
				ImGui.Unindent(indent);
			}

			bottom += expanded ? Ui.Space2 : 0f;
			UiCardHost.RecordHeight(id, bottom - min.Y);
			ImGui.SetCursorScreenPos(new Vector2(min.X, bottom + Ui.Space2));
			ImGui.Dummy(new Vector2(width, 0f));
		}
	}

	public static Scope Begin(string id, string title, ref bool expanded, FontAwesomeIcon icon = FontAwesomeIcon.None,
		Vector4? accent = null)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var tint = accent ?? s.Primary;
		var cardId = ImGui.GetID(id);
		var min = ImGui.GetCursorScreenPos();
		var width = MathF.Max(64f * scale, ImGui.GetContentRegionAvail().X);
		var headerHeight = UiStyle.Density == UiDensity.Tight ? Ui.FitText(36f, 8f) : Ui.FitText(48f, 12f);
		var drawList = ImGui.GetWindowDrawList();
		var inset = Ui.Space3;

		// The card behind, at last frame's height (the body isn't drawn yet).
		var height = MathF.Max(UiCardHost.PreviousHeight(cardId), headerHeight);
		var hoveredCard = UiDraw.MouseOver(min, new Vector2(min.X + width, min.Y + height), whileActive: true);
		var fill = expanded ? Ui.Alpha(s.SurfaceContainerLow, 0.95f) : Ui.Alpha(s.SurfaceContainerLowest, hoveredCard ? 0.85f : 0.65f);
		drawList.AddRectFilled(min, new Vector2(min.X + width, min.Y + height), Ui.U32(fill), Ui.ShapeMedium);
		drawList.AddRect(min, new Vector2(min.X + width, min.Y + height), Ui.U32(s.OutlineVariant, expanded ? 0.8f : 0.5f),
			Ui.ShapeMedium, ImDrawFlags.None, 1f * scale);
		if (expanded)
		{
			UiDraw.AccentRail(drawList, min.X + (2f * scale), 3f * scale, min.Y + (2f * scale), min.Y + height - (2f * scale),
				Ui.Alpha(tint, 0.9f), UiDraw.ResolveFade(80f, 0.35f, height));
		}

		bool clicked;
		using (ImRaii.PushId(id))
		{
			clicked = ImGui.InvisibleButton("##header", new Vector2(width, headerHeight));
		}

		if (clicked)
		{
			expanded = !expanded;
		}

		var hovered = ImGui.IsItemHovered();
		var active = ImGui.IsItemActive();
		if (hovered)
		{
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		if (hovered || active)
		{
			drawList.AddRectFilled(min, new Vector2(min.X + width, min.Y + headerHeight), Ui.U32(s.OnSurface, active ? Ui.StatePressed : Ui.StateHover),
				Ui.ShapeMedium);
		}

		var x = min.X + inset;
		if (icon != FontAwesomeIcon.None)
		{
			var iconSize = UiDraw.MeasureIcon(icon);
			UiDraw.Icon(drawList, icon, new Vector2(x, min.Y + ((headerHeight - iconSize.Y) * 0.5f)), tint);
			x += iconSize.X + (12f * scale);
		}

		var chevron = new Vector2(min.X + width - inset - (8f * scale), min.Y + (headerHeight * 0.5f));
		using (ImRaii.PushFont(Ui.TitleMedium))
		{
			var text = UiDraw.Truncate(title, MathF.Max(24f * scale, chevron.X - (20f * scale) - x));
			var size = ImGui.CalcTextSize(text);
			drawList.AddText(new Vector2(x, min.Y + ((headerHeight - size.Y) * 0.5f)), Ui.U32(expanded ? s.OnSurface : Ui.Alpha(s.OnSurface, 0.88f)), text);
		}

		UiDraw.Chevron(drawList, chevron, expanded ? 1f : 0f, Ui.Alpha(s.OnSurfaceVariant, hovered ? 1f : 0.8f), 5f * scale, 2f * scale);

		var indent = 0f;
		if (expanded)
		{
			indent = inset;
			ImGui.Indent(indent);
			ImGui.PushTextWrapPos(min.X + width - inset - ImGui.GetWindowPos().X + ImGui.GetScrollX());
			drawList.AddLine(new Vector2(min.X + indent, min.Y + headerHeight), new Vector2(min.X + width - inset, min.Y + headerHeight),
				Ui.U32(s.OutlineVariant, 0.5f), 1f * scale);
			ImGui.SetCursorScreenPos(new Vector2(min.X + indent, min.Y + headerHeight));
			ImGui.Dummy(new Vector2(0f, Ui.Space2));
		}
		else
		{
			ImGui.SetCursorScreenPos(new Vector2(min.X, min.Y + headerHeight));
		}

		return new Scope(cardId, min, width, indent, expanded);
	}
}
