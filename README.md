# Poe2leveling

A Windows overlay that guides you through the **Path of Exile 2 campaign (Acts 1 to 4)**, step by step: where to go, what to do, which permanent buffs to grab, how much to kill for XP, which gems to equip and what to look for at vendors.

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
   - **Weapon**: your weapon type → weapon base reminders at the right level and the weapons vendor regex.
   - **Defence**: Energy Shield, Evasion or Armour → the armour vendor regex.
   - **Build (gems)**: pick a `.build` file from the in-game Build Planner (`Documents\My Games\Path of Exile 2\BuildPlanner`) → the GEMS block shows which gems to equip at your level.
4. Play. Everything is mouse-driven: there are no keyboard shortcuts.

### Automatic tracking

The app finds `Client.txt` by itself (Steam and standalone installs). Then, every time you change zone:

- the guide **moves to the matching step** (and goes back if you revisit an earlier zone);
- your **real level** is used for the XP advice;
- the **timer** runs (▶ to play / pause; it pauses when the game closes and resumes on the next campaign zone) and your times are saved zone by zone (☰ → Times).

If `Client.txt` is not found: ☰ → Client.txt → Choose Client.txt…. You can always move between steps by hand with ◀ ▶, or jump to any step from ☰ → Campaign.

### The overlay blocks

| Block | What it shows |
|---|---|
| **Top bar** | Act and step, 💎 gems, 🛡 / ⚔ vendor regexes (in town), timer, ◀ ▶ previous / next step, ▲ fold the overlay, ☰ menu |
| **EXP** | **CLEAR** (kill everything worth it), **PATH** (only what is on your way) or **RUSH** (run to the exit), based on the guide and your real level. When you are 1+ level behind, an **XP catch-up** line suggests the best zone to farm (here, or a good XP zone you already have the Waypoint for) |
| **EXIT** | Where to go next, plus optional side zones (★) |
| **OBJECTIVES** | What to do in the zone. Permanent buffs (Passive Points, Resistances, Spirit…) are marked as mandatory; optional rewards are marked ★ |
| **VENDOR** (in town) | Search regexes for the weapons (⚔) and armour (🛡) vendors. Click ⚔ / 🛡 in the top bar (or the line itself when unlocked), then Ctrl+V in the vendor's search box |
| **GEMS** | New gems / supports to equip at your level, from your `.build` file. 💎 shows the whole build |
| **Weapon** | Your current weapon base and the next one to look for |

The overlay grows automatically when there is more to show (e.g. vendor regexes in town) and goes back to your size afterwards.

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

## Development

- `build.ps1`: compiles `dist\PoE2Guide.exe` with the .NET Framework 4 `csc.exe` shipped with Windows.
- `release.ps1 1.0.1 "notes"`: bumps the version, builds the exe and the installer (Inno Setup 6, `installer\PoE2Guide.iss`), commits, tags, pushes and creates the GitHub Release.
- Guide data: `src\guide.json` (French) and `src\guide.en.json` (English).
