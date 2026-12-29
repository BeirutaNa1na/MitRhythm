using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility.Raii;

namespace MitRhythm.UI;

/// <summary>
/// MitRhythm's controls, drawn with the game's own UI parts (<see cref="GameParts"/>) so they look like the game's
/// configuration windows: pill buttons, check boxes, drop-downs with the game's list highlight, the gauge slider,
/// toggle tiles for chips and segmented buttons, and text fields. Each falls back to a flat shape while the game
/// texture loads. Notices, banners and empty states keep MitRhythm's flat card look.
/// </summary>
internal static class UiWidgets
{
	private static readonly Dictionary<uint, int> RangeHandles = [];
	private static readonly Dictionary<string, string> SectionLabels = [];

	public static float ButtonHeight => Ui.FitText(40f, 8f);
	public static float IconButtonSize => 36f * Ui.Scale;
	public static float ComboHeight => Ui.FitText(38f, 8f);
	public static float SegmentedHeight => Ui.FitText(32f, 6f);
	public static float ChipHeight => Ui.FitText(32f, 6f);

	/// <summary>Side of the game check box: a little over the text line.</summary>
	public static float CheckboxSize => MathF.Round(ImGui.GetTextLineHeight() * 1.15f);

	private static float ButtonPadX => 18f * Ui.Scale;
	private static float IconGap => 8f * Ui.Scale;

	// Layout-to-screen factor for the slider's parts.
	private static float SliderPartScale => 1.5f * Ui.Scale;

	#region Buttons

	public static float ButtonWidth(FontAwesomeIcon icon, string label)
	{
		var text = string.IsNullOrEmpty(label) ? 0f : ImGui.CalcTextSize(label).X;
		var iconWidth = icon != FontAwesomeIcon.None ? UiDraw.MeasureIcon(icon).X + (string.IsNullOrEmpty(label) ? 0f : IconGap) : 0f;
		return text + iconWidth + (ButtonPadX * 2f);
	}

	/// <summary>
	/// The game's pill button. Filled has a warm glow (the action the page is about), Danger a red one, Text is a bare
	/// label. Returns true when clicked.
	/// </summary>
	public static bool Button(string id, string label, UiButtonStyle style = UiButtonStyle.Tonal, FontAwesomeIcon icon = FontAwesomeIcon.None,
		float? width = null, bool enabled = true, string? tooltip = null, Vector4? accent = null, IDalamudTextureWrap? texture = null)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var height = ButtonHeight;
		var textureSize = UiDraw.Usable(texture) ? height * 0.6f : 0f;
		var w = width is > 0f ? width.Value : ButtonWidth(icon, label) + (textureSize > 0f ? textureSize + IconGap : 0f);
		var size = new Vector2(w, height);

		bool clicked;
		using (ImRaii.Disabled(!enabled))
		{
			clicked = ImGui.InvisibleButton(id, size) && enabled;
		}

		var hovered = enabled && ImGui.IsItemHovered();
		var active = enabled && ImGui.IsItemActive();
		var min = ImGui.GetItemRectMin();
		var max = ImGui.GetItemRectMax();
		var drawList = ImGui.GetWindowDrawList();
		var rounding = height * 0.5f;
		var inset = 2f * scale;
		var midY = (min.Y + max.Y) * 0.5f;

		Vector4 ink;
		if (style == UiButtonStyle.Text)
		{
			if (hovered || active)
			{
				drawList.AddRectFilled(min, max, Ui.U32(s.OnSurface, active ? Ui.StatePressed : Ui.StateHover), rounding);
			}

			ink = accent ?? s.Primary;
		}
		else
		{
			var drawn = GameParts.DrawThreeSlice(drawList, GameParts.Button, 14f, 14f, min, max, GameParts.Fade(enabled ? 1f : 0.55f));
			if (!drawn)
			{
				drawList.AddRectFilled(min, max, Ui.U32(s.SurfaceContainerHighest), rounding);
				drawList.AddRect(min, max, Ui.U32(s.OutlineVariant), rounding, ImDrawFlags.None, 1f * scale);
			}

			// The label and the tints go on the button itself, not on its shadow.
			var (faceMin, faceMax) = (min + new Vector2(inset), max - new Vector2(inset));
			if (drawn)
			{
				(faceMin.Y, faceMax.Y) = GameParts.Button.Face(min, max);
				rounding = (faceMax.Y - faceMin.Y) * 0.5f;
				midY = min.Y + (height * GameParts.Button.Centre);
			}

			var glow = style switch
			{
				UiButtonStyle.Filled => accent ?? new Vector4(1f, 0.76f, 0.29f, 1f),
				UiButtonStyle.Danger => s.Error,
				_ => (Vector4?)null,
			};
			if (glow is { } g && enabled)
			{
				drawList.AddRectFilled(faceMin, faceMax, Ui.U32(g, 0.22f), rounding);
			}

			if (hovered || active)
			{
				drawList.AddRectFilled(faceMin, faceMax,
					active ? Ui.U32(new Vector4(0f, 0f, 0f, 0.18f)) : Ui.U32(new Vector4(1f, 1f, 1f, 0.1f)), rounding);
			}

			ink = drawn ? GameParts.Ink.OnButton : s.OnSurface;
		}

		if (!enabled)
		{
			ink = Ui.Alpha(ink, ink.W * 0.45f);
		}

		// Content centred: texture, icon, label.
		var labelWidth = string.IsNullOrEmpty(label) ? 0f : ImGui.CalcTextSize(label).X;
		var iconSize = icon != FontAwesomeIcon.None ? UiDraw.MeasureIcon(icon) : Vector2.Zero;
		var content = labelWidth + (iconSize.X > 0f ? iconSize.X + (labelWidth > 0f ? IconGap : 0f) : 0f)
			+ (textureSize > 0f ? textureSize + IconGap : 0f);
		var x = min.X + MathF.Max(ButtonPadX * 0.5f, (w - content) * 0.5f);
		if (textureSize > 0f)
		{
			drawList.AddImageRounded(texture!.Handle, new Vector2(x, midY - (textureSize * 0.5f)), new Vector2(x + textureSize, midY + (textureSize * 0.5f)),
				Vector2.Zero, Vector2.One, Ui.U32(Vector4.One, enabled ? 1f : 0.5f), 3f * scale);
			x += textureSize + IconGap;
		}

		if (iconSize.X > 0f)
		{
			UiDraw.Icon(drawList, icon, new Vector2(x, midY - (iconSize.Y * 0.5f)), ink);
			x += iconSize.X + (labelWidth > 0f ? IconGap : 0f);
		}

		if (labelWidth > 0f)
		{
			var shown = UiDraw.Truncate(label, max.X - x - (ButtonPadX * 0.5f));
			drawList.AddText(new Vector2(x, midY - (ImGui.GetTextLineHeight() * 0.5f)), Ui.U32(ink), shown);
		}

		if (hovered)
		{
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
		{
			UiTooltip.Show(tooltip);
		}

		return clicked;
	}

	/// <summary>A round icon button: bare (Text) or on a tonal disc.</summary>
	public static bool IconButton(string id, FontAwesomeIcon icon, string? tooltip = null, UiButtonStyle style = UiButtonStyle.Text,
		Vector4? tint = null, float? diameter = null, bool enabled = true)
	{
		var s = Ui.Scheme;
		var size = diameter is > 0f ? diameter.Value : IconButtonSize;
		bool clicked;
		using (ImRaii.Disabled(!enabled))
		{
			clicked = ImGui.InvisibleButton(id, new Vector2(size)) && enabled;
		}

		var hovered = enabled && ImGui.IsItemHovered();
		var active = enabled && ImGui.IsItemActive();
		var min = ImGui.GetItemRectMin();
		var max = ImGui.GetItemRectMax();
		var center = (min + max) * 0.5f;
		var drawList = ImGui.GetWindowDrawList();
		var color = tint ?? (style == UiButtonStyle.Filled ? s.OnPrimary : s.OnSurfaceVariant);

		if (style is UiButtonStyle.Filled or UiButtonStyle.Tonal)
		{
			drawList.AddCircleFilled(center, size * 0.5f, Ui.U32(style == UiButtonStyle.Filled ? s.Primary : s.SecondaryContainer), 32);
		}

		if (hovered || active)
		{
			drawList.AddCircleFilled(center, size * 0.5f, Ui.U32(tint ?? s.OnSurface, active ? Ui.StatePressed : Ui.StateHover), 32);
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
			color = tint ?? s.OnSurface;
		}

		UiDraw.IconCentered(drawList, icon, min, max, Ui.Alpha(color, enabled ? color.W : Ui.DisabledContent));
		if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
		{
			UiTooltip.Show(tooltip);
		}

		return clicked;
	}

	/// <summary>The game's window close button (the round X).</summary>
	public static bool CloseButton(string id, string? tooltip = "Close", float? size = null)
	{
		var side = size is > 0f ? size.Value : IconButtonSize;
		var clicked = ImGui.InvisibleButton(id, new Vector2(side));
		var hovered = ImGui.IsItemHovered();
		var active = ImGui.IsItemActive();
		var min = ImGui.GetItemRectMin();
		var max = ImGui.GetItemRectMax();
		var drawList = ImGui.GetWindowDrawList();
		var glyph = side * 0.8f;
		var center = (min + max) * 0.5f;

		if (hovered || active)
		{
			drawList.AddCircleFilled(center, side * 0.5f, Ui.U32(Ui.Scheme.OnSurface, active ? Ui.StatePressed : Ui.StateHover), 32);
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		if (!GameParts.Draw(drawList, GameParts.Close, center - new Vector2(glyph * 0.5f), center + new Vector2(glyph * 0.5f),
			GameParts.Fade(hovered ? 1f : 0.9f)))
		{
			UiDraw.IconCentered(drawList, FontAwesomeIcon.Times, min, max, Ui.Scheme.OnSurfaceVariant);
		}

		if (hovered)
		{
			UiTooltip.Show(tooltip);
		}

		return clicked;
	}

	/// <summary>A setting row with a button as its control.</summary>
	public static bool RowButton(string label, string buttonLabel, string? supporting = null, UiButtonStyle style = UiButtonStyle.Tonal,
		FontAwesomeIcon icon = FontAwesomeIcon.None, bool enabled = true, string? tooltip = null, float? width = null)
	{
		var split = label.IndexOf("##", StringComparison.Ordinal);
		var title = split >= 0 ? label[..split] : label;
		var id = split >= 0 ? label[split..] + "_button" : $"##{label}_button";
		var buttonWidth = MathF.Min(width is > 0f ? width.Value : ButtonWidth(icon, buttonLabel), UiRow.MaxControlWidth());
		var row = UiRow.Begin(title, supporting, new Vector2(buttonWidth, ButtonHeight), disabled: !enabled);
		ImGui.SetCursorScreenPos(row.ControlPosition);
		var clicked = Button(id, buttonLabel, style, icon, buttonWidth, enabled, tooltip);
		UiRow.End(row);
		return clicked;
	}

	#endregion

	#region Check box and toggle tiles

	/// <summary>The game's check box (a box, with the gold square while on). Returns true when clicked (value flipped).</summary>
	public static bool Checkbox(string id, ref bool value, bool enabled = true)
	{
		var side = CheckboxSize;
		bool clicked;
		using (ImRaii.Disabled(!enabled))
		{
			clicked = ImGui.InvisibleButton(id, new Vector2(side)) && enabled;
		}

		if (clicked)
		{
			value = !value;
		}

		var hovered = enabled && ImGui.IsItemHovered();
		DrawCheckbox(ImGui.GetWindowDrawList(), ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), value, hovered, enabled);
		if (hovered)
		{
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		return clicked;
	}

	/// <summary>The game's check box drawn over min..max, for a control that handles its own clicks (a whole tile).</summary>
	public static void DrawCheckbox(ImDrawListPtr drawList, Vector2 min, Vector2 max, bool value, bool hovered, bool enabled = true)
	{
		var side = max.X - min.X;
		var tint = GameParts.Fade(enabled ? 1f : 0.5f);

		if (GameParts.Draw(drawList, GameParts.CheckBox, min, max, tint))
		{
			if (value)
			{
				_ = GameParts.Draw(drawList, GameParts.CheckBoxCheck, min, max, tint);
			}

			if (hovered)
			{
				var inset = side * 0.2f;
				drawList.AddRectFilled(min + new Vector2(inset), max - new Vector2(inset), Ui.U32(Vector4.One, 0.12f), 2f * Ui.Scale);
			}
		}
		else
		{
			var s = Ui.Scheme;
			drawList.AddRect(min, max, Ui.U32(s.Outline), 3f * Ui.Scale, ImDrawFlags.None, 1.5f * Ui.Scale);
			if (value)
			{
				var inset = side * 0.25f;
				drawList.AddRectFilled(min + new Vector2(inset), max - new Vector2(inset), Ui.U32(new Vector4(1f, 0.76f, 0.29f, 1f)), 2f * Ui.Scale);
			}
		}
	}

	/// <summary>
	/// The game's toggle tile over min..max: the plain one, or the gold one while selected. An accent tints the
	/// selected tile in that colour instead.
	/// </summary>
	public static void ToggleTile(ImDrawListPtr drawList, Vector2 min, Vector2 max, bool selected, Vector4? accent, bool hovered,
		bool active, bool enabled)
	{
		var s = Ui.Scheme;
		var height = max.Y - min.Y;
		var scale = height / GameParts.Toggle.H;
		var part = selected && accent == null ? GameParts.ToggleSelected : GameParts.Toggle;
		var edges = new Vector4(8f, 8f, 8f, 8f);

		// The stretch strip comes from inside the left half, clear of the seam between the halves.
		var drawn = GameParts.DrawSliced(drawList, part, edges, min, max, scale, GameParts.Fade(enabled ? 1f : 0.55f), new Vector2(8f, 20f));
		var rounding = 4f * scale;
		var (faceMin, faceMax) = (min + new Vector2(2f * scale), max - new Vector2(2f * scale));
		if (drawn)
		{
			(faceMin.Y, faceMax.Y) = part.Face(min, max);
		}
		else
		{
			drawList.AddRectFilled(min, max, Ui.U32(selected ? s.SecondaryContainer : s.SurfaceContainerHighest), rounding);
		}

		if (selected && accent is { } a)
		{
			drawList.AddRectFilled(faceMin, faceMax, Ui.U32(a, 0.62f), rounding);
			drawList.AddRect(faceMin, faceMax, Ui.U32(Vector4.Lerp(a, Vector4.One, 0.35f), 0.9f), rounding,
				ImDrawFlags.None, 1f * Ui.Scale);
		}

		if (hovered || active)
		{
			drawList.AddRectFilled(faceMin, faceMax,
				active ? Ui.U32(new Vector4(0f, 0f, 0f, 0.18f)) : Ui.U32(new Vector4(1f, 1f, 1f, 0.1f)), rounding);
		}
	}

	public static Vector4 ToggleInk(bool selected, Vector4? accent, bool enabled)
	{
		var ink = selected && accent != null ? new Vector4(1f, 1f, 1f, 1f) : GameParts.Ink.OnToggle(selected);
		return enabled ? ink : Ui.Alpha(ink, 0.45f);
	}

	public static float ChipWidth(string label, FontAwesomeIcon icon = FontAwesomeIcon.None, FontAwesomeIcon trailingIcon = FontAwesomeIcon.None,
		IDalamudTextureWrap? texture = null)
	{
		var scale = Ui.Scale;
		var width = ImGui.CalcTextSize(label).X + (24f * scale);
		if (icon != FontAwesomeIcon.None)
		{
			width += UiDraw.MeasureIcon(icon).X + (6f * scale);
		}

		if (trailingIcon != FontAwesomeIcon.None)
		{
			width += UiDraw.MeasureIcon(trailingIcon).X + (6f * scale);
		}

		if (UiDraw.Usable(texture))
		{
			width += (ChipHeight * 0.65f) + (6f * scale);
		}

		return width;
	}

	/// <summary>A toggle tile with a label (and icons): gold while selected. Returns true when clicked.</summary>
	public static bool Chip(string id, string label, bool selected, FontAwesomeIcon icon = FontAwesomeIcon.None, string? tooltip = null,
		Vector4? accent = null, FontAwesomeIcon trailingIcon = FontAwesomeIcon.None, bool enabled = true, IDalamudTextureWrap? texture = null)
	{
		var scale = Ui.Scale;
		var size = new Vector2(ChipWidth(label, icon, trailingIcon, texture), ChipHeight);
		bool clicked;
		using (ImRaii.Disabled(!enabled))
		{
			clicked = ImGui.InvisibleButton(id, size) && enabled;
		}

		var hovered = enabled && ImGui.IsItemHovered();
		var active = enabled && ImGui.IsItemActive();
		var min = ImGui.GetItemRectMin();
		var max = ImGui.GetItemRectMax();
		var drawList = ImGui.GetWindowDrawList();
		ToggleTile(drawList, min, max, selected, accent, hovered, active, enabled);

		var ink = ToggleInk(selected, accent, enabled);
		var midY = min.Y + (size.Y * GameParts.Toggle.Centre);
		var x = min.X + (12f * scale);
		if (UiDraw.Usable(texture))
		{
			var side = size.Y * 0.65f;
			drawList.AddImageRounded(texture.Handle, new Vector2(x, midY - (side * 0.5f)), new Vector2(x + side, midY + (side * 0.5f)),
				Vector2.Zero, Vector2.One, Ui.U32(Vector4.One, enabled ? 1f : 0.5f), 3f * scale);
			x += side + (6f * scale);
		}

		if (icon != FontAwesomeIcon.None)
		{
			var iconSize = UiDraw.MeasureIcon(icon);
			UiDraw.Icon(drawList, icon, new Vector2(x, midY - (iconSize.Y * 0.5f)), ink);
			x += iconSize.X + (6f * scale);
		}

		drawList.AddText(new Vector2(x, midY - (ImGui.GetTextLineHeight() * 0.5f)), Ui.U32(ink), label);
		if (trailingIcon != FontAwesomeIcon.None)
		{
			var iconSize = UiDraw.MeasureIcon(trailingIcon);
			UiDraw.Icon(drawList, trailingIcon, new Vector2(max.X - (12f * scale) - iconSize.X, midY - (iconSize.Y * 0.5f)), ink);
		}

		if (hovered)
		{
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
		{
			UiTooltip.Show(tooltip);
		}

		return clicked;
	}

	private static float SegmentWidth(in UiSegment segment)
	{
		var width = ImGui.CalcTextSize(segment.Label).X + (28f * Ui.Scale);
		if (segment.Icon != FontAwesomeIcon.None)
		{
			width += UiDraw.MeasureIcon(segment.Icon).X + (6f * Ui.Scale);
		}

		return width;
	}

	private static float SegmentGap => 3f * Ui.Scale;

	public static float SegmentedWidth(ReadOnlySpan<UiSegment> segments)
	{
		var width = 0f;
		foreach (var segment in segments)
		{
			width += SegmentWidth(segment);
		}

		return width + (MathF.Max(0, segments.Length - 1) * SegmentGap);
	}

	/// <summary>A row of toggle tiles, one picked (gold, or in its accent). Returns the index clicked, or -1.</summary>
	public static int SegmentedButtons(string id, ReadOnlySpan<UiSegment> segments, int selectedIndex, float? width = null, bool enabled = true)
	{
		if (segments.Length == 0)
		{
			return -1;
		}

		var scale = Ui.Scale;
		var natural = SegmentedWidth(segments);
		var extra = width is { } w && w > natural ? (w - natural) / segments.Length : 0f;
		var height = SegmentedHeight;
		var drawList = ImGui.GetWindowDrawList();
		var picked = -1;

		using var scope = ImRaii.PushId(id);
		for (var i = 0; i < segments.Length; i++)
		{
			var segment = segments[i];
			if (i > 0)
			{
				ImGui.SameLine(0f, SegmentGap);
			}

			var size = new Vector2(SegmentWidth(segment) + extra, height);
			bool clicked;
			using (ImRaii.Disabled(!enabled))
			{
				clicked = ImGui.InvisibleButton($"##seg{i}", size) && enabled;
			}

			var hovered = enabled && ImGui.IsItemHovered();
			var active = enabled && ImGui.IsItemActive();
			var min = ImGui.GetItemRectMin();
			var max = ImGui.GetItemRectMax();
			var selected = i == selectedIndex;
			ToggleTile(drawList, min, max, selected, segment.Accent, hovered && !selected, active, enabled);

			var ink = ToggleInk(selected, segment.Accent, enabled);
			var labelWidth = ImGui.CalcTextSize(segment.Label).X;
			var iconWidth = segment.Icon != FontAwesomeIcon.None ? UiDraw.MeasureIcon(segment.Icon).X + (6f * scale) : 0f;
			var x = min.X + ((size.X - labelWidth - iconWidth) * 0.5f);
			var midY = min.Y + (height * GameParts.Toggle.Centre);
			if (iconWidth > 0f)
			{
				var iconSize = UiDraw.MeasureIcon(segment.Icon);
				UiDraw.Icon(drawList, segment.Icon, new Vector2(x, midY - (iconSize.Y * 0.5f)), ink);
				x += iconWidth;
			}

			drawList.AddText(new Vector2(x, midY - (ImGui.GetTextLineHeight() * 0.5f)), Ui.U32(ink), segment.Label);

			if (hovered)
			{
				ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
				UiTooltip.Show(segment.Tooltip);
			}

			if (clicked && !selected)
			{
				picked = i;
			}
		}

		return picked;
	}

	#endregion

	#region Radio buttons

	/// <summary>Height of a row of radio buttons: the radio or the text line, whichever is taller.</summary>
	public static float RadioHeight => MathF.Max(CheckboxSize, ImGui.GetTextLineHeight());

	private static float RadioLabelGap => 6f * Ui.Scale;

	private static float RadioOptionGap => 16f * Ui.Scale;

	private static float RadioWidth(string label) => CheckboxSize + RadioLabelGap + ImGui.CalcTextSize(label).X;

	/// <summary>Width of <see cref="RadioButtons"/> for these options on one line.</summary>
	public static float RadioButtonsWidth(ReadOnlySpan<UiSegment> segments)
	{
		var width = 0f;
		foreach (var segment in segments)
		{
			width += RadioWidth(segment.Label);
		}

		return width + (MathF.Max(0, segments.Length - 1) * RadioOptionGap);
	}

	/// <summary>Few options (four at most) whose radio buttons fit on one line of <paramref name="maxWidth"/>.</summary>
	public static bool RadioFits(ReadOnlySpan<UiSegment> segments, float maxWidth) =>
		segments.Length is >= 2 and <= 4 && RadioButtonsWidth(segments) <= maxWidth;

	/// <summary>
	/// The game's radio buttons on one line, for a short choice: the ring, with the gold (Dark) or orange (Light) dot
	/// on the picked one, and its label; the label clicks too. Returns the newly picked index, or -1.
	/// </summary>
	public static int RadioButtons(string id, ReadOnlySpan<UiSegment> segments, int selectedIndex, bool enabled = true)
	{
		var height = RadioHeight;
		var side = CheckboxSize;
		var drawList = ImGui.GetWindowDrawList();
		var text = Ui.Alpha(Ui.Scheme.OnSurface, enabled ? 1f : 0.45f);
		var picked = -1;

		using var scope = ImRaii.PushId(id);
		for (var i = 0; i < segments.Length; i++)
		{
			var segment = segments[i];
			if (i > 0)
			{
				ImGui.SameLine(0f, RadioOptionGap);
			}

			bool clicked;
			using (ImRaii.Disabled(!enabled))
			{
				clicked = ImGui.InvisibleButton($"##radio{i}", new Vector2(RadioWidth(segment.Label), height)) && enabled;
			}

			var hovered = enabled && ImGui.IsItemHovered();
			var min = ImGui.GetItemRectMin();
			var selected = i == selectedIndex;
			var ringMin = new Vector2(min.X, min.Y + ((height - side) * 0.5f));
			DrawRadio(drawList, ringMin, ringMin + new Vector2(side), selected, hovered, enabled);
			drawList.AddText(new Vector2(min.X + side + RadioLabelGap, min.Y + ((height - ImGui.GetTextLineHeight()) * 0.5f)),
				Ui.U32(text), segment.Label);

			if (hovered)
			{
				ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
				UiTooltip.Show(segment.Tooltip);
			}

			if (clicked && !selected)
			{
				picked = i;
			}
		}

		return picked;
	}

	/// <summary>The game's radio button over min..max (a square): the ring, and the dot while selected.</summary>
	public static void DrawRadio(ImDrawListPtr drawList, Vector2 min, Vector2 max, bool selected, bool hovered, bool enabled = true)
	{
		var tint = GameParts.Fade(enabled ? 1f : 0.5f);
		var center = (min + max) * 0.5f;
		var radius = (max.X - min.X) * 0.5f;
		if (GameParts.Draw(drawList, GameParts.Radio, min, max, tint))
		{
			if (selected)
			{
				_ = GameParts.Draw(drawList, GameParts.RadioDot, min, max, tint);
			}
		}
		else
		{
			var s = Ui.Scheme;
			drawList.AddCircle(center, radius * 0.8f, Ui.U32(s.Outline), 20, 1.5f * Ui.Scale);
			if (selected)
			{
				drawList.AddCircleFilled(center, radius * 0.45f, Ui.U32(new Vector4(1f, 0.76f, 0.29f, 1f)), 20);
			}
		}

		if (hovered)
		{
			drawList.AddCircleFilled(center, radius * 0.6f, Ui.U32(Vector4.One, 0.12f), 20);
		}
	}

	#endregion

	#region Drop-down

	private static float ComboArrowSize => ImGui.GetTextLineHeight() * 0.75f;

	public static float ComboWidthFor(string label)
	{
		var scale = Ui.Scale;
		return ImGui.CalcTextSize(label).X + ComboArrowSize + (34f * scale);
	}

	/// <summary>The game's drop-down: ▶ and the picked item; opens a list with the game's highlight. True when changed.</summary>
	public static bool Combo(string id, ref int index, IReadOnlyList<string> items, float width, string? emptyText = null, bool enabled = true,
		string? tooltip = null)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var height = ComboHeight;
		var empty = items.Count == 0;
		enabled &= !empty;
		var popupId = $"{id}_list";

		bool clicked;
		using (ImRaii.Disabled(!enabled))
		{
			clicked = ImGui.InvisibleButton(id, new Vector2(width, height)) && enabled;
		}

		var hovered = enabled && ImGui.IsItemHovered();
		var min = ImGui.GetItemRectMin();
		var max = ImGui.GetItemRectMax();
		var drawList = ImGui.GetWindowDrawList();
		var open = ImGui.IsPopupOpen(popupId);

		var drawn = GameParts.DrawThreeSlice(drawList, GameParts.DropDown, 11f, 11f, min, max, GameParts.Fade(enabled ? 1f : 0.55f));
		if (!drawn)
		{
			drawList.AddRectFilled(min, max, Ui.U32(s.SurfaceContainerHighest), height * 0.5f);
		}

		if (hovered || open)
		{
			drawList.AddRectFilled(min + new Vector2(2f * scale), max - new Vector2(2f * scale), Ui.U32(Vector4.One, open ? 0.06f : 0.1f), height * 0.5f);
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		var ink = drawn ? GameParts.Ink.OnButton : s.OnSurface;
		if (!enabled)
		{
			ink = Ui.Alpha(ink, 0.5f);
		}

		// The game's arrow on the left: pointing right while shut, down while open.
		var arrow = ComboArrowSize;
		var midY = min.Y + (height * GameParts.DropDown.Centre);
		var arrowCenter = new Vector2(min.X + (height * 0.45f) + (arrow * 0.25f), midY);
		if (!GameParts.DrawRotated(drawList, GameParts.DropDownArrow, arrowCenter, new Vector2(arrow * 0.75f), open ? 0f : -MathF.PI * 0.5f,
			Ui.U32(Vector4.One, enabled ? 1f : 0.5f)))
		{
			UiDraw.Chevron(drawList, arrowCenter, open ? 0f : 0.5f, ink, 4f * scale, 2f * scale);
		}

		var label = empty ? emptyText ?? string.Empty : index >= 0 && index < items.Count ? items[index] : string.Empty;
		var textX = arrowCenter.X + (arrow * 0.5f) + (6f * scale);
		var shown = UiDraw.Truncate(label, max.X - (12f * scale) - textX);
		drawList.AddText(new Vector2(textX, midY - (ImGui.GetTextLineHeight() * 0.5f)), Ui.U32(ink), shown);

		if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled) && !open)
		{
			UiTooltip.Show(tooltip);
		}

		if (clicked)
		{
			ImGui.OpenPopup(popupId);
		}

		if (!ImGui.IsPopupOpen(popupId))
		{
			return false;
		}

		var changed = false;
		var rowHeight = ImGui.GetTextLineHeight() + (8f * scale);
		var longest = 0f;
		foreach (var item in items)
		{
			longest = MathF.Max(longest, ImGui.CalcTextSize(item).X);
		}

		var popupWidth = MathF.Max(width, longest + (36f * scale));
		ImGui.SetNextWindowPos(new Vector2(min.X, max.Y + (2f * scale)), ImGuiCond.Appearing);
		ImGui.SetNextWindowSizeConstraints(new Vector2(popupWidth, 0f), new Vector2(popupWidth, MathF.Max(rowHeight * 3f, 360f * scale)));
		using var popupPadding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(4f * scale));
		using var popupGap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0f, 1f * scale));
		using var popup = ImRaii.Popup(popupId, ImGuiWindowFlags.NoMove);
		if (!popup)
		{
			return false;
		}

		var popupDraw = ImGui.GetWindowDrawList();
		var rowWidth = ImGui.GetContentRegionAvail().X;
		for (var i = 0; i < items.Count; i++)
		{
			var rowMin = ImGui.GetCursorScreenPos();
			var rowMax = rowMin + new Vector2(rowWidth, rowHeight);
			if (ImGui.InvisibleButton($"##item{i}", new Vector2(rowWidth, rowHeight)))
			{
				changed = index != i;
				index = i;
				ImGui.CloseCurrentPopup();
			}

			var rowHovered = ImGui.IsItemHovered();
			var selected = i == index;
			if (selected || rowHovered)
			{
				if (!GameParts.Draw(popupDraw, GameParts.ListHighlight, rowMin, rowMax, GameParts.Fade(selected ? 0.95f : 0.55f)))
				{
					popupDraw.AddRectFilled(rowMin, rowMax, Ui.U32(s.SecondaryContainer, selected ? 0.9f : 0.5f), 4f * scale);
				}
			}

			if (selected && ImGui.IsWindowAppearing())
			{
				ImGui.SetScrollHereY(0.5f);
			}

			popupDraw.AddText(new Vector2(rowMin.X + (12f * scale), rowMin.Y + ((rowHeight - ImGui.GetTextLineHeight()) * 0.5f)),
				Ui.U32(s.OnSurface), items[i]);
		}

		return changed;
	}

	#endregion

	#region Text field

	/// <summary>The game's text field around an ImGui text input. Returns what the input returns.</summary>
	public static bool TextInput(string id, string hint, ref string text, int maxLength, float width,
		ImGuiInputTextFlags flags = ImGuiInputTextFlags.None, bool enabled = true)
	{
		var scale = Ui.Scale;
		var height = ComboHeight;
		var min = ImGui.GetCursorScreenPos();
		var max = min + new Vector2(width, height);
		var drawList = ImGui.GetWindowDrawList();
		var edgeScale = height / GameParts.TextField.H;
		var edges = new Vector4(8f, 8f, 8f, 8f);

		var drawn = GameParts.DrawSliced(drawList, GameParts.TextField, edges, min, max, edgeScale, GameParts.Fade(enabled ? 1f : 0.55f));
		if (!drawn)
		{
			drawList.AddRectFilled(min, max, Ui.U32(Ui.Scheme.SurfaceContainerHighest), 6f * scale);
		}

		var padY = MathF.Max(0f, (height - ImGui.GetTextLineHeight()) * 0.5f);
		bool result;
		using (ImRaii.PushColor(ImGuiCol.FrameBg, Vector4.Zero)
			.Push(ImGuiCol.FrameBgHovered, Vector4.Zero)
			.Push(ImGuiCol.FrameBgActive, Vector4.Zero)
			.Push(ImGuiCol.Text, drawn ? GameParts.Ink.OnTextField : Ui.Scheme.OnSurface)
			.Push(ImGuiCol.TextDisabled, Ui.Alpha(drawn ? GameParts.Ink.OnTextField : Ui.Scheme.OnSurface, 0.45f)))
		using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(10f * scale, padY)))
		using (ImRaii.Disabled(!enabled))
		{
			ImGui.SetNextItemWidth(width);
			result = ImGui.InputTextWithHint(id, hint, ref text, maxLength, flags);
		}

		if (ImGui.IsItemActive() && drawn)
		{
			_ = GameParts.DrawSliced(drawList, GameParts.TextFieldFocus, edges, min, max, edgeScale);
		}

		return result;
	}

	#endregion

	#region Sliders

	public static float SliderValueGutter(string longestValue)
	{
		return ImGui.CalcTextSize(longestValue).X + (14f * Ui.Scale);
	}

	public static bool Slider(string id, ref float value, float min, float max, string displayValue, float width, bool logarithmic = false,
		bool enabled = true, float step = 0f)
	{
		var low = value;
		var high = value;
		return SliderCore(id, ref low, ref high, min, max, width, displayValue, enabled, step, range: false, minSpan: 0f)
			&& Assign(ref value, low);
	}

	public static bool SliderInt(string id, ref int value, int min, int max, string displayValue, float width, bool logarithmic = false,
		bool enabled = true, int step = 0)
	{
		float low = value;
		var high = low;
		if (!SliderCore(id, ref low, ref high, min, max, width, displayValue, enabled, MathF.Max(1, step), range: false, minSpan: 0f))
		{
			return false;
		}

		var next = (int)MathF.Round(low);
		if (next == value)
		{
			return false;
		}

		value = next;
		return true;
	}

	public static bool RangeSlider(string id, ref float low, ref float high, float min, float max, float width, string format = "%.2f",
		bool enabled = true, float step = 0f, float minSpan = 0f, string? displayValue = null)
	{
		var readout = displayValue ?? $"{Ui.FormatValue(format, low)} - {Ui.FormatValue(format, high)}";
		return SliderCore(id, ref low, ref high, min, max, width, readout, enabled, step, range: true, minSpan);
	}

	public static bool RangeSliderInt(string id, ref int low, ref int high, int min, int max, float width, bool enabled = true, int step = 0,
		int minSpan = 0, string? displayValue = null)
	{
		float l = low;
		float h = high;
		if (!SliderCore(id, ref l, ref h, min, max, width, displayValue ?? $"{low} - {high}", enabled, MathF.Max(1, step), range: true, minSpan))
		{
			return false;
		}

		var nextLow = (int)MathF.Round(l);
		var nextHigh = (int)MathF.Round(h);
		if (nextLow == low && nextHigh == high)
		{
			return false;
		}

		low = nextLow;
		high = nextHigh;
		return true;
	}

	private static bool Assign(ref float target, float value)
	{
		target = value;
		return true;
	}

	// The game's gauge slider: dark track, green fill (from the start, or between the two handles), metal knob(s);
	// the value to the right. Click or drag to set; in a range the nearer handle moves.
	private static bool SliderCore(string id, ref float low, ref float high, float min, float max, float width, string readout, bool enabled,
		float step, bool range, float minSpan)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var k = SliderPartScale;
		var height = ButtonHeight;
		var knob = new Vector2(GameParts.SliderKnob.W, GameParts.SliderKnob.H) * k;
		var origin = ImGui.GetCursorScreenPos();
		var trackMin = new Vector2(origin.X + (knob.X * 0.5f), origin.Y + ((height - (GameParts.SliderTrack.H * k)) * 0.5f));
		var trackMax = new Vector2(origin.X + width - (knob.X * 0.5f), trackMin.Y + (GameParts.SliderTrack.H * k));
		var span = MathF.Max(1e-6f, max - min);

		bool active;
		bool hovered;
		var itemId = ImGui.GetID(id);
		using (ImRaii.Disabled(!enabled))
		{
			_ = ImGui.InvisibleButton(id, new Vector2(width, height));
			active = enabled && ImGui.IsItemActive();
			hovered = enabled && ImGui.IsItemHovered();
		}

		var changed = false;
		if (active)
		{
			var t = Math.Clamp((ImGui.GetIO().MousePos.X - trackMin.X) / MathF.Max(1f, trackMax.X - trackMin.X), 0f, 1f);
			var picked = min + (t * span);
			if (step > 0f)
			{
				picked = min + (MathF.Round((picked - min) / step) * step);
			}

			picked = Math.Clamp(picked, min, max);

			if (!range)
			{
				if (picked != low)
				{
					low = high = picked;
					changed = true;
				}
			}
			else
			{
				if (ImGui.IsItemActivated() || !RangeHandles.TryGetValue(itemId, out var handle))
				{
					handle = MathF.Abs(picked - low) <= MathF.Abs(picked - high) ? 0 : 1;
					if (low == high)
					{
						handle = picked < low ? 0 : 1;
					}

					RangeHandles[itemId] = handle;
				}

				if (handle == 0)
				{
					var next = MathF.Min(picked, high - minSpan);
					if (next != low)
					{
						low = MathF.Max(min, next);
						changed = true;
					}
				}
				else
				{
					var next = MathF.Max(picked, low + minSpan);
					if (next != high)
					{
						high = MathF.Min(max, next);
						changed = true;
					}
				}
			}
		}
		else if (range && RangeHandles.Count > 64)
		{
			RangeHandles.Clear();
		}

		if (hovered || active)
		{
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		var drawList = ImGui.GetWindowDrawList();
		var tint = GameParts.Fade(enabled ? 1f : 0.5f);
		var x0 = trackMin.X + ((trackMax.X - trackMin.X) * Math.Clamp((low - min) / span, 0f, 1f));
		var x1 = trackMin.X + ((trackMax.X - trackMin.X) * Math.Clamp((high - min) / span, 0f, 1f));
		var fillFrom = range ? x0 : trackMin.X;

		var drawn = GameParts.DrawSliced(drawList, GameParts.SliderTrack, new Vector4(4f, 0f, 4f, 0f), trackMin, trackMax, k, tint);
		if (!drawn)
		{
			drawList.AddRectFilled(trackMin, trackMax, Ui.U32(s.SurfaceContainerHighest), (trackMax.Y - trackMin.Y) * 0.5f);
		}

		if (x1 - fillFrom > 1f)
		{
			var fillHeight = GameParts.SliderFill.H * k;
			var fillMin = new Vector2(fillFrom, ((trackMin.Y + trackMax.Y) * 0.5f) - (fillHeight * 0.5f));
			var fillMax = new Vector2(x1, fillMin.Y + fillHeight);
			if (!GameParts.DrawSliced(drawList, GameParts.SliderFill, new Vector4(4f, 0f, 4f, 0f), fillMin, fillMax, k, tint))
			{
				drawList.AddRectFilled(fillMin, fillMax, Ui.U32(s.Primary), fillHeight * 0.5f);
			}
		}

		var midY = (trackMin.Y + trackMax.Y) * 0.5f;
		DrawKnob(drawList, new Vector2(x1, midY), knob, tint, hovered || active);
		if (range)
		{
			DrawKnob(drawList, new Vector2(x0, midY), knob, tint, hovered || active);
		}

		// The readout sits right after the control, in the gutter the row reserved.
		var readoutColor = enabled ? s.OnSurface : Ui.Alpha(s.OnSurface, Ui.DisabledContent);
		drawList.AddText(new Vector2(origin.X + width + (10f * scale), origin.Y + ((height - ImGui.GetTextLineHeight()) * 0.5f)),
			Ui.U32(readoutColor), readout);

		return changed;
	}

	private static void DrawKnob(ImDrawListPtr drawList, Vector2 center, Vector2 size, uint tint, bool lit)
	{
		if (!GameParts.Draw(drawList, GameParts.SliderKnob, center - (size * 0.5f), center + (size * 0.5f), tint))
		{
			drawList.AddCircleFilled(center, size.X * 0.5f, Ui.U32(Ui.Scheme.Primary), 24);
		}

		if (lit)
		{
			drawList.AddCircleFilled(center, size.X * 0.42f, Ui.U32(Vector4.One, 0.15f), 24);
		}
	}

	#endregion

	#region Structure and notices

	public static void Divider(float verticalPadding = 8f)
	{
		var scale = Ui.Scale;
		var pad = verticalPadding * scale;
		ImGui.Dummy(new Vector2(0f, pad));
		var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
		var at = ImGui.GetCursorScreenPos();
		var drawList = ImGui.GetWindowDrawList();
		var lineHeight = GameParts.Line.H * scale;
		if (!GameParts.DrawSliced(drawList, GameParts.Line, new Vector4(4f, 0f, 4f, 0f), at - new Vector2(0f, lineHeight * 0.5f),
			at + new Vector2(width, lineHeight * 0.5f), scale, GameParts.Fade(0.8f)))
		{
			drawList.AddLine(at, at + new Vector2(width, 0f), Ui.U32(Ui.Scheme.OutlineVariant, 0.7f), 1f * scale);
		}

		ImGui.Dummy(new Vector2(width, pad));
	}

	/// <summary>A small upper-case group heading with a rule to the right edge.</summary>
	/// <param name="ruleLength">
	/// How long the rule after the label is, fading out at its end; null runs it to the right edge. A card with a picture
	/// behind its right side passes a short one, so the rule doesn't cut across the picture.
	/// </param>
	public static void SectionLabel(string text, Vector4? accent = null, float? ruleLength = null)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		if (!SectionLabels.TryGetValue(text, out var upper))
		{
			if (SectionLabels.Count >= 256)
			{
				SectionLabels.Clear();
			}

			upper = text.ToUpperInvariant();
			SectionLabels[text] = upper;
		}

		using var font = ImRaii.PushFont(Ui.LabelSmall);
		var size = ImGui.CalcTextSize(upper);
		var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
		ImGui.Dummy(new Vector2(width, size.Y + (14f * scale)));
		var min = ImGui.GetItemRectMin();
		var max = ImGui.GetItemRectMax();
		var drawList = ImGui.GetWindowDrawList();
		var y = min.Y + (10f * scale);
		drawList.AddText(new Vector2(min.X, y), Ui.U32(accent ?? s.OnSurface, 0.95f), upper);
		var ruleX = min.X + size.X + (10f * scale);
		var ruleY = y + (size.Y * 0.5f);
		if (ruleLength is { } length)
		{
			var end = MathF.Min(max.X, ruleX + length);
			if (end > ruleX)
			{
				var solid = Ui.U32(s.OutlineVariant, 0.55f);
				var clear = Ui.U32(s.OutlineVariant, 0f);
				drawList.AddRectFilledMultiColor(new Vector2(ruleX, ruleY - (0.5f * scale)), new Vector2(end, ruleY + (0.5f * scale)),
					solid, clear, clear, solid);
			}
		}
		else if (max.X > ruleX)
		{
			drawList.AddLine(new Vector2(ruleX, ruleY), new Vector2(max.X, ruleY), Ui.U32(s.OutlineVariant, 0.55f), 1f * scale);
		}
	}

	public static bool Banner(string id, string message, UiSeverity severity, FontAwesomeIcon icon, string? actionLabel = null, string? tooltip = null)
	{
		return Banner(id, message, severity, icon, out _, actionLabel, tooltip);
	}

	/// <summary>A notice across the page in its severity's colour; returns true when its action is clicked.</summary>
	public static bool Banner(string id, string message, UiSeverity severity, FontAwesomeIcon icon, out bool hovered, string? actionLabel = null,
		string? tooltip = null)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var color = Ui.Severity(severity);
		var container = Ui.SeverityContainer(severity);
		var pad = new Vector2(16f, 12f) * scale;
		var width = MathF.Max(64f * scale, ImGui.GetContentRegionAvail().X);
		var iconWidth = icon != FontAwesomeIcon.None ? UiDraw.MeasureIcon(icon).X + (12f * scale) : 0f;
		var actionWidth = string.IsNullOrEmpty(actionLabel) ? 0f : ButtonWidth(FontAwesomeIcon.None, actionLabel) + (12f * scale);
		var textWidth = MathF.Max(32f * scale, width - (pad.X * 2f) - iconWidth - actionWidth);
		var textSize = ImGui.CalcTextSize(message, false, textWidth);
		var height = MathF.Max(textSize.Y, string.IsNullOrEmpty(actionLabel) ? 0f : ButtonHeight) + (pad.Y * 2f);
		var min = ImGui.GetCursorScreenPos();
		var max = min + new Vector2(width, height);
		var drawList = ImGui.GetWindowDrawList();

		hovered = UiDraw.MouseOver(min, max);
		drawList.AddRectFilled(min, max, Ui.U32(container, 0.55f), Ui.ShapeMedium);
		UiDraw.AccentRail(drawList, min.X + (2f * scale), 3f * scale, min.Y + (6f * scale), max.Y - (6f * scale), Ui.Alpha(color, 0.9f),
			UiDraw.ResolveFade(40f, 0.35f, height));

		var textY = min.Y + ((height - textSize.Y) * 0.5f);
		if (icon != FontAwesomeIcon.None)
		{
			var iconSize = UiDraw.MeasureIcon(icon);
			var iconY = textSize.Y <= ImGui.GetTextLineHeight() * 1.5f ? min.Y + ((height - iconSize.Y) * 0.5f) : textY + (ImGui.GetTextLineHeight() * 0.1f);
			UiDraw.Icon(drawList, icon, new Vector2(min.X + pad.X, iconY), color);
		}

		_ = UiDraw.WrappedText(message, new Vector2(min.X + pad.X + iconWidth, textY), textWidth, Ui.Alpha(s.OnSurface, 0.94f));

		var clicked = false;
		if (!string.IsNullOrEmpty(actionLabel))
		{
			using var scope = ImRaii.PushId(id);
			ImGui.SetCursorScreenPos(new Vector2(max.X - pad.X - actionWidth + (12f * scale), min.Y + ((height - ButtonHeight) * 0.5f)));
			clicked = Button("##action", actionLabel, UiButtonStyle.Text);
		}

		ImGui.SetCursorScreenPos(new Vector2(min.X, max.Y));
		ImGui.Dummy(new Vector2(width, 0f));
		if (hovered)
		{
			UiTooltip.Show(tooltip);
		}

		return clicked;
	}

	/// <summary>Nothing to show: an icon, a headline (in the game's title font) and what to do about it.</summary>
	public static bool EmptyState(string id, string headline, string? supporting = null, FontAwesomeIcon icon = FontAwesomeIcon.Inbox,
		string? actionLabel = null)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var width = MathF.Max(64f * scale, ImGui.GetContentRegionAvail().X);
		var maxWidth = MathF.Min(width, 360f * scale);
		var start = ImGui.GetCursorScreenPos();
		var centerX = start.X + (width * 0.5f);
		var drawList = ImGui.GetWindowDrawList();
		var y = start.Y + (16f * scale);
		var disc = 56f * scale;
		var discMin = new Vector2(centerX - (disc * 0.5f), y);
		var discMax = discMin + new Vector2(disc);
		drawList.AddCircleFilled((discMin + discMax) * 0.5f, disc * 0.5f, Ui.U32(s.SecondaryContainer, 0.8f), 48);
		UiDraw.IconCentered(drawList, icon, discMin, discMax, s.OnSecondaryContainer);
		y = discMax.Y + (12f * scale);

		using (ImRaii.PushFont(Ui.Heading))
		{
			y = CenteredBlock(headline, centerX, y, maxWidth, Ui.Alpha(s.OnSurface, 0.95f));
		}

		if (!string.IsNullOrEmpty(supporting))
		{
			y = CenteredBlock(supporting, centerX, y + (4f * scale), maxWidth, Ui.Alpha(s.OnSurfaceVariant, 0.9f));
		}

		var clicked = false;
		if (!string.IsNullOrEmpty(actionLabel))
		{
			using var scope = ImRaii.PushId(id);
			var buttonWidth = ButtonWidth(FontAwesomeIcon.None, actionLabel);
			ImGui.SetCursorScreenPos(new Vector2(centerX - (buttonWidth * 0.5f), y + (12f * scale)));
			clicked = Button("##action", actionLabel);
			y = ImGui.GetItemRectMax().Y;
		}

		ImGui.SetCursorScreenPos(new Vector2(start.X, y + (16f * scale)));
		ImGui.Dummy(new Vector2(width, 0f));
		return clicked;
	}

	private static float CenteredBlock(string text, float centerX, float top, float maxWidth, Vector4 color)
	{
		var width = ImGui.CalcTextSize(text, false, maxWidth).X;
		return UiDraw.WrappedText(text, new Vector2(centerX - (width * 0.5f), top), maxWidth, color);
	}

	/// <summary>A thin progress bar, with an optional marker line.</summary>
	public static void LinearProgress(Vector2 size, float fraction, float? marker = null, Vector4? markerColor = null)
	{
		if (size.X <= 0f)
		{
			size.X = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
		}

		size.Y = MathF.Max(1f, size.Y);
		ImGui.Dummy(size);
		DrawLinearProgress(ImGui.GetWindowDrawList(), ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), fraction, marker, markerColor);
	}

	/// <summary>The progress bar over min..max (also for drawn examples of it).</summary>
	public static void DrawLinearProgress(ImDrawListPtr drawList, Vector2 min, Vector2 max, float fraction, float? marker = null,
		Vector4? markerColor = null)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var size = max - min;
		var radius = size.Y * 0.5f;
		var midY = (min.Y + max.Y) * 0.5f;
		fraction = float.IsNaN(fraction) ? 0f : Math.Clamp(fraction, 0f, 1f);
		var end = float.Lerp(min.X, max.X, fraction);
		var gap = fraction > 0f && fraction < 1f ? MathF.Min(4f * scale, size.Y) : 0f;
		var restStart = MathF.Min(max.X, end + gap);
		if (max.X - restStart > 0.5f)
		{
			// The light theme's pale accent container vanishes over a bright scene: a bronze track there.
			drawList.AddRectFilled(new Vector2(restStart, min.Y), max,
				s.IsLight ? Ui.U32(s.Outline, 0.45f) : Ui.U32(s.SecondaryContainer), radius);
			if (max.X - restStart >= size.Y)
			{
				drawList.AddCircleFilled(new Vector2(max.X - radius, midY), MathF.Min(2f * scale, radius), Ui.U32(s.Primary), 12);
			}
		}

		if (end - min.X > 0.5f)
		{
			drawList.AddRectFilled(min, new Vector2(end, max.Y), Ui.U32(s.Primary), radius);
		}

		if (marker is > 0f and < 1f)
		{
			var x = float.Lerp(min.X, max.X, marker.Value);
			var over = 2f * scale;
			drawList.AddLine(new Vector2(x, min.Y - over), new Vector2(x, max.Y + over), Ui.U32(markerColor ?? s.Tertiary), 2f * scale);
		}
	}

	/// <summary>A colour swatch that opens ImGui's colour picker.</summary>
	public static bool ColorSwatch(string id, ref Vector4 color, Vector4? defaultColor = null, bool alpha = true, bool enabled = true,
		string? tooltip = null)
	{
		var flags = ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.AlphaPreviewHalf
			| (alpha ? ImGuiColorEditFlags.AlphaBar : ImGuiColorEditFlags.NoAlpha);
		bool changed;
		using (ImRaii.Disabled(!enabled))
		{
			changed = ImGui.ColorEdit4(id, ref color, flags);
		}

		if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
		{
			UiTooltip.Show(tooltip);
		}

		return changed && enabled;
	}

	#endregion

	#region Window actions

	private static float WindowActionsPadding => 4f * Ui.Scale;
	private static float WindowActionsGap => 2f * Ui.Scale;
	private static float WindowActionsDividerGap => 6f * Ui.Scale;

	private static float ActionsWidth(int count) => count > 0 ? (IconButtonSize * count) + (WindowActionsGap * (count - 1)) : 0f;

	public static Vector2 WindowActionsSize(int actionCount)
	{
		var leading = ActionsWidth(actionCount);
		var divider = leading > 0f ? WindowActionsDividerGap * 2f : 0f;
		return new Vector2((WindowActionsPadding * 2f) + leading + divider + IconButtonSize, IconButtonSize + (WindowActionsPadding * 2f));
	}

	/// <summary>
	/// A pill at the window's top-right with the given icon buttons and the game's close button. Returns the index of
	/// the action clicked, or -1; <paramref name="closed"/> when close was clicked.
	/// </summary>
	public static int WindowActions(string id, Vector2 topRight, ReadOnlySpan<UiWindowAction> actions, out bool closed, Vector4? fill = null,
		string closeTooltip = "Close")
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var size = WindowActionsSize(actions.Length);
		var min = new Vector2(topRight.X - size.X, topRight.Y);
		var drawList = ImGui.GetWindowDrawList();
		drawList.AddRectFilled(min, min + size, Ui.U32(fill ?? Ui.Alpha(s.Surface, 0.72f)), Ui.ShapeFull);

		using var scope = ImRaii.PushId(id);
		var result = -1;
		var x = min.X + WindowActionsPadding;
		var y = min.Y + WindowActionsPadding;
		for (var i = 0; i < actions.Length; i++)
		{
			ImGui.SetCursorScreenPos(new Vector2(x, y));
			if (IconButton(actions[i].Id, actions[i].Icon, actions[i].Tooltip))
			{
				result = i;
			}

			x += IconButtonSize + WindowActionsGap;
		}

		if (actions.Length > 0)
		{
			x += WindowActionsDividerGap - WindowActionsGap;
			drawList.AddLine(new Vector2(x, y + (8f * scale)), new Vector2(x, y + IconButtonSize - (8f * scale)), Ui.U32(s.OutlineVariant, 0.9f),
				1f * scale);
			x += WindowActionsDividerGap;
		}

		ImGui.SetCursorScreenPos(new Vector2(x, y));
		closed = CloseButton("##close", closeTooltip);
		return result;
	}

	#endregion
}
