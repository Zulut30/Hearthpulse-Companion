<div align="center">

**English** | [Русский](README.ru.md)

<img src="installer/assets/icons/hearthpulse-128.png" width="96" alt="Hearthpulse logo">

# Hearthpulse — Hearthstone Deck Tracker & Overlay

**A Hearthstone deck tracker and in-game overlay with a mulligan guide, Battlegrounds combat odds, meta tiers for your rank and your own game history.**

[![Latest release](https://img.shields.io/github/v/release/Zulut30/Hearthpulse-Companion?label=release&color=d4a24c)](https://github.com/Zulut30/Hearthpulse-Companion/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Zulut30/Hearthpulse-Companion/total?color=d4a24c)](https://github.com/Zulut30/Hearthpulse-Companion/releases)
[![CI](https://github.com/Zulut30/Hearthpulse-Companion/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Zulut30/Hearthpulse-Companion/actions/workflows/ci.yml)
[![License: proprietary](https://img.shields.io/badge/license-proprietary-555)](LICENSE)
[![Platforms](https://img.shields.io/badge/platforms-Windows%20%7C%20macOS%20%7C%20Linux-8a6a3c)](#install)
[![.NET 10](https://img.shields.io/badge/.NET-10-512bd4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
![Status: beta](https://img.shields.io/badge/status-beta-orange)

[Website](https://hearthpulse.net) · [Download](https://github.com/Zulut30/Hearthpulse-Companion/releases/latest) · [Release notes](installer/RELEASE_NOTES.md) · [Report a bug](https://github.com/Zulut30/Hearthpulse-Companion/issues)

</div>

Hearthpulse reads the Hearthstone log while you play and shows your deck, mulligan advice, Battlegrounds combat
odds and game counters right over the game. After the game it keeps the match in your history as a turn-by-turn
replay. It runs on Windows, macOS and Linux, in English and Russian.

## Features

- 🎯 **In-game overlay.** Deck tracker, mulligan advice, card pool for Discover and random effects, counters, the
  opponent's Secrets and Battlegrounds combat odds. Unlock the panels to move them with the mouse during a game.
- 📊 **Your own stats.** Win rate, rank and matchups of your decks for Standard and Wild, by period. The community
  tier lists are on [hearthpulse.net](https://hearthpulse.net). The mulligan guide matches your exact decklist.
- 🍺 **Battlegrounds.** Hero and trinket picks rated by MMR on the overlay, win/tie/loss odds with damage ranges, a
  lobby table with your fight results, the Duos partner's board, your own hero stats for Solo and Duos.
- 💎 **Collection and dust.** See which cards each of your decks is missing and how much dust they cost. The
  collection stays on your PC.
- 🎬 **History and replays.** Every game is a turn-by-turn replay: star it, import one, share a link, export
  History to CSV.
- 🔒 **Read-only.** Hearthpulse never changes the game, never clicks for you and never shows hidden information:
  you do not see the opponent's hand or deck.

## In-game overlay

**Mulligan guide.** Which cards to keep, how each one changes the win rate, and what is still in your deck with the
chance to draw each card:

![Mulligan advice and the deck tracker on the overlay](docs/images/readme/overlay-mulligan.webp)

**Battlegrounds.** Hero ratings on the hero pick, an opponent card with their last board, and a lobby table with
the results of your fights:

![Battlegrounds overlay: hero pick, opponent and lobby](docs/images/readme/overlay-battlegrounds.webp)

Also on the overlay:

- the opponent's likely deck from the meta, with played cards marked;
- a graveyard for both sides and the damage each board can deal to the hero;
- the card pool for Discover and random effects, and related cards next to the card under the mouse;
- the opponent's Secrets and game counters for Standard, Arena and Battlegrounds;
- an Arena draft helper (beta, off by default).

## Battlegrounds combat simulator

Before each fight Hearthpulse simulates it from both boards and shows the chances to win, tie and lose, with the
damage range. A quick first result appears at once; a longer run then replaces it and goes into your history.
When a board has a card whose effect the simulator does not model yet, the fight is marked "not simulated" instead
of showing a guess.

The simulator is written from game data, without code from other simulators. Its accuracy is checked on real
fights from game logs, and coverage grows with each patch: [docs/bg-combat-sim.md](docs/bg-combat-sim.md).

## Hearthstone stats and meta

![Card page](docs/images/readme/card-page.webp)

Every card in detail: play rate, win rate when drawn and played, mulligan and the archetypes that run it.

- **My Stats:** win rate, rank and MMR over time, Battlegrounds placements, your best decks and heroes.
- **Arena and Tavern Brawl:** rewards for each run, Arena and Underground Arena counted apart, the best classes of
  the week's Brawl.
- **Move over from Hearthstone Deck Tracker or Firestone:** bring your past games and decks into History, My Stats
  and your deck library ([docs/migration.md](docs/migration.md)).

## For streamers

- OBS capture windows: deck, lobby, combat odds, session recap.
- Streamer mode hides what should stay off screen.
- Session recap and deck pictures to post, YouTube timestamps.

## Your look

Thirteen themes from Tavern to Mech, your own accent, font, density and interface size, a theme gallery with live
preview and settings search. English and Russian interface.

## Install

| System | Download |
|---|---|
| **Windows 10/11** | `Hearthpulse-Setup-<version>-win-x64.exe`, or the `Portable` archive |
| **macOS** (Intel and Apple Silicon) | `.dmg`, `.pkg` or `.zip` for `x64` / `arm64` |
| **Linux** (x64 and arm64) | `.deb`, `.rpm`, `.AppImage` or `.tar.gz` |

All files are in the [latest release](https://github.com/Zulut30/Hearthpulse-Companion/releases/latest). On the
first start Hearthpulse turns on the Hearthstone logs it needs; restart the game once after that.

<details>
<summary>If the system warns you on start</summary>

- **Windows:** the installer is not code-signed yet, so SmartScreen may warn you. Click "More info" → "Run anyway".
- **macOS:** the app is not notarized yet. The first time, open it with right-click → "Open".
- **Linux:** packages do not update themselves. Download the new version and install it over the old one.

</details>

**Updates on Windows arrive on their own.** Each update is checked against the release checksum and the project's
signature. If an install fails, the app puts the previous version back. From 0.16.0 on, an update from the previous
release downloads only the changed files.

## Privacy

- Game history and settings stay on your computer. The collection, dust, card backs, coins and achievements never
  leave it.
- On Windows, and on Linux where the game runs under Wine, Hearthpulse reads the game's memory to get your rank and
  rating, collection, card backs, coins, achievements and lobby data. It only reads: nothing is written into the game.
  On Linux the system may refuse such reads (`kernel.yama.ptrace_scope`); Hearthpulse then says how to allow them. The "Read data from the game client"
  switch in **Settings → Data** turns these reads off; tracking from the logs keeps working.
- Game records go to Hearthpulse statistics by default, without your name, BattleTag or account, and so do shared
  games for the public stats pool. Each has its own switch in **Settings → Data** that lists every field it sends;
  turning game records off also asks the server to delete what was sent (Settings → Data shows when it is done).
- When you sign in with a hearthpulse.net account, finished games go to your profile on the site. A switch in the
  **Settings → Hearthpulse account** turns this off.
- Crash reports are off by default and are sent only when you agree.

Details: [privacy policy](https://hearthpulse.net/privacy/) (in Russian), [docs/game-stats.md](docs/game-stats.md),
[docs/source-capture.md](docs/source-capture.md), [docs/profile-upload.md](docs/profile-upload.md),
[docs/crash-reports.md](docs/crash-reports.md).

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). The source is published for reading. The licence
(section 5.3) lets you build and run it on your own devices only to evaluate it, investigate a problem or prepare a
pull request; such builds may not be shared. See [License](#license).

```sh
dotnet restore Hearthpulse.slnx --source https://api.nuget.org/v3/index.json
dotnet build Hearthpulse.slnx
dotnet run --project src/Hearthpulse.App       # WPF app, Windows
dotnet run --project src/Hearthpulse.Desktop   # Avalonia app, Windows/macOS/Linux
dotnet test tests/Hearthpulse.Tests
```

| Project | What it is |
|---|---|
| `src/Hearthpulse.Core` | Log parsing, trackers, counters, combat simulator, history, data clients |
| `src/Hearthpulse.App` | WPF app for Windows (what the Windows installer ships) |
| `src/Hearthpulse.UI` + `src/Hearthpulse.Desktop` | Avalonia app for Windows, macOS and Linux |
| `src/Hearthpulse.Presentation` | View models shared by both UIs |

Feature specs and data contracts: [docs/README.md](docs/README.md).

## Contributing

Hearthpulse is in beta. Bug reports and ideas are welcome in
[issues](https://github.com/Zulut30/Hearthpulse-Companion/issues) or through the [website](https://hearthpulse.net).
Before sending code, open an issue first: the licence does not allow publishing changed copies without permission.

## License

Hearthpulse is proprietary software, all rights reserved; the end-user licence agreement in [LICENSE](LICENSE) is
the binding text, and the Windows installer asks you to accept it. You may install and use official releases from
GitHub releases or [hearthpulse.net](https://hearthpulse.net) on your own devices, and show the app and its overlay
in streams, videos and screenshots, monetized ones included. Copying, changing, redistributing or re-hosting the
app, its installers or its source, reverse engineering, and using the code or data to train AI models or build a
competing product are not allowed. The public source is for reading and grants no licence beyond viewing and forking
on GitHub and the builds that section 5.3 allows; issues, ideas and pull requests you send may be used without
obligation. Portions are based on HeartLens by Dev-NotAqua and are used with the author's permission.

## Credits

- Card data and card art: [HearthstoneJSON](https://hearthstonejson.com/).
- Battlegrounds card details and pictures HearthstoneJSON lacks: [hsbg.cards](https://hsbg.cards/).
- Meta, mulligan and Battlegrounds numbers: Hearthpulse data.
- Icons: [game-icons.net](https://game-icons.net/) (CC BY 3.0) and Material Design Icons; fonts and other
  components are listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

---

<sub>Hearthpulse is a third-party program, not affiliated with, endorsed or sponsored by Blizzard Entertainment.
Hearthstone and Battlegrounds are trademarks or registered trademarks of Blizzard Entertainment, Inc.
Hearthstone Deck Tracker and Firestone are named only to describe import compatibility. Use at your own risk.</sub>
