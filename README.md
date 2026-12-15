# Poe2leveling

A Windows overlay that guides you through the **Path of Exile 2 campaign (Acts 1 to 6)**, step by step: where to go, what to do, which permanent buffs to grab, how much to kill for XP, which gems to equip and what to look for at vendors.

Available in **English** and **French** (☰ menu → Language).

## Installation

1. Download **`PoE2Guide-Setup.exe`** from the latest [Release](https://github.com/Gaefourn/Poe2leveling/releases/latest) and run it (no admin rights needed).
   The installer is not signed, so Windows SmartScreen may show "Windows protected your PC": click **More info** → **Run anyway**.
2. The app installs to `%LOCALAPPDATA%\Programs\PoE2Guide`, with a Start menu shortcut (and a desktop shortcut if you tick the box).
3. Updates: ☰ menu → **Update the app**. Uninstall: Windows Settings → Apps.

## Terms of Service

The app only does what GGG allows for third-party tools:

- It **reads `Client.txt`** (the game's log file) to follow your zones and your level. Read-only.
- It **never sends input** to the game, never reads the game's memory, never modifies any game file.
- Vendor regexes are **copied to your clipboard**: you paste them yourself (Ctrl+V) in the vendor search.
- Its only network access is GitHub, and only when you click **Update the app**.

## How to use it

### First launch

1. Start the app, then start Path of Exile 2. The overlay only shows up while the game is running and in front (☰ → Overlay to change that). To show it while the game is closed, double-click the PoE2 Guide icon next to the clock.
2. **Unlock** the overlay with the 🔓 button (top left), drag it where you want it and resize it from its edges / bottom-right corner. Click 🔒 again to lock it: when locked, clicks go through the overlay to the game (except on the top bar).
3. Open the **☰ menu** (top right) and set up your character:
   - **Weapon**: with a build file, the weapon type comes from the build's main weapon (weapon set 1). Without one, pick it here → weapon base reminders at the right level and the weapons vendor regex.
   - **Defence**: Energy Shield, Evasion or Armour → the armour vendor regex (without a build file).
   - **Build**: pick a `.build` file from the in-game Build Planner (`Documents\My Games\Path of Exile 2\BuildPlanner`). See [Build files](#build-files) below.
4. Play. Everything is mouse-driven: there are no keyboard shortcuts.

### Automatic tracking

The app finds `Client.txt` by itself (Steam and standalone installs). Then, every time you change zone:

- the guide **moves to the matching step** (and goes back if you revisit an earlier zone);
- your **real level** is used for the XP advice;
- the **timer** runs (▶ to play / pause; it pauses when the game closes and resumes on the next campaign zone) and your times are saved zone by zone (☰ → Times). A visit under 20 seconds outside towns and hideouts never counts as a best time.

If `Client.txt` is not found: ☰ → Client.txt → Choose Client.txt…. You can always move between steps by hand with ◀ ▶, or jump to any step from ☰ → Campaign.

### The overlay blocks

The overlay has two tabs, switched with the **BUILD / GUIDE** button in the top bar. It goes back to the campaign tab by itself on every zone change.

**Campaign tab** (where to go, what to do):

| Block | What it shows |
|---|---|
| **Top bar** | Act and step, BUILD tab, ★ / 🎯 vendor regexes with a build file, ⚔ / 🛡 without (in town: click, then Ctrl+V in the vendor's search box), timer, ◀ ▶ previous / next step, ▲ fold the overlay, ☰ menu |
| **Notification** | One orange line when the BUILD tab has something worth a look: a **weapon upgrade** from the build at your level (★ = highlighted by the guide), new gems. The BUILD button turns orange too ("BUILD !") |
| **EXP** | **CLEAR** (kill everything worth it), **PATH** (only what is on your way) or **RUSH** (run to the exit), based on the guide and your real level. When you are 1+ level behind, an **XP catch-up** line suggests the best zone to farm (here, or a good XP zone you already have the Waypoint for) |
| **EXIT** | Where to go next, plus optional side zones (★) |
| **OBJECTIVES** | What to do in the zone. Permanent buffs (Passive Points, Resistances, Spirit…) are marked as mandatory; optional rewards are marked ★; build tips for this zone and the Ascendancy to pick are marked ♦ |
| **Weapon** | Your current weapon base and the next one to look for |

**Build tab** (from your `.build` file):

| Block | What it shows |
|---|---|
| **Build** | Build name, Ascendancy, next passive (maxroll files) |
| **GEAR TO AIM AT** | The guide's gear for your level with its main stats: targets, not what you will find at league start. ★ (orange) = base highlighted by the guide author; ✦ = new |
| **VENDOR** | ★ the build's exact bases and 🎯 build regex (⚔ weapons / 🛡 armour without a build file): click a line to copy it |
| **GEMS** | Every gem / support of the build at your level; ✦ = new |

Opening the BUILD tab marks what you saw as seen, so the notification goes away. The overlay grows automatically when there is more to show and goes back to your size afterwards.

### Build files

The app reads (read-only) the `.build` files that build guides export for the in-game Build Planner (mobalytics, maxroll…). It uses whatever the file contains:

- **Gems** (`skills`): GEMS block of the BUILD tab.
- **Gear** (`inventory_slots`): GEAR TO AIM AT block of the BUILD tab (★ for highlighted bases), ★ regex of the guide's exact bases at your level.
- **🎯 Build regex**: with a build file, a single regex replaces the generic ⚔ / 🛡 ones (Weapon / Defence settings, which are only used without a build file). It covers the build's weapon types (taken from the file's weapons at your level, otherwise the closest level in the file or in the other files of the same series: a Talisman build looks for Talismans from level 1) plus helmets, body armours, gloves, boots, belts, amulets and rings.
- **Build profile**: from the gems active at your level (gem tags from [Path of Building PoE2](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2), plus the 1.0 Duelist / Shadow skills from [poe2db](https://poe2db.tw/), stored in `gems.tsv`) and the passives taken, the app works out whether the build uses attacks, spells or minions, its damage types and its defences (ES / Evasion / Armour). The 🎯 regex and the GEAR TO AIM AT stats keep only what serves that profile: the guides' example items often carry unrelated mods. The regex always looks for life, resistances, movement speed and the build's defence (only the "+# to" / "increased" mods, not the defence line every Evasion / ES base has). For attack builds it also looks for flat damage of any type (physical, fire, cold, lightning, plus chaos for chaos builds: on the weapon, and "to Attacks" on gloves, rings and amulet), critical hit for crit builds, attack speed and + level of melee / projectile skills. For spell builds it looks for + level of spell skills, cast speed and spell / element damage.
- **Passive order** (maxroll files): "Next passive" line at the top of the BUILD tab (point count = level - 1 + quest Passive Points collected).
- **Description** (maxroll files): tips that name a zone show up in OBJECTIVES when you are there (♦ Build).
- **Ascendancy**: reminder at the Ascendancy steps.
- **Series per act**: files named `Act 1 - X`, `Act 2 - X`, `Act 4+ - X`… from the same guide are switched automatically when you change act (☰ → Character → Build to turn it off).
- ☰ → Character → Build → **Build notes** shows everything (tips, gear per level, gem notes), and **Open the build guide** opens the guide's link in your browser.

### Menu ☰

- **Campaign**: jump to any step, start a new run, cheat sheets (XP / levels, weapon crafting).
- **Character**: weapon, defence, build.
- **Overlay**: lock, visible blocks, auto-hide when the game is closed or not in front, opacity, language.
- **Client.txt**: zone tracking, tracked character, times history.
- **Application**: reload the guide, open the app folder, update, quit.

## Credits

- XP advice based on GuyThatDies' [How To: Campaign EXP](https://mobalytics.gg/poe-2/profile/guythatdies/guides/how-to-campaign-exp).
- Route inspired by GuyThatDies' [How To Complete Act 1](https://mobalytics.gg/poe-2/guides/act-1-guide-guythatdies) and [How To Complete Act 2](https://mobalytics.gg/poe-2/guides/guythatdies-how-to-complete-act-2).
- Route and rewards cross-checked with Maxroll's campaign guide and poe2db.
- Acts 5 and 6 route and rewards from ConquestCapped's [Act 5](https://conquestcapped.com/guides/fr/path-of-exile-2/act-5/) and [Act 6](https://conquestcapped.com/guides/fr/path-of-exile-2/act-6/) walkthroughs.
- Weapon bases (incl. Daggers, Swords and Traps for 1.0) and Duelist / Shadow skill data from [poe2db](https://poe2db.tw/).

## Development

- `build.ps1`: compiles `dist\PoE2Guide.exe` with the .NET Framework 4 `csc.exe` shipped with Windows.
- `release.ps1 1.0.1 "notes"`: bumps the version, builds the exe and the installer (Inno Setup 6, `installer\PoE2Guide.iss`), commits, tags, pushes and creates the GitHub Release.
- Guide data: `src\guide.json` (French) and `src\guide.en.json` (English).
