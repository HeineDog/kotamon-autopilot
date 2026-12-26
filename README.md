# Kotamon Autopilot

**English** | [Italiano](README.it.md)

An unofficial mod for **KOTAMON** (Steam, single-player) that automates trash collecting and card management. It started as a way to get the achievement for collecting 1,000 of every type of trash.

## Controls

| Key | Function |
|---|---|
| F6 | Show / hide the list of controls |
| F7 | Collect the trash around you |
| F8 | Autopilot |
| F9 | Mark the spot in the garage where rare items are dropped |
| F10 | Clean and piece together cards, for free |
| F11 | Upgrade cards (3 identical copies become 1 better one) |

On-screen text follows the language set in the game (17 languages). The translations were not reviewed by native speakers, so corrections are welcome.

## What the autopilot does

1. Collects trash, giving priority to nearby types still below 1,000.
2. When the bag is full, throws it into the compactor from the spot with the best bonus.
3. Drinks a beer when energy runs out, and restocks when there are none left.
4. Once the trash is gone, picks up cards and carries rare items to the garage.
5. Opens a new pile and, when all of them are done, restarts them.

## What is not "legit"

The mod uses the game's own functions, and achievements unlock because you really reach the amounts. Still, some things are shortcuts:

- **The autopilot teleports** instead of walking.
- **Thrown bags are guided:** their course is corrected in flight. If a throw fails, the bag is moved above the compactor and still gets the bonus.
- **Cleaning cards with F10 is free**, while the game's automatic buttons cost money.
- **Beer is bought in bulk**, at the normal price but without using the vending machine.

## About piles

Opening a pile deletes whatever is left in the old one, so the autopilot won't do it while it can see cards or rare items on the ground.

## Installation

There is no ready-made download yet: you build the mod from your own copy of the game. You need Windows and the [.NET SDK 10](https://dotnet.microsoft.com/download).

1. **Back up your saves**, in `%USERPROFILE%\AppData\LocalLow\KotaMota Games\Kotamon`. Steam Cloud syncs broken saves too, so it is not a backup.
2. Extract [BepInEx 6 IL2CPP x64](https://builds.bepinex.dev/projects/bepinex_be), build 794 or later, into the game folder.
3. Start the game once and close it: BepInEx generates the libraries the mod needs.
4. With the game closed, run this from the project folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Install
```

If the script can't find the game, add `-GameDir "path to the game folder"`.

To remove the mod, delete `BepInEx\plugins\KotamonAutopilot.dll`.

## Settings

After the first start, in `BepInEx\config\locale.kotamon.raccolta.cfg`. The names are in Italian, from the first versions, so that existing settings keep working.

| Setting | Default | Meaning |
|---|---|---|
| `Raggio` | 4 | Collecting distance, in metres |
| `Obiettivo` | 1000 | Items per type needed for the achievement |
| `RiservaSoldi` | 0 | Money not to spend on beer |
| `LanciaSacchi` | true | Throw bags instead of handing them in |
| `MostraComandi` | true | Show the list of controls |
| `Garage` | empty | Spot marked with F9 |

## Project layout

- `src/Autopilot.cs`: the mod
- `src/Texts.cs`: translations
- `tools/check-calls`: checks that the mod doesn't call functions missing from the game
- `tools/check-texts`: checks that every language has all the texts
- `build.ps1`: copies the libraries from the game, then builds, checks and installs

The game's libraries are not included: the script copies them from your installation into `lib/`, which Git ignores.

Tested with KOTAMON on Unity 6000.4.1f1. A game update may break the mod: usually it is enough to start the game once and build again.

## License

[MIT](LICENSE). Unofficial project, not affiliated with KotaMota Games or Polnoch. KOTAMON and its contents belong to their respective owners.
