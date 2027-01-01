using ECommons.ExcelServices;
using System.Text.RegularExpressions;

namespace MitRhythm.Engine;

internal enum Role
{
	None,
	Tank,
	Healer,
	Melee,
	Ranged,
	Caster,
}

/// <summary>A place in the party that changes what a job has planned.</summary>
public enum PartyPosition : byte
{
	MT,
	OT,
	M1,
	M2,
	R2,
	FakeMelee,
	R1, // last: saved settings have these as numbers
}

// The position played on each job, for the roles where it picks another plan: tanks have one each for MT and OT, and the
// Feints and Addles are split between the melees (M1, M2) and the casters (R2, and the one in a melee's place). A
// second physical ranged in a melee's place has party mitigation times of its own, in the fights with a plan for it. Healers
// have no position: their plan is the same wherever they stand.
internal static partial class PartyPositions
{
	private static readonly PartyPosition[] Tank = [PartyPosition.MT, PartyPosition.OT];
	private static readonly PartyPosition[] Melee = [PartyPosition.M1, PartyPosition.M2];
	private static readonly PartyPosition[] Ranged = [PartyPosition.R1, PartyPosition.FakeMelee];
	private static readonly PartyPosition[] Caster = [PartyPosition.R2, PartyPosition.FakeMelee];

	/// <summary>Every job with plans, in the game's role order.</summary>
	public static readonly Job[] Jobs =
	[
		Job.PLD, Job.WAR, Job.DRK, Job.GNB, Job.WHM, Job.SCH, Job.AST, Job.SGE, Job.MNK, Job.DRG, Job.NIN, Job.SAM,
		Job.RPR, Job.VPR, Job.BRD, Job.MCH, Job.DNC, Job.BLM, Job.SMN, Job.RDM, Job.PCT,
	];

	/// <summary>None = a job without plans.</summary>
	public static Role RoleOf(Job job) => job switch
	{
		Job.PLD or Job.WAR or Job.DRK or Job.GNB => Role.Tank,
		Job.WHM or Job.SCH or Job.AST or Job.SGE => Role.Healer,
		Job.MNK or Job.DRG or Job.NIN or Job.SAM or Job.RPR or Job.VPR => Role.Melee,
		Job.BRD or Job.MCH or Job.DNC => Role.Ranged,
		Job.BLM or Job.SMN or Job.RDM or Job.PCT => Role.Caster,
		_ => Role.None,
	};

	/// <summary>The positions a job can pick from; none when it makes no difference.</summary>
	public static PartyPosition[] Options(Job job) => RoleOf(job) switch
	{
		Role.Tank => Tank,
		Role.Melee => Melee,
		Role.Ranged => Ranged,
		Role.Caster => Caster,
		_ => [],
	};

	public static PartyPosition? Get(Job job)
	{
		var options = Options(job);
		if (Plugin.Config.Positions.TryGetValue(job, out var position) && Array.IndexOf(options, position) >= 0)
		{
			return position;
		}

		return options.Length == 0 ? null : job is Job.PLD or Job.GNB ? PartyPosition.OT : options[0];
	}

	/// <summary>The position a job plays, or null where it makes no difference in this fight.</summary>
	public static PartyPosition? Get(Job job, string dir) => RoleOf(job) == Role.Ranged && !PlanFiles.HasRangedPositions(dir) ? null : Get(job);

	public static void Set(Job job, PartyPosition position)
	{
		Plugin.Config.Positions[job] = position;
		Plugin.Config.Save();
		FightClock.Reload();
	}

	/// <summary>The other position of a job that has them.</summary>
	public static PartyPosition? Next(Job job) =>
		Get(job) is { } now && Options(job) is var options ? options[(Array.IndexOf(options, now) + 1) % options.Length] : null;

	public static string Name(PartyPosition position) => position == PartyPosition.FakeMelee ? "Fake melee" : position.ToString();

	/// <summary>Whether a Move / Potion row's names ("Melee", "SCH" ...) include this job; none = everyone.</summary>
	public static bool Applies(string names, Job job)
	{
		var list = names.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		return list.Length == 0 || Array.Exists(list, n => n.Equals(job.ToString(), StringComparison.OrdinalIgnoreCase) ||
			n.Equals(RoleOf(job).ToString(), StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// The position a plan is for, from its name: "OT with PLD MT.WAR.plan.csv" is OT. A caster's on M1 or M2 is for the
	/// Fake melee. Null when it's for any, or for one this job doesn't pick from.
	/// </summary>
	public static PartyPosition? OfPlan(string path, Job job)
	{
		var name = PositionName().Match(PlanFiles.PlanLabel(path, job)).Value.Replace(" ", string.Empty);
		name = RoleOf(job) == Role.Caster && name is "M1" or "M2" ? nameof(PartyPosition.FakeMelee) : name;
		return Enum.TryParse<PartyPosition>(name, out var position) && Array.IndexOf(Options(job), position) >= 0 ? position : null;
	}

	[GeneratedRegex("(?<![A-Za-z0-9])(MT|OT|M1|M2|R2|Fake ?Melee)(?![A-Za-z0-9])")]
	private static partial Regex PositionName();
}
