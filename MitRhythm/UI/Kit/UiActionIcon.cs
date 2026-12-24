using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility.Raii;

namespace MitRhythm.UI;

/// <summary>
/// An action's icon as the game's hotbar shows it: the icon under the game's glass frame, a cooldown sweep with the
/// seconds left, charge pips, and an empty slot when there is no icon.
/// </summary>
internal static class UiActionIcon
{
	public static float Rounding(float size) => MathF.Min(Ui.ShapeSmall, size * 0.18f);

	public static bool Draw(string id, IDalamudTextureWrap? texture, float size, UiCooldown? cooldown = null, bool enabled = true,
		string? tooltip = null)
	{
		var s = Ui.Scheme;
		size = MathF.Max(size, 1f);
		var extent = new Vector2(size);
		bool clicked;
		using (ImRaii.Disabled(!enabled))
		{
			clicked = ImGui.InvisibleButton(id, extent) && enabled;
		}

		var hovered = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled);
		var active = enabled && ImGui.IsItemActive();
		var min = ImGui.GetItemRectMin();
		var max = min + extent;
		var drawList = ImGui.GetWindowDrawList();
		var rounding = Rounding(size);

		if (!Image(drawList, texture, min, max, rounding, enabled ? 1f : Ui.DisabledContent))
		{
			EmptySlot(drawList, min, max, rounding);
		}
		else
		{
			if (cooldown is { } cd && enabled)
			{
				Cooldown(drawList, cd, min, max, rounding);
			}

			if (!Frame(drawList, min, max, enabled ? 1f : 0.5f))
			{
				drawList.AddRect(min, max, Ui.U32(s.OutlineVariant, 0.8f), rounding, ImDrawFlags.None, 1f * Ui.Scale);
			}
		}

		if (enabled && (hovered || active))
		{
			drawList.AddRectFilled(min, max, Ui.U32(Vector4.One, active ? 0.12f : 0.08f), rounding);
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		if (hovered)
		{
			UiTooltip.Show(tooltip);
		}

		return clicked;
	}

	/// <summary>The icon in min..max; false when there is no usable texture.</summary>
	public static bool Image(ImDrawListPtr drawList, IDalamudTextureWrap? texture, Vector2 min, Vector2 max, float rounding, float alpha = 1f)
	{
		if (!UiDraw.Usable(texture))
		{
			return false;
		}

		drawList.AddImageRounded(texture.Handle, min, max, Vector2.Zero, Vector2.One, Ui.U32(Vector4.One, alpha), rounding);
		return true;
	}

	/// <summary>The game's glass frame over an icon drawn in min..max; false when the frame isn't loaded.</summary>
	public static bool Frame(ImDrawListPtr drawList, Vector2 min, Vector2 max, float alpha = 1f)
	{
		// As the game lays it (and ImGuiHelper.DrawActionOverlay): in units of 1/82 of the icon, the 88 x 94 cover
		// starts 3 left of and 4 above the icon, so its rounded rim sits on the icon's corners.
		var unit = (max - min) / 82f;
		return GameParts.Draw(drawList, GameParts.IconFrame, min - (unit * new Vector2(3f, 4f)), max + (unit * new Vector2(3f, 8f)),
			GameParts.Fade(alpha));
	}

	/// <summary>An empty hotbar slot in min..max (the game's, or a flat one while it loads).</summary>
	public static void EmptySlot(ImDrawListPtr drawList, Vector2 min, Vector2 max, float rounding)
	{
		if (GameParts.Draw(drawList, GameParts.IconSlot, min, max, GameParts.Fade(0.8f)))
		{
			return;
		}

		var s = Ui.Scheme;
		drawList.AddRectFilled(min, max, Ui.U32(s.SurfaceContainerLowest, 0.55f), rounding);
		drawList.AddRect(min, max, Ui.U32(s.OutlineVariant, 0.6f), rounding, ImDrawFlags.None, 1f * Ui.Scale);
	}

	private static void Cooldown(ImDrawListPtr drawList, UiCooldown cooldown, Vector2 min, Vector2 max, float rounding)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var size = max.X - min.X;
		var center = (min + max) * 0.5f;
		if (cooldown.IsCoolingDown)
		{
			var recast = cooldown.RecastTime;
			var elapsed = MathF.Max(0f, cooldown.Elapsed);
			var done = recast <= 0f ? 0f : cooldown.MaxCharges > 1 ? elapsed % recast : Math.Clamp(elapsed, 0f, recast);
			var hasCharge = cooldown.MaxCharges > 1 && cooldown.CurrentCharges > 0;
			drawList.AddRectFilled(min, max, Ui.U32(s.Scrim, hasCharge ? 0.25f : 0.6f), rounding);
			if (recast > 0f && size >= 28f * scale)
			{
				var thickness = MathF.Max(2f * scale, size * 0.06f);
				var radius = (size * 0.5f) - thickness - (3f * scale);
				drawList.AddCircle(center, radius, Ui.U32(s.OnSurface, 0.2f), 32, thickness);
				UiDraw.Arc(drawList, center, radius, 0f, done / recast, s.Primary, thickness);
			}

			var text = recast <= 0f ? "0" : Math.Max(1, (int)MathF.Ceiling(recast - done)).ToString();
			var textSize = ImGui.CalcTextSize(text);
			var at = center - (textSize * 0.5f);
			drawList.AddText(at + new Vector2(scale), Ui.U32(s.Scrim, 0.8f), text);
			drawList.AddText(at, Ui.U32(new Vector4(1f, 1f, 1f, 1f)), text);
		}

		if (cooldown.MaxCharges > 1)
		{
			Charges(drawList, cooldown.CurrentCharges, cooldown.MaxCharges, min, max);
		}
	}

	private static void Charges(ImDrawListPtr drawList, int current, int maximum, Vector2 min, Vector2 max)
	{
		var s = Ui.Scheme;
		var scale = Ui.Scale;
		var size = max.X - min.X;
		var margin = 4f * scale;
		var room = size - (margin * 2f);
		if (room <= 2f)
		{
			return;
		}

		var radius = MathF.Max(1f, MathF.Min(MathF.Max(2f * scale, size * 0.045f), room / (maximum * 3.2f)));
		var gap = radius * 1.2f;
		var total = (maximum * radius * 2f) + ((maximum - 1) * gap);
		var y = max.Y - radius - margin;
		var x0 = ((min.X + max.X) * 0.5f) - (total * 0.5f) + radius;
		var back = 2f * scale;
		drawList.AddRectFilled(new Vector2(x0 - radius - back, y - radius - back), new Vector2(x0 - radius + total + back, y + radius + back),
			Ui.U32(s.Scrim, 0.55f), radius + back);
		for (var i = 0; i < maximum; i++)
		{
			var c = new Vector2(x0 + (i * ((radius * 2f) + gap)), y);
			if (i < current)
			{
				drawList.AddCircleFilled(c, radius, Ui.U32(s.Primary), 12);
			}
			else
			{
				drawList.AddCircle(c, MathF.Max(0.5f, radius - (0.5f * scale)), Ui.U32(s.OnSurface, 0.6f), 12, 1f * scale);
			}
		}
	}
}
