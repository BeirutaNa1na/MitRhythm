namespace MitRhythm.Engine;

/// <summary>What happens in the fight. Kept in the settings by name.</summary>
public enum MarkKind
{
	// These land.
	Raidwide,
	Heavy,
	Tankbuster,
	Knockback,

	Move,
	NoAction,
	Downtime,
	Potion,
	BossCast,
}

/// <summary>Who a hit lands on.</summary>
internal enum HitOn
{
	Party,
	NonTanks,
	Tank,
	MainTank,
	OffTank,
}

/// <summary>Something of the fight itself (a hit, the boss leaving ...). End = Start for a moment.</summary>
internal sealed record Mark(string Phase, string Name, MarkKind Kind, float Start, float End)
{
	public HitOn On { get; init; }

	/// <summary>Of a hit: % of max HP before mitigation, 0 when it isn't known.</summary>
	public float Amount { get; init; }

	/// <summary>Of a hit: Magic, Physical or Darkness, or empty.</summary>
	public string Type { get; init; } = string.Empty;

	/// <summary>It lands at a moment (so it's in the plan's Hits), rather than going on for a while.</summary>
	public static bool Lands(MarkKind kind) => kind <= MarkKind.Knockback;

	/// <summary>
	/// The name without the detail in brackets, "Cyclonic Break (proteans + Sinsmite)", or for what isn't a hit after a colon,
	/// "Planar Prison: everyone stunned and moved".
	/// </summary>
	public string Short { get; } = Lands(Kind) ? Before(Name, " (") : Before(Before(Name, " ("), ": ");

	private static string Before(string name, string mark) => name.IndexOf(mark, StringComparison.Ordinal) is > 0 and var at ? name[..at] : name;
}

/// <summary>One landing: a hit that lands four times has four.</summary>
internal sealed class Hit(Mark mark, float time, int number)
{
	public Mark Mark { get; } = mark;
	public float Time { get; } = time;
	public int Number { get; } = number;

	/// <summary>The plan's actions that are up for it.</summary>
	public List<PlanRow> CoveredBy { get; } = [];

	/// <summary>A hit that also pushes is in the timeline twice.</summary>
	public bool IsSameMoment(Hit other) =>
		Mark != other.Mark && Mark.Phase == other.Mark.Phase && MathF.Abs(Time - other.Time) < 0.06f && Mark.Short == other.Mark.Short;
}

/// <summary>An action to use, and what it has to be up for.</summary>
internal sealed class PlanRow
{
	/// <summary>
	/// What an action puts up goes up about 0.6 seconds after the press, and a hit is checked against it about 0.7 seconds
	/// before the time the timeline has for it (measured: the plans' windows, made from logs, against the timelines). So it
	/// covers hits from this long after the press, and as much longer after it ran out.
	/// </summary>
	public const float Lead = 1.3f;

	/// <summary>That differs a little per action and hit, and so does the clock: missing a hit by less still counts.</summary>
	public const float Slack = 0.5f;

	// Kept free of that when saying from when on it can be used.
	private const float Margin = 0.6f;

	public required string Phase { get; init; }
	public required float Start { get; init; }
	public required float End { get; init; }
	public required string Action { get; init; }
	public required string Target { get; init; }

	// Null when the name isn't an action of this job.
	public PlanAction? Info { get; init; }
	public Effect? Effect { get; init; }

	public uint Icon => Info?.Icon ?? 0;
	public bool Gcd => Info is { Gcd: true };

	/// <summary>From the press until it's up.</summary>
	public float Cast => Info?.Cast ?? 0f;

	/// <summary>What the lane says about who it goes on ("Co-tank"), or empty.</summary>
	public string Who { get; init; } = string.Empty;

	/// <summary>The plan only wants it in some pulls (a backup, or for one debuff), so not pressing it isn't a miss.</summary>
	public bool Optional { get; init; }

	public string Key { get; init; } = string.Empty;

	/// <summary>What it has to be up for, in time order. Empty when nothing in the timeline is near, and for heals.</summary>
	public List<Hit> Hits { get; } = [];

	/// <summary>The first and last moment to use it and cover all of that (without hits: the plan's own window).</summary>
	public float Earliest { get; private set; }

	public float Latest { get; private set; }

	/// <summary>After this a press covers nothing any more.</summary>
	public float LastChance { get; private set; }

	// A hit before the first one it's for: it would use up a shield that is already there.
	private float _hitBefore = float.MinValue;

	// Side-by-side place on the lane among the rows that share its time.
	public int Column;
	public int Columns = 1;

	// This pull.
	public Verdict? Verdict;
	public float? UsedAt;
	public DateTime JudgedAt;

	public void Clear()
	{
		Verdict = null;
		UsedAt = null;
		JudgedAt = default;
	}

	/// <summary>"Akh Morn, Morn Afah", or empty.</summary>
	public string HitNames() => string.Join(", ", Hits.Select(static h => h.Mark.Short).Distinct());

	/// <summary>The time of the last hit it's up for when it goes off at a time of the phase.</summary>
	public float UpUntil(float landed) => landed + Lead + (Effect?.Seconds ?? 0f);

	/// <summary>Whether it's up for everything it's for when it goes off at a time of the phase.</summary>
	public bool Covers(float landed) => Hits.Count > 0 && landed + Lead <= Hits[0].Time + Slack && !EndsEarly(landed);

	/// <summary>It would be gone (run out, or a shield used up by a hit before) when the last hit it's for lands.</summary>
	public bool EndsEarly(float landed) =>
		Hits.Count > 0 && (UpUntil(landed) < Hits[^1].Time - Slack || landed + Lead < _hitBefore - Slack);

	/// <summary>It's still on cooldown until then.</summary>
	public void NotBefore(float time) => Earliest = MathF.Min(Start, MathF.Max(Earliest, time));

	/// <summary>
	/// Works out what the row is for: the hits it's up for when it's used at its time in the plan. Each list has hits that
	/// could matter to it, in time order; the first list with any is it.
	/// </summary>
	public void FindHits(ReadOnlySpan<List<Hit>> candidates)
	{
		(Earliest, Latest, LastChance) = (Start, End, End);
		if (Effect is not { Covers: true } effect)
		{
			return;
		}

		// Hits right as it goes up or runs out only count when there are no others.
		var up = Start + Cast + Lead;
		foreach (var (from, to) in (ReadOnlySpan<(float, float)>)[(0f, -Margin), (-Slack, Slack)])
		{
			foreach (var hits in candidates)
			{
				Hits.AddRange(hits.FindAll(h => h.Time >= up + from && h.Time <= up + effect.Seconds + to));
				if (Hits.Count == 0)
				{
					continue;
				}

				if (effect.UsedUp)
				{
					Hits.RemoveRange(1, Hits.Count - 1);
					_hitBefore = hits.FindLast(h => h.Time < Hits[0].Time)?.Time ?? float.MinValue;
				}

				// A press goes off after its cast.
				var early = Cast + Lead;
				Earliest = MathF.Min(Start, MathF.Max(Hits[^1].Time - effect.Seconds, _hitBefore) - early + Margin);
				Latest = MathF.Max(Start, Hits[0].Time - early);
				LastChance = MathF.Max(Start, Hits[^1].Time - early);
				Hits.ForEach(h => h.CoveredBy.Add(this));
				return;
			}
		}
	}
}
