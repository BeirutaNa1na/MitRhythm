using MitRhythm.Engine;

namespace MitRhythm.UI;

/// <summary>
/// An icon for each kind of mechanic, and what it means. They're the game's own buff and debuff icons, the same ones as on
/// XIVA's timeline, so none looks like an action.
/// </summary>
internal static class MarkIcons
{
	/// <summary>A buff's art sits higher in its texture than a debuff's.</summary>
	public sealed record Entry(MarkKind Kind, uint Icon, bool Buff, string Name, string Meaning);

	public static readonly Entry[] All =
	[
		new(MarkKind.Raidwide, 215057, false, "Raidwide", "Hits the party."),
		new(MarkKind.Heavy, 215020, false, "Heavy raidwide", "Hits the party hard."),
		new(MarkKind.Tankbuster, 215053, false, "Tankbuster", "Hits a tank, or both."),
		new(MarkKind.Knockback, 215723, false, "Knockback", "Pushes you, unless you're immune to it."),
		new(MarkKind.Move, 215773, false, "Movement", "You have to move, so long casts don't fit. Only for some jobs."),
		new(MarkKind.NoAction, 215013, false, "Can't act", "Stunned, asleep or in a cutscene."),
		new(MarkKind.Downtime, 215045, false, "Boss away", "Nothing to attack until it's back."),
		new(MarkKind.Potion, 216203, true, "Potion", "When the party drinks its potions."),
		new(MarkKind.BossCast, 215005, false, "Boss cast", "The boss starts to cast something."),
	];

	// 48 x 64, of which 54 rows are the art: from row 1 for buffs, from row 8 for debuffs.
	private const float Rows = 64f;
	private const float ArtRows = 54f;
	private const float Aspect = 48f / ArtRows;

	public static Entry Of(MarkKind kind) => Array.Find(All, e => e.Kind == kind)!;

	public static void Draw(ImDrawListPtr dl, MarkKind kind, Vector2 center, float height, float alpha = 1f)
	{
		var entry = Of(kind);
		if (Icons.Get(entry.Icon) is not { } texture)
		{
			return;
		}

		var half = new Vector2(height * Aspect, height) * 0.5f;
		var top = entry.Buff ? 1f : 8f;
		dl.AddImage(texture.Handle, center - half, center + half, new Vector2(0f, top / Rows), new Vector2(1f, (top + ArtRows) / Rows),
			Ui.U32(Vector4.One, alpha));
	}
}
