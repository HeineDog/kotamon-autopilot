# Kotamon Autopilot

**English** | [Italiano](README.it.md)

An unofficial mod for **KOTAMON** (Steam, single-player) that automates trash collecting and card management. It started as a way to get the achievement for collecting 1,000 of every type of trash.

## Controls

| Key | Function |
|---|---|
| F4 | Sell the spare copies of the cards whose Foil you own. Press it twice: the first time it only shows how many cards and how much money. It always keeps one Foil, and never sells limited cards, cards without a Foil or, with a card marked, the cards as rare as it. Sales can't be undone |
| F5 | Show / hide the list of controls |
| F6 | Open the card packs you have, then spend all your money on more and open those too (press twice) |
| F7 | Collect the trash around you |
| F8 | Autopilot |
| F9 | Mark the spot in the garage where rare items are dropped. With a card opened in the album: show how many packs until the next copy and its Foil, and how rare the card is on average. While a card is marked the numbers stay on screen and follow every change, F10 stops as soon as a cleaned card brings it closer, and F11 works out in advance which upgrades bring it closest and leaves the others out; it then suggests which duplicates to sell to bring it even closer, by name and place in the album, without selling anything. F9 again removes the mark |
| F10 | Clean and piece together cards, for free |
| F11 | Upgrade cards (3 identical copies become 1 better one) |

On-screen text follows the language set in the game (17 languages). The translations were not reviewed by native speakers, so corrections are welcome.

## What the autopilot does

1. Collects trash, giving priority to nearby types still below 1,000.
2. When the bag is full, throws it into the compactor from the spot with the best bonus.
3. Drinks a beer when energy runs out, and restocks when there are none left.
4. Once the trash is gone, picks up cards and carries rare items, card packs included, to the garage.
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

After the first start, in `BepInEx\config\heinedog.kotamon.autopilot.cfg`:

| Setting | Default | Meaning |
|---|---|---|
| `Radius` | 4 | Collecting distance, in metres |
| `Target` | 1000 | Items per type needed for the achievement |
| `MoneyReserve` | 0 | Money not to spend on beer and packs |
| `ThrowBags` | true | Throw bags instead of handing them in |
| `ShowControls` | true | Show the list of controls |
| `CommandFile` | false | Also take commands from a file |
| `Garage` | empty | Spot marked with F9 |

## Commands from a file

With `CommandFile = true`, the mod can be driven by a script while the game runs in the background:

```powershell
.\tools\send-command.ps1 clean, upgrade, 'autopilot on'
```

Commands run one after the other: `clean` (like F10), `upgrade` (F11), `packs` (F6), `sell` (F4, without asking), `sell value` (what it would sell, without selling), `forecast` (again for the card marked with F9, without opening packs), `autopilot on`, `autopilot off` (F8) and `stop`, which drops the queue and stops everything. A save must be loaded. They are read from `BepInEx\autopilot-commands.txt` on your PC, and results are written to `BepInEx\LogOutput.log`; nothing is opened to the network.

## Project layout

- `src/Plugin.cs`: entry point and settings
- `src/Collector.cs`: keys and main loop; its header lists what each of the other `Collector.*.cs` files does
- `src/Texts.cs`, `src/Translations.cs`: translation of the on-screen texts, and the translations themselves
- `src/Hotkey.cs`, `src/GlobalUsings.cs`: keyboard keys, and the namespaces shared by all files
- `tools/check-calls`: checks that the mod doesn't call functions missing from the game
- `tools/check-texts`: checks that every language has all the texts
- `tools/find-game.ps1`, `tools/send-command.ps1`: find the game and send commands to the mod
- `build.ps1`: copies the libraries from the game, then builds, checks and installs

The game's libraries are not included: the script copies them from your installation into `lib/`, which Git ignores.

Tested with KOTAMON on Unity 6000.4.1f1. A game update may break the mod: usually it is enough to start the game once and build again.

## License

[MIT](LICENSE). Unofficial project, not affiliated with KotaMota Games or Polnoch. KOTAMON and its contents belong to their respective owners.
