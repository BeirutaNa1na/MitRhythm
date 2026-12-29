using ECommons.DalamudServices;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using MitRhythm.Engine;

namespace MitRhythm.UI;

/// <summary>
/// A red cross over the hotbar buttons whose press is skipped because the plan still needs the Aetherflow or Addersgall
/// (<see cref="StackGuard"/>).
/// </summary>
internal static unsafe class HotbarCrosses
{
	private const int StandardHotbarCount = 10;
	private const string CrossHotbar = "_ActionCross";

	private static readonly uint LineColor = ImGui.GetColorU32(new Vector4(0.95f, 0.2f, 0.2f, 0.95f));
	private static readonly uint EdgeColor = ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.7f));

	internal static void Draw()
	{
		if (!StackGuard.Any)
		{
			return;
		}

		var module = RaptureHotbarModule.Instance();
		if (module == null)
		{
			return;
		}

		for (var bar = 0; bar <= StandardHotbarCount; bar++)
		{
			DrawBar(module, bar == StandardHotbarCount ? CrossHotbar : bar == 0 ? "_ActionBar" : $"_ActionBar{bar:00}");
		}
	}

	private static void DrawBar(RaptureHotbarModule* module, string name)
	{
		var addon = (AddonActionBarBase*)(nint)Svc.GameGui.GetAddonByName(name, 1);
		if (addon == null || !addon->AtkUnitBase.IsVisible)
		{
			return;
		}

		var viewport = ImGui.GetMainViewport().Pos;
		var drawList = ImGui.GetBackgroundDrawList();
		var scale = addon->AtkUnitBase.Scale;
		var slots = addon->ActionBarSlotVector;
		var count = Math.Min((long)addon->SlotCount, slots.LongCount);
		for (var i = 0; i < count; i++)
		{
			var icon = slots[i].Icon;
			var slot = module->GetSlotById(addon->RaptureHotbarId, (uint)i);
			if (icon == null || slot == null || !icon->AtkResNode.IsVisible() ||
				slot->ApparentSlotType != RaptureHotbarModule.HotbarSlotType.Action || !StackGuard.IsBlocked(slot->ApparentActionId))
			{
				continue;
			}

			var size = new Vector2(icon->AtkResNode.Width, icon->AtkResNode.Height) * scale;
			var min = viewport + new Vector2(icon->AtkResNode.ScreenX, icon->AtkResNode.ScreenY) + (size * 0.15f);
			var max = min + (size * 0.7f);
			var width = MathF.Max(2f, size.X * 0.08f);
			Cross(EdgeColor, width + 2f);
			Cross(LineColor, width);

			void Cross(uint color, float thickness)
			{
				drawList.AddLine(min, max, color, thickness);
				drawList.AddLine(new Vector2(max.X, min.Y), new Vector2(min.X, max.Y), color, thickness);
			}
		}
	}
}
