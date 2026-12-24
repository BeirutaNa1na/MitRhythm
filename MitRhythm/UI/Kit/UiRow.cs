using Dalamud.Interface.Textures.TextureWraps;

namespace MitRhythm.UI;

/// <summary>Where a <see cref="UiRow"/> put its control, and whether the mouse is over the row.</summary>
internal readonly record struct UiRowInfo(Vector2 Min, Vector2 Max, Vector2 ControlPosition, bool Hovered);

/// <summary>
/// MitRhythm's setting row: a soft tile per setting instead of divided list rows,
/// an accent tick on the left while hovered, the name with its supporting text under it, and the control on the right.
/// Begin draws the tile and text; draw the control at ControlPosition; End reserves the space.
/// </summary>
internal static class UiRow
{
	public static float MaxControlWidth(FontAwesomeIcon leadingIcon = FontAwesomeIcon.None) =>
		MathF.Max(60f * Ui.Scale, ImGui.GetContentRegionAvail().X * 0.5f);

	public static UiRowInfo Begin(string title, string? supporting, Vector2 controlSize,
		FontAwesomeIcon leadingIcon = FontAwesomeIcon.None, IDalamudTextureWrap? leadingTexture = null,
		bool disabled = false, bool strikeThrough = false, Action<Vector2, float>? leading = null)
	{
		var s = Ui.Scheme;
		var dl = ImGui.GetWindowDrawList();
		var pad = Ui.Space2;
		var lineH = ImGui.GetTextLineHeight();
		var min = ImGui.GetCursorScreenPos();
		var width = ImGui.GetContentRegionAvail().X;

		// One the caller draws (its middle and size) is as high as the name and a line under it.
		var hasLead = leadingTexture != null || leadingIcon != FontAwesomeIcon.None || leading != null;
		var leadSize = lineH * (leading != null ? 2f : 1.3f);
		var textX = min.X + pad + (hasLead ? leadSize + Ui.Space2 : 0f);
		var controlGap = controlSize.X > 0f ? controlSize.X + Ui.Space3 : 0f;
		var textW = MathF.Max(40f * Ui.Scale, min.X + width - pad - controlGap - textX);

		var supH = string.IsNullOrEmpty(supporting) ? 0f : ImGui.CalcTextSize(supporting, false, textW).Y + (Ui.Space1 * 0.5f);
		var contentH = MathF.Max(MathF.Max(lineH + supH, controlSize.Y), leading != null ? leadSize : 0f);
		var max = new Vector2(min.X + width, min.Y + contentH + (pad * 2f));

		var hovered = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max);
		dl.AddRectFilled(min, max, Ui.U32(s.SurfaceContainerHighest, hovered ? 0.4f : 0.22f), Ui.ShapeSmall);
		if (hovered)
		{
			var tickH = MathF.Min(lineH * 1.2f, (max.Y - min.Y) - (pad * 2f));
			var midY = (min.Y + max.Y) * 0.5f;
			dl.AddRectFilled(new Vector2(min.X, midY - (tickH * 0.5f)), new Vector2(min.X + (3f * Ui.Scale), midY + (tickH * 0.5f)),
				Ui.U32(s.Primary), 2f * Ui.Scale);
		}

		var textAlpha = disabled ? 0.45f : 1f;
		var top = min.Y + pad + MathF.Max(0f, (contentH - (lineH + supH)) * 0.5f);
		if (leading != null)
		{
			leading(new Vector2(min.X + pad + (leadSize * 0.5f), (min.Y + max.Y) * 0.5f), leadSize);
		}
		else if (leadingTexture != null)
		{
			var leadMin = new Vector2(min.X + pad, top);
			dl.AddImageRounded(leadingTexture.Handle, leadMin, leadMin + new Vector2(leadSize), Vector2.Zero, Vector2.One,
				Ui.U32(new Vector4(1f, 1f, 1f, textAlpha)), Ui.ShapeSmall);
		}
		else if (leadingIcon != FontAwesomeIcon.None)
		{
			ImGui.PushFont(UiBuilder.IconFont);
			var glyph = leadingIcon.ToIconString();
			var glyphSize = ImGui.CalcTextSize(glyph);
			dl.AddText(new Vector2(min.X + pad + ((leadSize - glyphSize.X) * 0.5f), top + ((lineH - glyphSize.Y) * 0.5f)),
				Ui.U32(s.OnSurfaceVariant, textAlpha), glyph);
			ImGui.PopFont();
		}

		var titlePos = new Vector2(textX, top);
		dl.AddText(titlePos, Ui.U32(s.OnSurface, textAlpha), title);
		if (strikeThrough)
		{
			var titleW = ImGui.CalcTextSize(title).X;
			dl.AddLine(titlePos + new Vector2(0f, lineH * 0.55f), titlePos + new Vector2(titleW, lineH * 0.55f),
				Ui.U32(s.OnSurface, textAlpha), 1f * Ui.Scale);
		}

		if (supH > 0f)
		{
			ImGui.SetCursorScreenPos(new Vector2(textX, top + lineH + (Ui.Space1 * 0.5f)));
			ImGui.PushTextWrapPos(textX + textW - ImGui.GetWindowPos().X + ImGui.GetScrollX());
			ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(s.OnSurfaceVariant.X, s.OnSurfaceVariant.Y, s.OnSurfaceVariant.Z, 0.8f * textAlpha));
			ImGui.TextUnformatted(supporting);
			ImGui.PopStyleColor();
			ImGui.PopTextWrapPos();
		}

		var controlPos = new Vector2(max.X - pad - controlSize.X, min.Y + pad + ((contentH - controlSize.Y) * 0.5f));
		ImGui.SetCursorScreenPos(controlPos);
		return new UiRowInfo(min, max, controlPos, hovered);
	}

	public static void End(in UiRowInfo row)
	{
		ImGui.SetCursorScreenPos(row.Min);
		ImGui.Dummy(row.Max - row.Min);
		ImGui.Dummy(new Vector2(0f, Ui.Space1 * 0.5f));
	}

	/// <summary>Size of <see cref="Toggle"/>.</summary>
	public static Vector2 ToggleSize() => new(UiWidgets.CheckboxSize);

	/// <summary>MitRhythm's on/off control: the game's check box. Returns true when clicked (value flipped).</summary>
	public static bool Toggle(string id, ref bool value) => UiWidgets.Checkbox(id, ref value);
}
