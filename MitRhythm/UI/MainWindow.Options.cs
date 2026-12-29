using ECommons.ExcelServices;
using MitRhythm.Engine;

namespace MitRhythm.UI;

// The Lane, Semi-auto, Timing, Results and Theme tabs.
internal sealed partial class MainWindow
{
	private int _result;
	private bool _allResults;

	private void DrawLane()
	{
		var look = C.Look;
		using (UiSection.Begin("lane_window", "Lane"))
		{
			_ = Toggle("Show the lane", ref C.LaneOn, "In a duty with a timeline; a preview always shows it. Also: /mitrhythm lane");
			_ = Toggle("Between pulls", ref C.LaneBetweenPulls, "Off: only from the countdown to the end of the pull.");
			_ = Toggle("Lock", ref C.LaneLocked, "Locked, clicks go through it, except on your position (MT, M1 ...) and plan between pulls and on a healer's Auto button. Unlocked, drag it anywhere and pull its corner to resize. Also: /mitrhythm lock");
			Muted("Start a preview to place it or to see what these settings do.");
			var line = new Line();
			DrawPreviewButtons(line, StartPreview);
			line.End();
		}

		Gap();
		using (UiSection.Begin("lane_style", "Style"))
		{
			var style = (int)C.Style;
			if (Choice("Style", ref style, ["Music game", "Simple"], "Simple is just the timeline, without the effects and the bar on top. Each style keeps its own settings, place and size."))
			{
				C.Style = (LaneStyle)style;
				C.Save();
			}

			var direction = (int)look.Direction;
			if (Choice("Direction", ref direction, ["Vertical", "Horizontal"], "Each keeps its own place and size."))
			{
				look.Direction = (LaneDirection)direction;
				C.Save();
			}

			_ = Toggle("Reverse", ref look.Reversed, look.Direction == LaneDirection.Vertical ? "Actions rise instead of falling." : "Actions come from the left.");
		}

		Gap();
		using (UiSection.Begin("lane_mechanics", "Mechanics"))
		{
			var marks = (int)look.Marks;
			if (Choice("Show them as", ref marks, ["Words", "Icons", "Both", "Only a line"], "Beside their lines on the lane."))
			{
				look.Marks = (MarkStyle)marks;
				C.Save();
			}

			if (look.Marks != MarkStyle.None)
			{
				_ = Slider("Size", ref look.MarkSize, 0.6f, 3f, 0.1f, $"{look.MarkSize:0.0}x", "Of their words and icons.");
			}

			Gap();
			Muted("What each icon means. Untick one to leave it off the lane.");
			foreach (var m in MarkIcons.All)
			{
				var row = UiRow.Begin(m.Name, m.Meaning, UiRow.ToggleSize(), leading: (center, size) => MarkIcons.Draw(ImGui.GetWindowDrawList(), m.Kind, center, size));
				var on = !C.MarksOff.Contains(m.Kind);
				if (UiRow.Toggle($"##{m.Kind}", ref on))
				{
					_ = on ? C.MarksOff.Remove(m.Kind) : C.MarksOff.Add(m.Kind);
					C.Save();
				}

				UiRow.End(row);
			}
		}

		Gap();
		using (UiSection.Begin("lane_actions", "Actions"))
		{
			_ = Slider("Icon size", ref look.IconSize, 0.5f, 2.5f, 0.1f, $"{look.IconSize:0.0}x");
			_ = Toggle("Names", ref look.Names);
			if (look.Names || look.Who)
			{
				_ = Slider("Name size", ref look.NameSize, 0.6f, 3f, 0.1f, $"{look.NameSize:0.0}x");
			}

			_ = Toggle("Who it's for", ref look.Who, "Self, Co-tank, Low HP ...");
			_ = Toggle("Seconds on the icon", ref look.Seconds, "White: until it's time. Yellow: how long it still covers everything.");
			_ = Toggle("Waiting time", ref look.Waits, "The strip behind an action: how long it can wait and still cover everything.");
			_ = Toggle("Abilities (oGCD)", ref C.ShowOgcds, "Off: not shown, checked or counted.");
			_ = Toggle("Spells and weaponskills (GCD)", ref C.ShowGcds, "Off: not shown, checked or counted.");
			Muted("To leave out a single action, click it on the Plan tab.");
		}

		Gap();
		using (UiSection.Begin("lane_hotbar", "Hotbar"))
		{
			_ = Toggle("Highlight what to press", ref C.Highlight, "The game's combo highlight, on the buttons of planned actions when it's their time. With semi-auto on, only on the ones you press.");
		}

		Gap();
		using (UiSection.Begin("lane_look", "Track"))
		{
			_ = Slider("Look ahead", ref look.LookAhead, 3f, 30f, 0.5f, $"{look.LookAhead:0.0}s", "How early an action appears.");
			_ = Slider("Track width", ref look.Width, 0.2f, 1f, 0.05f, $"{look.Width * 100f:0}%", "Of the window; the rest is room for names.");
			_ = Slider("Background", ref look.Opacity, 0f, 1f, 0.05f, $"{look.Opacity * 100f:0}%", "0% is see-through.");
			_ = Slider("Background of names", ref look.NameBack, 0f, 1f, 0.05f, $"{look.NameBack * 100f:0}%", "Of mechanics and actions, so they read over anything.");
			_ = Toggle("Your position, or Auto for healers", ref look.Position, "On the orb, or on a button behind the bar. Click it to change: the position between pulls, Auto at any time.");
			_ = Toggle("Plan in use", ref look.Plan, "Which plan or mit sheet the lane follows, on a small button next to that, where a fight has more than one for you. Click it between pulls for the next one.");
			if (C.Style == LaneStyle.Music)
			{
				_ = Slider("Perspective", ref look.Perspective, 0f, 1f, 0.05f, $"{look.Perspective * 100f:0}%", "0% is a flat lane.");
				_ = Toggle("Stage lights", ref look.StageLights);
				_ = Toggle("Orb", ref look.Orb);
				_ = Toggle("Beat lines", ref look.BeatLines, "One every 2.5 seconds, about a GCD.");
				_ = Toggle("Effect when used", ref look.Effects);
			}
		}

		Gap();
		using (UiSection.Begin("lane_going", "How it's going"))
		{
			_ = Toggle("Bar", ref look.Bar, "A block for every planned action of the fight, filled when it's used on time.");
			_ = Toggle("Count", ref look.Count, "The same as a number: 18/170.");
			_ = Toggle("Phase and time", ref look.Clock);
			_ = Toggle("Result of each action", ref look.Verdicts, "Too early, Excellent or Too late, as you use it.");
		}

		Gap();
		using (UiSection.Begin("lane_colours", "Colours"))
		{
			Muted("They follow the theme unless you pick your own.");
			Color("Abilities", ref C.AbilityColor, Theme.Lane.Ability);
			Color("Spells and weaponskills", ref C.SpellColor, Theme.Lane.Spell);
			Color("For someone else", ref C.OtherColor, Theme.Lane.Other);
			Color("Edges", ref C.EdgeColor, Theme.Lane.Edge);
		}
	}

	private void DrawSemiAuto()
	{
		using (UiSection.Begin("semi_auto", "Semi-auto for healers"))
		{
			Muted("MitRhythm can press your plan's abilities (oGCDs) for you while you press your GCDs. It only follows the plan: it doesn't look at " +
				"anyone's HP, so when the pull goes wrong, healing is up to you.");
			Gap();
			_ = Toggle("Use planned abilities for me", ref C.SemiAuto, "Off: MitRhythm only shows the plan and never presses anything.");
			UiText.Draw(SemiAuto.Status(), wrap: true);
			_ = Toggle("Keep Aetherflow and Addersgall for the plan", ref C.KeepStacks,
				"Scholar and Sage, with semi-auto on. A red cross on the hotbar: the plan needs that stack, so the press is skipped. Press twice to use it anyway.");
		}

		Gap();
		using (UiSection.Begin("semi_who", "Who presses what"))
		{
			DrawSemiAutoOwners();
		}

		Gap();
		using (UiSection.Begin("semi_how", "How it works"))
		{
			UiText.Bullet("The lane shows Auto on or Auto off: on the orb, or on a small button behind the bar in Simple. Click it to switch, during a pull too.");
			UiText.Bullet("Your own planned actions, such as Macrocosmos or Adloquium, are highlighted on your hotbar when it's time (Lane tab, Hotbar).");
			UiText.Bullet("When: from an action's time in the plan, as soon as it fits between two GCDs. It never interrupts a cast.");
			UiText.Bullet("If there's no room: it waits, and goes late if it still covers a hit. Just before it's too late, it goes even if that delays your next GCD a little.");
			UiText.Bullet("If you press it first: on time, it counts as done and isn't pressed again. You can always press anything yourself; a crossed-out action takes two presses.");
			UiText.Bullet("Single target: a tank action goes on the tank the boss is attacking, or on whoever the plan names.");
			UiText.Bullet("Ground abilities go where you stand, so stand where the party needs them.");
			if (_job == Job.SCH)
			{
				UiText.Bullet("Deployment Tactics waits for your Adloquium to land, then spreads that shield. Without the Adloquium, it isn't used.");
			}

			if (_job == Job.AST)
			{
				UiText.Bullet("Horoscope: only the first press. The heal afterwards is yours.");
			}

			UiText.Bullet("It stops when you die, when the fight ends and during a preview. It doesn't press anything before the pull.");
			UiText.Bullet("To keep an action for yourself, click it on the Plan tab. That also takes it off the lane.");
			UiText.Bullet("Don't use it together with another plugin that presses your abilities.");
		}
	}

	// The actions of the plan in use, or of the one picked on the Plan tab, by who presses them.
	private void DrawSemiAutoOwners()
	{
		var plan = FightClock.Plan is { } live && !FightClock.Preview && SemiAuto.Supports(live.Job) ? live
			: SemiAuto.Supports(_job) && Picked() != null ? Shown() : null;
		if (plan == null || !plan.Rows.Exists(static r => r.Info != null))
		{
			Muted("Pick a fight and a healer on the Fights tab to see it for that plan.");
			return;
		}

		Muted($"{plan.Job} in {PlanFiles.Folders().Find(f => f.Path == plan.Folder)?.Name ?? "this fight"}. Point at an icon for its name.");
		Strip("MitRhythm presses", static r => PressCheck.Active(r) && SemiAuto.WhyYours(r) == null);
		Strip("You press", static r => PressCheck.Active(r) && SemiAuto.WhyYours(r) != null);
		Strip("Left out, so not pressed", static r => !PressCheck.Active(r));
		Muted("Anything that isn't in the plan is yours too.");

		// Once per action, wrapping.
		void Strip(string title, Predicate<PlanRow> which)
		{
			var rows = plan.Rows.FindAll(r => r.Info != null && which(r));
			if (rows.Count == 0)
			{
				return;
			}

			Gap();
			UiWidgets.SectionLabel(title);
			var size = 40f * Scale;
			var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
			var first = true;
			foreach (var group in rows.GroupBy(static r => r.Info!.Id))
			{
				if (!first && ImGui.GetItemRectMax().X + Ui.Space1 + size <= right)
				{
					ImGui.SameLine(0f, Ui.Space1);
				}

				first = false;
				var row = group.First();
				var why = SemiAuto.WhyYours(row) is { } reason ? $"\n{reason}" : string.Empty;
				_ = UiActionIcon.Draw($"##{title}{group.Key}", Icons.Get(row.Icon), size, tooltip: $"{row.Action}, {group.Count()}x in this plan{why}");
			}
		}
	}

	private void StartPreview()
	{
		if (Picked() != null && Shown() is { Phases.Count: > 0 } plan)
		{
			ShowPreview(plan, plan.Phases.Contains(_phase) ? _phase : plan.Phases[0], LeadIn, true);
		}
	}

	private static void DrawTiming()
	{
		using (UiSection.Begin("timing_how", "What counts as on time"))
		{
			Muted("An action reaches the bar at its time in the plan. What matters is what it covers:");
			Gap();
			void Line(Verdict verdict, string text) => UiText.Bullet($"{PressCheck.Name(verdict)}: {text}", dot: LaneWindow.ColorOf(verdict));
			Line(Verdict.Early, "it's gone before the last hit it's for.");
			Line(Verdict.Excellent, "it covers every hit it's for.");
			Line(Verdict.Late, "it isn't up in time for the first of those hits, or it wasn't used.");
			Gap();
			Muted("On the lane, an action glows as soon as using it would cover everything. This allows for the second or so an effect " +
				"takes to go up and a hit to land. A cast covers from when it goes off, and a shield until a hit uses it up.");
			Muted("The Plan tab shows which hits each action is for.");
			Muted("Not counted: actions only some pulls need, and ones whose time came while you were dead.");
		}

		Gap();
		using (UiSection.Begin("timing_leeway", "Actions with no hit to cover"))
		{
			_ = Slider("Leeway", ref C.Leeway, 0f, 10f, 0.5f, $"{C.Leeway:0.0}s", "Heals and the like go by the plan's own times, and this much before and after them.");
		}

		Gap();
		using (UiSection.Begin("timing_sound", "Sounds and chat"))
		{
			Muted("The game's <se.1> to <se.16>. Only you hear them.");
			SoundRow("When it's time to use one", ref C.UseSound);
			SoundRow("Too early or too late", ref C.MissedSound);
			_ = Toggle("Summary in chat after a pull", ref C.ChatSummary, "Only you see it.");
		}
	}

	private static readonly string[] SoundNames = ["None", .. Enumerable.Range(1, 16).Select(static i => $"<se.{i}>")];

	private static void SoundRow(string label, ref int sound)
	{
		var index = Math.Clamp(sound, 0, 16);
		if (Pick(label, ref index, SoundNames))
		{
			sound = index;
			C.Save();
			Sounds.Play(sound);
		}
	}

	private void DrawResults()
	{
		var pulls = PullHistory.Pulls;
		if (pulls.Count == 0)
		{
			_ = UiWidgets.EmptyState("##no_results", "No pulls yet", "Do a pull in a duty with a plan. Previews don't count.", FontAwesomeIcon.Music);
			return;
		}

		_result = Math.Clamp(_result, 0, pulls.Count - 1);
		using (UiSection.Begin("result", "Pull"))
		{
			_ = Pick("Pull", ref _result, pulls.ConvertAll(static p => $"{p.At:d MMM HH:mm}  {p.Duty}  {p.Job}  {p.LastPhase}"), "The last 50 are kept.");
			var pull = pulls[_result];
			Gap();
			UiText.Draw(pull.Summary(), UiTextStyle.Title);
			Muted($"{(int)pull.Seconds / 60}:{(int)pull.Seconds % 60:00}, up to {pull.LastPhase}. Plan {pull.Plan}, {pull.Planned} actions in the whole fight.");
			foreach (var v in (ReadOnlySpan<Verdict>)[Verdict.Excellent, Verdict.Early, Verdict.Late])
			{
				if (pull.Count(v) is > 0 and var n)
				{
					UiText.Bullet($"{PressCheck.Name(v)}: {n}", dot: LaneWindow.ColorOf(v));
				}
			}

			Gap();
			var row = UiRow.Begin("Show the ones on time too", null, UiRow.ToggleSize());
			_ = UiRow.Toggle("##all", ref _allResults);
			UiRow.End(row);
			if (UiWidgets.Button("##clear_results", "Delete all results", UiButtonStyle.Danger, FontAwesomeIcon.Trash,
				tooltip: "Hold Ctrl and click.") && ImGui.GetIO().KeyCtrl)
			{
				PullHistory.Clear();
				return;
			}
		}

		var phase = string.Empty;
		foreach (var r in pulls[_result].Rows)
		{
			if (r.Verdict == Verdict.Skipped || (r.Verdict == Verdict.Excellent && !_allResults))
			{
				continue;
			}

			if (r.Phase != phase)
			{
				phase = r.Phase;
				Gap();
				UiWidgets.SectionLabel(phase);
			}

			var name = PressCheck.Name(r.Verdict);
			var row = UiRow.Begin(r.Action, string.Join(", ", new[] { PlanSheet.Clock(r.Start), r.About }.Where(static t => t.Length > 0)), ImGui.CalcTextSize(name),
				leadingTexture: Icons.Get(r.Icon));

			// On a dark tag, as these colours are made for the lane.
			var pad = new Vector2(6f, 2f) * Scale;
			var dl = ImGui.GetWindowDrawList();
			dl.AddRectFilled(row.ControlPosition - pad, row.ControlPosition + ImGui.CalcTextSize(name) + pad, Ui.U32(new Vector4(0.12f, 0.1f, 0.16f, 0.9f)),
				4f * Scale);
			dl.AddText(row.ControlPosition, Ui.U32(LaneWindow.ColorOf(r.Verdict)), name);
			UiRow.End(row);
		}
	}

	private static void DrawTheme()
	{
		using (UiSection.Begin("theme", "Theme"))
		{
			Muted("The game's own UI themes. This changes MitRhythm's window and lane, not the game.");
			Gap();
			for (var i = 0; i < Theme.Names.Length; i++)
			{
				if (i % 2 == 1)
				{
					ImGui.SameLine(0f, Ui.Space2);
				}

				var width = (ImGui.GetContentRegionAvail().X - (i % 2 == 0 ? Ui.Space2 : 0f)) * (i % 2 == 0 ? 0.5f : 1f);
				if (ThemeTile((GameTheme)i, Theme.Names[i], width))
				{
					C.Theme = (GameTheme)i;
					C.Save();
				}
			}
		}
	}

	// A piece of a window in the theme's colours, with its name.
	private static bool ThemeTile(GameTheme theme, string name, float width)
	{
		var s = Theme.Of(theme);
		var height = 58f * Scale;
		var clicked = ImGui.InvisibleButton($"##theme_{name}", new Vector2(width, height));
		var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
		var dl = ImGui.GetWindowDrawList();
		var selected = C.Theme == theme;
		var round = 6f * Scale;
		dl.AddRectFilled(min, max, Ui.U32(s.Surface), round);
		dl.AddRectFilled(min, new Vector2(max.X, min.Y + (height * 0.45f)), Ui.U32(s.SurfaceBright), round, ImDrawFlags.RoundCornersTop);
		dl.AddText(min + new Vector2(10f * Scale, (height * 0.225f) - (ImGui.GetTextLineHeight() * 0.5f)), Ui.U32(s.OnSurface), name);
		var bar = new Vector2(min.X + (10f * Scale), min.Y + (height * 0.68f));
		dl.AddRectFilled(bar, bar + new Vector2(width * 0.4f, 8f * Scale), Ui.U32(s.Primary), 4f * Scale);
		dl.AddRectFilled(bar + new Vector2(width * 0.45f, 0f), bar + new Vector2(width * 0.7f, 8f * Scale), Ui.U32(s.Outline), 4f * Scale);
		dl.AddRect(min, max, selected ? Ui.U32(Ui.Scheme.Primary) : Ui.U32(s.Outline, 0.8f), round, ImDrawFlags.None, (selected ? 3f : 1f) * Scale);
		if (selected)
		{
			UiDraw.IconCentered(dl, FontAwesomeIcon.Check, new Vector2(max.X - (30f * Scale), min.Y), new Vector2(max.X, min.Y + (height * 0.45f)), s.OnSurface);
		}

		if (ImGui.IsItemHovered())
		{
			ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
		}

		return clicked;
	}
}
