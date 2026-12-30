# PoE2 price helper

A free desktop app for Path of Exile 2 that shows prices over the game: Ritual and Expedition rewards (F6), any item the player copies (Ctrl+C), what the stacks in the stash are worth (F6), and a price list (F7).

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.

## Safety rules

- One read of the screen per press of F6. It never watches the screen in the background.
- One read of the clipboard per copy, and only while the game is in front, so per press of Ctrl+C there. It can be turned off in Settings.
- It never presses keys or moves the mouse.
- It never reads game memory, game files or the game's log.
- It never sends requests to the trade site and needs no GGG login.

`SafetyTests` fails when our source contains a known call that breaks these rules. It is a tripwire, not a proof.

## Privacy and security

- The app has no login, password or API key, and there is none in this code.
- It asks poe.ninja for prices and GitHub for new versions. It sends nothing about the player. Settings, prices, farm runs, the list of the stash, the log and the pictures it can save stay on the PC; it has no code to send them.
- No picture from a player's PC belongs in this repository. Test windows of the Currency Exchange are drawn by `tools/draw-exchange.py`.
- Updates come only from the releases of this repository, over a secure connection, and each download is checked against its published SHA-256. Only the owner of the repository can publish one. Pull requests from others never run the release job.

## Status

| Part | State |
| --- | --- |
| Read Expedition rewards from a picture | Works on the saved test pictures |
| Read Ritual rewards from a picture | Works; covered or greyed-out icons often stay "?" |
| poe.ninja prices | Works for every league poe.ninja lists, current Hardcore by default; at most one download per category per hour |
| Real sell and buy price from the Currency Exchange window (F6) | Works on drawn windows (`tools/draw-exchange.py`), with points and commas too; tried on four real offers without them. The ratio stands in the window twice; when both readings agree it goes before any estimate from few trades |
| Which prices are shown | The same rule everywhere (Ritual, Expedition, copied items, price list, farms, stash): a sell price the player saw in the game counts for an hour, because prices can double or halve in a few hours; everything else is an estimate, shown with "~". With many trades that is today's average. With few trades, or when today jumps, it is the middle of the lowest and highest day of the week, without the days more than 1.5 times away from the others. Tried on 414 rarely traded Hardcore items: 347 get a price, typically 1.3 times off the next day, and more than twice too high for about 5 % of them. When fewer than four days agree there is no price, only "few trades". An item with fewer than five pieces traded lately is never marked as the best |
| Prices | In Exalted Orbs, from one divine on in Divine Orbs, with the Chaos value smaller beside it |
| Price of any copied item | Works on sample texts; rare and magic gear has no average price |
| Similar items for rare and magic gear | The player ticks the prefixes and suffixes that count and loosens their values; the app then opens the official trade site in the browser with that search. Tried on sample texts, not yet on the real site |
| Farm profit and route tips | The player starts a run and copies the loot (Ctrl+C); the app adds it up, per run and per hour. Tips are from guides for patch 1.0 and our own ideas, not yet tried in the game |
| Worth of the stash | F6 reads the visible part of the Currency Exchange's list "I Have", page "Owned", and the page Stash adds the parts up. Estimates count too and carry "~"; what has no sure price is listed apart and not counted. Works on a drawn window in several sizes; the 36 names and numbers of one real picture were right. GGG's API gives no PoE2 stashes, so gear and uniques are checked one by one with Ctrl+C |
| Installer, and updates that install themselves | Tried on Windows on every push (`try-installer.ps1`); not signed, so Windows warns at the first install |
| Windows app: labels, item card, panel | Test version, not yet tried in the real game |

Known gaps: the size of stacks in Ritual. The game must run in windowed fullscreen, or the labels cannot show over it.

## Run the tests

Needs the .NET 10 SDK, on Windows or Linux.

```
dotnet test -c Release
```

When a new patch brings new modifiers, remake `data/modifiers.tsv` with `tools/pack-modifiers.py`. After a change to `data/catalog`, remake the shrunk pictures: `dotnet run --project src/PriceHelper.Cli -- pack data`.

## Install and release

`tools/make-installer.sh <output folder>` works on Linux. It needs `vpk` 1.2.161 (`dotnet tool install vpk`). `updates.txt` beside the app names the place where the app looks for new versions.

To release: raise `<Version>` in `PriceHelper.App.csproj` on `main`. GitHub then tests the app on Windows, makes the installer from that code and publishes it, and installed apps find it there: once at every start, or when the player presses "Find updates".

The app is installed in `%LocalAppData%\PoE2PriceHelperApp`. Settings and prices stay in `%LocalAppData%\Poe2PriceHelper`, which no install or update touches.

## Check a picture

Prints every reward it finds with its current price. Give a Ritual screenshot of the whole screen, or an Expedition list cut out of one:

```
dotnet run -c Release --project src/PriceHelper.Cli -- "HC Conquerors of Wraeclast" data <cache folder> <picture>
```

Before other players use the app, prices must come through one small server of our own, as poe.ninja asks of desktop apps.

## Licence

MIT, see `LICENSE`. Borrowed code, data and pictures have their own terms, see `THIRD_PARTY_NOTICES.md`. Pictures and names from the game belong to Grinding Gear Games.
