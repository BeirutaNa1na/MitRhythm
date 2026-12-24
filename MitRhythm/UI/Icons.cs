using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using ECommons.DalamudServices;

namespace MitRhythm.UI;

internal static class Icons
{
	/// <summary>A game icon, or null while it loads.</summary>
	public static IDalamudTextureWrap? Get(uint icon) =>
		icon != 0 && Svc.Texture.TryGetFromGameIcon(new GameIconLookup(icon), out var texture) ? texture.GetWrapOrDefault() : null;

	/// <summary>The game's icon of a job.</summary>
	public static uint OfJob(ECommons.ExcelServices.Job job) => 62100 + (uint)job;

	/// <summary>The game's icon of all the melee, or all the casters.</summary>
	public static uint OfRole(Engine.Role role) => role switch { Engine.Role.Melee => 62584u, Engine.Role.Ranged => 62586u, _ => 62587u };
}
