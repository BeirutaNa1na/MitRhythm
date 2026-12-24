namespace MitRhythm.Engine;

internal enum EffectKind
{
	Mitigation,
	Shield,
	Invulnerability,
	KnockbackImmunity,
	Healing,
}

internal enum EffectReach
{
	Party,

	/// <summary>On the enemies: everyone they hit takes less.</summary>
	Enemy,

	/// <summary>Yourself, or the one player it's put on.</summary>
	One,
}

/// <summary>What an action leaves up and for how long.</summary>
/// <param name="Covers">It has to be up when a hit lands; most healing doesn't.</param>
internal sealed record Effect(EffectKind Kind, EffectReach Reach, float Seconds, bool Covers)
{
	/// <summary>A shield, gone after the hit it takes. (Haima and Panhaima put a new one up each time.)</summary>
	public bool UsedUp { get; init; } = Kind == EffectKind.Shield;
}

// How long the actions in plans last, by English name, from the game's own descriptions. An action that isn't here does its
// thing when pressed (a heal, Provoke ...).
internal static class Effects
{
	private static readonly Dictionary<string, Effect> Table = Build();

	// Traits lengthen these: in a duty synced below the level they last this long instead.
	private static readonly Dictionary<string, (int Level, float Seconds)> ShorterBelow = new(StringComparer.OrdinalIgnoreCase)
	{
		["Reprisal"] = (98, 10f), ["Feint"] = (98, 10f), ["Addle"] = (98, 10f),
		["Intervention"] = (82, 6f), ["Nascent Flash"] = (82, 6f), ["Sheltron"] = (74, 4f),
	};

	public static IEnumerable<string> Names => Table.Keys;

	public static Effect? Of(string action, int level)
	{
		var effect = Table.GetValueOrDefault(action);
		return effect != null && ShorterBelow.TryGetValue(action, out var shorter) && level < shorter.Level
			? effect with { Seconds = shorter.Seconds }
			: effect;
	}

	private static Dictionary<string, Effect> Build()
	{
		var table = new Dictionary<string, Effect>(StringComparer.OrdinalIgnoreCase);
		void Add(EffectKind kind, EffectReach reach, bool covers, params (string Action, float Seconds)[] actions)
		{
			foreach (var (action, seconds) in actions)
			{
				var effect = new Effect(kind, reach, seconds, covers);
				table.Add(action, action is "Haima" or "Panhaima" ? effect with { UsedUp = false } : effect);
			}
		}

		Add(EffectKind.Mitigation, EffectReach.Party, true,
			("Sacred Soil", 15), ("Expedient", 20), ("Fey Illumination", 20), ("Kerachole", 15), ("Holos", 20), ("Temperance", 20),
			("Plenary Indulgence", 10), ("Collective Unconscious", 10), ("Sun Sign", 15), ("Troubadour", 15), ("Tactician", 15),
			("Shield Samba", 15), ("Magick Barrier", 10), ("Dark Missionary", 15), ("Heart of Light", 15), ("Passage of Arms", 18));
		Add(EffectKind.Mitigation, EffectReach.Enemy, true,
			("Reprisal", 15), ("Feint", 15), ("Addle", 15), ("Dismantle", 10));
		Add(EffectKind.Mitigation, EffectReach.One, true,
			("Rampart", 20), ("Guardian", 15), ("Sentinel", 15), ("Damnation", 15), ("Vengeance", 15), ("Shadowed Vigil", 15),
			("Shadow Wall", 15), ("Great Nebula", 15), ("Nebula", 15), ("Bulwark", 10), ("Camouflage", 20), ("Dark Mind", 10),
			("Oblation", 10), ("Holy Sheltron", 8), ("Sheltron", 6), ("Intervention", 8), ("Bloodwhetting", 8), ("Raw Intuition", 6),
			("Nascent Flash", 8), ("Heart of Corundum", 8), ("Heart of Stone", 7), ("Thrill of Battle", 10), ("Riddle of Earth", 10),
			("Tengentsu", 4), ("Third Eye", 4), ("Taurochole", 15), ("Aquaveil", 8), ("Exaltation", 8), ("The Bole", 15), ("Cover", 12));

		Add(EffectKind.Shield, EffectReach.Party, true,
			("Concitation", 30), ("Succor", 30), ("Accession", 30), ("Deployment Tactics", 30), ("Consolation", 30),
			("Eukrasian Prognosis", 30), ("Eukrasian Prognosis II", 30), ("Panhaima", 15), ("Divine Caress", 10), ("Divine Veil", 30),
			("Shake It Off", 30), ("Tempera Grassa", 10));
		Add(EffectKind.Shield, EffectReach.One, true,
			("Adloquium", 30), ("Manifestation", 30), ("Eukrasian Diagnosis", 30), ("Haima", 15), ("Divine Benison", 15),
			("Celestial Intersection", 30), ("The Spire", 30), ("The Blackest Night", 7), ("Shade Shift", 20), ("Arcane Crest", 5),
			("Manaward", 20), ("Tempera Coat", 10), ("Radiant Aegis", 30));

		Add(EffectKind.Invulnerability, EffectReach.One, true,
			("Hallowed Ground", 10), ("Holmgang", 10), ("Living Dead", 10), ("Superbolide", 10));
		Add(EffectKind.KnockbackImmunity, EffectReach.One, true, ("Arm's Length", 6), ("Surecast", 6));

		// These heal back what lands while they're up.
		Add(EffectKind.Healing, EffectReach.Party, true, ("Macrocosmos", 15), ("Liturgy of the Bell", 20));
		Add(EffectKind.Healing, EffectReach.Party, false,
			("Whispering Dawn", 21), ("Seraphism", 20), ("Summon Seraph", 22), ("Asylum", 24), ("Medica II", 15), ("Medica III", 15),
			("Aspected Helios", 15), ("Helios Conjunction", 15), ("Celestial Opposition", 15), ("Earthly Star", 20), ("Neutral Sect", 20),
			("Physis", 15), ("Physis II", 15), ("Philosophia", 20), ("Zoe", 30), ("Nature's Minne", 15), ("Mantra", 15),
			("Improvisation", 15));
		Add(EffectKind.Healing, EffectReach.One, false,
			("Protraction", 10), ("Excogitation", 45), ("Regen", 18), ("Aspected Benefic", 15), ("The Ewer", 15), ("Krasis", 10),
			("Soteria", 15), ("Aurora", 18));
		return table;
	}
}
