<p align="center"><img src="MitRhythm/images/icon.png" width="128" alt="MitRhythm icon"></p>

<h1 align="center">MitRhythm</h1>

<p align="center">A Dalamud plugin for FFXIV that shows when to use your mitigation and healing cooldowns in a raid, and which hits each one covers.</p>

<p align="center">
  <a href="https://github.com/BeirutaNa1na/MitRhythm/releases" title="Total downloads"><img src="https://raw.githubusercontent.com/BeirutaNa1na/MitRhythm/badges/downloads.svg" alt=""></a>
  <a href="https://github.com/BeirutaNa1na/MitRhythm/releases/latest" title="Downloads of the latest version"><img src="https://raw.githubusercontent.com/BeirutaNa1na/MitRhythm/badges/downloads-latest.svg" alt=""></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/BeirutaNa1na/MitRhythm?label=License&style=for-the-badge" alt="License"></a>
</p>

<p align="center">
  <b>Music game style</b><br>
  <img src="docs/images/lane-tank.png" height="370" alt="Music game style for an off-tank in a dark theme: Provoke is about to reach the bar, then Intervention on the co-tank">
  <img src="docs/images/lane-caster.png" height="370" alt="Music game style for a caster in R2 in a blue theme: Addle and Swiftcast, then a reminder to move out of melee before Pulse Wave">
  <img src="docs/images/lane-melee.png" height="370" alt="Music game style for a melee in M1 in a light theme: Feint, then Mantra">
</p>

<p align="center">
  <b>Simple style</b><br>
  <img src="docs/images/simple-caster.png" width="600" alt="Simple style for a caster in the Fake melee position in a pink theme: Magick Barrier and Addle, with Light of Judgment and Hyperdrive coming up">
</p>

Your plan's actions move along a lane in time with the fight, and each one reaches the bar when it's time to use it. **MitRhythm only shows and checks. It never presses anything for you, unless you're a healer and turn on [semi-auto](#semi-auto-for-healers).**

**It syncs with the boss, so it's not just a timer from the pull.** The lane follows the boss's casts and phase changes, and stays in time even if you push a phase early or late. [How syncing works](#it-syncs-with-the-boss)

[Install](#install) · [Using it](#using-it) · [Syncing](#it-syncs-with-the-boss) · [Plans from logs](#make-a-plan-from-a-log) · [Fights](#built-in-fights) · [Mit sheets](#mit-sheets) · [Commands](#commands)

## Install

1. In game, type `/xlsettings` and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, paste this link, press **+**, then save:
   ```
   https://raw.githubusercontent.com/BeirutaNa1na/MitRhythm/main/repo.json
   ```
3. Type `/xlplugins`, search for **MitRhythm** and install it.
4. Type `/mitrhythm` to open it.

It's an early version: most of the newer plans haven't been tried in a real pull yet.

## Using it

### 1. Pick a fight

<img src="docs/images/fights.png" width="700" alt="The Fights tab: a list of fights, each with the icons of the jobs that have a plan and a play button">

The **Fights** tab lists every fight with a timeline, and which jobs have a plan there. Search it, filter it by kind, expansion or your job, or sort it. Click a job to see its plan, or press play to preview it without being in the fight.

Jobs that only have Feint, Addle or the physical ranged party mitigation planned share one icon for their role.

### 2. See what covers what

<img src="docs/images/plan-sheet.png" width="700" alt="The Plan tab: the hits of a phase from top to bottom, with each action's icon at the time to use it and a bar down through the hits it covers">

The **Plan** tab shows each phase from top to bottom: the hits on the left, your actions on the right. An action's icon is at the time to use it, the bar below it is how long it lasts, and the dots are the hits it's for.

### 3. Follow the lane

In a duty that has a timeline, the lane starts by itself on the pull and [syncs with the boss](#it-syncs-with-the-boss) from there. It shows your next actions, how long each can wait, and the raidwides, tankbusters, downtime and potion windows around them.

There are two styles, and each can be vertical or horizontal:

- **Music game**: the lane with the effects, and a bar on top with a block for each planned action of the fight. A block fills when you used that action on time.
- **Simple**: just the timeline, without the effects and the bar on top.

<p>
  <img src="docs/images/simple-healer.png" width="600" alt="Simple style for an Astrologian: Neutral Sect, Horoscope and Helios Conjunction, with two Revolting Ruin III tankbusters marked in red"><br>
  <img src="docs/images/simple-melee.png" width="600" alt="Simple style for a melee in M1: Feint and Tengentsu before Pulse Wave">
</p>

**Your hotbar shows it too**: when it's time for a planned action, its button gets the same highlight the game uses for the next step of a combo. It goes away once you've used it, or when it's too late. With [semi-auto](#semi-auto-for-healers) on, only the ones you press yourself are highlighted. You can turn this off on the Lane tab.

<img src="docs/images/hotbar.png" width="277" alt="A healer's cross hotbar: one planned spell has the game's moving yellow frame around it, so it's the one to press now">

You can also change:

- **Mechanics**: words, icons, both or only a line, in any size. The Lane tab lists what each icon means, and you can leave out the ones you don't need.
- **Theme**: any of the game's own eight UI themes. The lane follows it in both styles.

### 4. Check your pull

The **Results** tab lists what was too early or too late in each pull, and which hit it missed.

| Result | What it means |
| --- | --- |
| Too early | It ran out before the last hit it's for |
| Excellent | It covered every hit it's for |
| Too late | It wasn't up in time for the first of those hits, or you didn't use it |

What counts is what an action covers, not how close you were to a moment. An icon glows from the earliest moment that still covers the last hit it's for, and any press that covers all its hits is Excellent.

Actions with no hit to cover, such as heals, go by the times in the plan, with 3 seconds of leeway before and after (you can change this).

## Semi-auto for healers

You press your GCDs, and MitRhythm presses your plan's abilities (oGCDs) at their time. It's off by default: turn on **Use planned abilities for me** on the **Semi-auto** tab, or click **Auto off** on the lane.

**It follows the plan and nothing else.** It doesn't look at anyone's HP, so when a pull goes wrong, healing is up to you.

| MitRhythm presses | You press |
| --- | --- |
| Planned mitigation and shields, such as Sacred Soil, Kerachole, Temperance or Neutral Sect | Every GCD |
| Planned healing cooldowns, such as Earthly Star, Liturgy of the Bell or Consolation | AoE heals you time by need: Whispering Dawn, Fey Blessing, Indomitability, Celestial Opposition, Lady of Crowns, Microcosmos, Physis II, Ixochole, Pepsis |
| Planned abilities that set up a GCD, such as Recitation or Zoe | Swiftcast, Emergency Tactics, and anything that isn't in the plan |

A healer's lane shows **Auto on** or **Auto off**: on the orb, or on a small button behind the bar in Simple. Click it to switch, even during a pull or with the lane locked. The **Semi-auto** tab lists who presses what with icons for the plan you're looking at, and says whether it's running.

- **Your own planned actions**, such as Macrocosmos or Adloquium, are highlighted on your hotbar when it's time.
- **When**: from an action's time in the plan, as soon as it fits between two GCDs. It never interrupts a cast.
- **If there's no room**: it waits, and goes late if it still covers a hit. Just before it's too late, it goes even if that delays your next GCD a little.
- **Aetherflow and Addersgall** (Scholar and Sage): when your plan still needs a stack, the actions that would spend it get a red cross on your hotbar, and pressing one does nothing. Press it twice to use it anyway. Planned actions at their time are never crossed out. You can turn this off on the **Semi-auto** tab.
- **If you press it first**: on time, it counts as done and isn't pressed again.
- **Tank actions** go on the tank the boss is attacking, or on whoever the plan names.
- **Ground abilities**, such as Sacred Soil and Earthly Star, go where you stand.
- **Deployment Tactics** waits for your Adloquium to land, then spreads that shield.
- **To keep an action for yourself**, click it on the **Plan** tab. That also takes it off the lane.
- Don't use it together with another plugin that presses your abilities.

It hasn't been tried in a real pull yet, so try it somewhere safe first.

## It syncs with the boss

The timeline isn't one long timer from the pull. MitRhythm watches what the boss does and moves the lane to match. **Each phase has its own clock**, which starts when the boss really gets there:

- **You push early**: the lane jumps to the next phase as soon as it starts, and drops what was left of the old one.
- **You push late**: the next phase's actions wait until that phase starts.
- **Within a phase**: the lane syncs again each time the boss starts a cast the timeline knows, disappears or comes back, so small delays don't add up.

For example, if P2 has an action at 0:20, it reaches the bar 20 seconds into P2, whether P1 took two minutes or two and a half.

What it doesn't do is replan your cooldowns. If a phase was so short that an action isn't back yet, the lane still shows it at its planned time.

## Make a plan from a log

No plan for your job, or your group does it differently? Turn a pull from FFLogs into a plan, without leaving the game:

1. Open the **FFLogs** tab. The first time, add your own free FFLogs API client: the tab has the link and explains what to fill in.
2. Paste the link of a pull and press **Read log**. Use a kill, as a wipe cuts the timeline short.
3. Choose the players to make plans for, and give the plan a name such as `Static` if you want to keep the built-in one as the default. Without a name, yours replaces the built-in plan of the same name.
4. Press **Make timeline and plans**. They're ready to preview on the **Plan** tab.

The plans have the mitigation and party heals each player used in that pull. If the fight already has a timeline, they're fitted to its phases, so a log with faster or slower phases than yours works too. If it doesn't, a new timeline is made from the log, with the boss's casts and hits, so you can add fights that aren't built in.

Treat the result as a draft: look through it, and delete what you don't want.

### Edit a plan by hand

Plans are CSV files that open in any text editor or spreadsheet. On the **Plan** tab:

- **Copy this plan to edit** puts a copy of a built-in plan in your folder, and it's used from then on. Delete it to get the built-in one back.
- **Open my folder** opens your folder for that duty.

```
# Default SCH
Phase,Start,End,Action,Target
P1,16.7,19.7,Recitation,
```

Times are seconds from the start of the phase, and actions have their English names. `Start` is when the icon reaches the bar.

## Built-in fights

Not every job has a plan in every fight yet; the Fights tab shows which ones do.

| Kind | Fights |
| --- | --- |
| Ultimate | Dancing Mad, Futures Rewritten, The Omega Protocol, Dragonsong's Reprise, The Epic of Alexander, The Weapon's Refrain, The Unending Coil of Bahamut |
| Savage | AAC Heavyweight M1 (M9S), M2 (M10S), M3 (M11S), both bosses of M4 (M12S P1 and P2) |
| Extreme | The Unmaking |
| Unreal | Shinryu's Domain |

## Positions

You only pick a position if it changes your plan:

| Role | Positions | What it changes |
| --- | --- | --- |
| Tank | MT, OT | The whole plan |
| Melee | M1, M2 | Which Feints are yours |
| Caster | R2, Fake melee | Which Addles are yours |
| Physical ranged | R1, Fake melee | When your party mitigation goes out (Dancing Mad only) |

It's shown on the lane, on the orb or on a small button in Simple. Click it to change it; this works between pulls, even with the lane locked.

If a fight has more than one plan for you, a small button next to it shows which one you're using, such as **NAUR**, **Alt P5**, or **Yours** for your own. Click it between pulls to switch to the next one. If there's only the built-in plan, there's no button.

Healers don't have one. A physical ranged job without its own plan gets Troubadour, Tactician or Shield Samba at the times of the [mit sheet](#mit-sheets), or of another ranged job's plan.

## Mit sheets

Groups in different regions use different mitigation sheets. In the Ultimates, healers and DPS can pick theirs on the **Plan** tab, or with the plan button on the lane: **LPDU**, **NAUR** or **Ikuya**. Until you pick one, your server decides: NAUR in North America, LPDU everywhere else. Your pick applies to every fight.

| Fight | LPDU | NAUR | Ikuya |
| --- | --- | --- | --- |
| Dancing Mad | Yes | Ikuya's sheet, which NAUR links | Yes |
| Futures Rewritten | Usual times | FMBG (FRU Mit But Good) | Usual times |
| The Omega Protocol | Usual times | TOP Mitty | Usual times |
| Dragonsong's Reprise | Usual times | NAUR's own | Usual times |
| The Epic of Alexander | Usual times | NAUR's own | Usual times |
| The Weapon's Refrain | Usual times | NAUR's own | Usual times |
| The Unending Coil of Bahamut | Usual times | UCoB Mitty | Usual times |

"Usual times" means there's no sheet of that name for the fight, so you get the plan MitRhythm has without one.

A sheet sets Feint, Addle, the physical ranged party mitigation, and the healers' mitigation and shields. Tank plans don't follow it, and your own plans are never replaced by a built-in sheet.

## Commands

| Command | What it does |
| --- | --- |
| `/mitrhythm` | Opens the window |
| `/mitrhythm lane` | Turns the lane on or off |
| `/mitrhythm lock` | Locks or unlocks the lane |
| `/mitrhythm stop` | Ends the preview |

## Building

`dotnet build MitRhythm.sln`, with XIVLauncher and Dalamud installed. Then add `bin/MitRhythm/Debug/MitRhythm.dll` under **Dalamud Settings > Experimental > Dev Plugin Locations**.

`python Tools/publish.py 0.1.1.0` builds a release with that version and updates `repo.json` and `dist/MitRhythm.zip`. Once pushed, a GitHub Action puts the zip in a release, which players download.
