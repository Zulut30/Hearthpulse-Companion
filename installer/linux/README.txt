HEARTHPULSE FOR LINUX

Hearthpulse is a Hearthstone companion: deck tracker, Battlegrounds advisor, combat
odds, in-game overlay and match history. On Linux, Hearthstone runs through Wine,
Lutris, Bottles or Steam (Proton); Hearthpulse finds it in those prefixes and reads
the game's own log files and, read-only, some values from the game's memory. It
never changes the game.

LICENCE
Hearthpulse is proprietary software. Installing or using it means you accept the
licence agreement in LICENSE.txt, which comes with the app.

INSTALL
  For your user only (no password):   ./install.sh
  For every user on this computer:     sudo ./install.sh
This adds Hearthpulse to your app menu and puts a shortcut on your desktop.
Prefer a package? Use the .deb (Ubuntu, Debian, Mint) or .rpm (Fedora, openSUSE).

UNINSTALL
  hearthpulse-uninstall            (or ./uninstall.sh from this folder)
  hearthpulse-uninstall --purge    also deletes your match history and settings
Packages: sudo apt remove hearthpulse   /   sudo dnf remove hearthpulse

FIRST START
Hearthpulse turns on the log sections it needs in Hearthstone's log.config inside
the Wine prefix. Restart Hearthstone once afterwards. If Hearthstone is installed
somewhere unusual, set "HearthstonePath" in ~/.local/share/Hearthpulse/settings.json.

OVERLAY
The in-game overlay works on X11 and on Wayland desktops through XWayland (the
default for Wine games).

GAME MEMORY
Hearthpulse reads your rating and ranks, the Battlegrounds lobby, your card
collection and Arcane Dust, card backs, coins and achievements, and the Arena
cards you are offered from the memory of Hearthstone running under Wine. It only
reads: nothing is written into the game. "Read data from the game client" in
Settings -> Data turns these reads off; tracking from the logs keeps working.
The system may refuse such reads (kernel.yama.ptrace_scope); Hearthpulse then
says how to allow them and what that costs.

Community stats: Hearthpulse data (api.kolodahearthstone.com; the Battlegrounds tier tabs read the site's open
statistics service, bg.hs-manacost.ru: that server sees your IP address and the time of the request, and gets no
account data, no cookie and nothing about your games). Russian archetype names: the Hearthpulse archetype
dictionary (api.blizzcore.ru). Card data and art: HearthstoneJSON. Battlegrounds card details and pictures
HearthstoneJSON lacks: hsbg.cards. The Brawl page's article: hs-manacost.ru (its "Потасовка" posts and cover
pictures, opened in the browser).
The Battlegrounds minion tokens (keyword effects, frames, gems, tier shields, the Deathrattle mark) and the tavern tier shield are cut from
hearthstone.wiki.gg files, (c) Blizzard Entertainment; the tribe emblems are cut from HearthstoneJSON card portraits,
(c) Blizzard Entertainment (sources in THIRD-PARTY-NOTICES.txt).
Navigation icons and the fallback tribe symbols from game-icons.net (CC BY 3.0,
https://creativecommons.org/licenses/by/3.0/), navigation drawn in gold: "house", "trophy-cup", "present" and "pirate-hat" by
Delapouite; "beer-stein", "poker-hand", "vine-leaf", "crossed-swords", "fist", "hourglass", "open-book", "cog",
"wolf-head", "imp", "dragon-head", "small-fire", "robot-golem", "angler-fish", "sea-serpent", "boar-tusks",
"skull-crack" and "eyeball" by Lorc. Fonts and libraries: THIRD-PARTY-NOTICES.txt.
Hearthpulse is not affiliated with or endorsed by Blizzard Entertainment. Use it at your own risk.

GAME STATISTICS
- Both kinds of sending below are on by default: the app asks no question
  and shows no notice first. They go to Hearthpulse's statistics service
  (api.kolodahearthstone.com/stats). Each has its own switch in Settings >
  Data; once a switch is off, nothing more of its kind is sent. Privacy
  policy: https://hearthpulse.net/privacy/ (in Russian)
- "Send my games to Hearthpulse statistics": compact game records and a
  sanitized journal of observed games and Arena draft choices: ordered
  visible offers and choices, played/drawn cards, buys, sells, shop
  refreshes, resources, visible board states and outcomes. Incomplete
  observations are marked separately. Stored journals can be reprocessed as
  the parser improves. Game records: mode, the app's version, the game's
  build number, result, turns, length and day; in games with a deck also
  format, rank league (and the "Diamond 4-1" mark at Diamond 4 to 1), class,
  hero, deck code, the opponent's class and archetype and who went first; in
  Battlegrounds the heroes offered and picked, placement, rating rounded to
  500, the lobby's anomaly, the final board and its main tribe, the final
  tavern tier, triples, the turns you upgraded the tavern, trinkets and
  quests, each pick you make with the main tribe of your own board at that
  moment (how many of its minions have it, how many it has; no cards), and
  the turns you used your Hero Power and which one. When an Arena run ends,
  its result is sent too: class, wins, losses and Arena kind (normal or
  Underground). Popular decks, from 5 installations and 50 games, are
  published with a re-encoded code: the default hero and no deck name.
- After a Battlegrounds game the journal also holds each of its fights as the
  combat simulator saw it at the first attack: both boards (cards, stats,
  keywords, enchantments and their values, Blood Gem buffs, the card that
  created each minion), minions that died before the first attack, heroes,
  hero powers and trinkets with their values, your player enchantments, the
  lobby's tribes, the order of the sides (which entered play first, no seat
  numbers), tavern tier, health and player counters such as Blood Gem values of
  both sides, the fight step by step (attacks, damage, deaths, summons, stat
  changes and effects on the boards), the odds shown, the result and damage.
  For the opponent this includes what the game may not show: the card that
  created a minion, its enchantments and their values, his counters. Never your
  hand or the cards it gets. It is used only to measure the simulator: not
  published, never joined with site profiles or other players' data.
- No name, BattleTag, account, deck name, exact rating, private network log or
  hidden opponent cards (except the fight inputs above). Source identities
  are random per installation and generation, separate from the website
  account; only aggregate statistics are published, including in paid
  features. Storage is up to 180 days.
- Turning this switch off clears the records and journals waiting to be
  sent and asks the server to delete the ones this installation sent.
  Settings > Data shows the deletion as pending until the server confirms
  it.
- "Share my Battlegrounds games with the stats pool": games for the public
  statistics pool. After a Battlegrounds game, solo or duos, the heroes
  offered and picked, placement, rating rounded to 500, lobby tribes and
  anomaly, final board, trinkets, the turns you upgraded the tavern, each
  fight's result, damage and odds, your picks and the cards you played (your
  Battlegrounds games of the last 30 days once as well). No name, BattleTag,
  account, deck or anything about other players. The totals are public.
  Turning this switch off stops all further sending. Shared games cannot be
  deleted on request; they expire after 60 days.

HEARTHPULSE.NET ACCOUNT
- Only if you sign in with a hearthpulse.net account: your Standard, Wild,
  Arena and Battlegrounds games then also go to your profile on the site
  after they end (mode, start time and length, turns, result, place or
  rank, rating, heroes and classes, your deck name, code and archetype, the
  Battlegrounds lobby's tribes and anomaly, tavern tier, final board and
  fights, the heroes you were offered, who went first, your Arena score and
  the opponent's archetype once their cards showed it). Never your
  BattleTag, your opponent's name or anything hidden in the game. On by
  default while you are signed in; turn it off in Settings > Account, "Send
  games to my profile". On the site's account page you can see, download or
  delete what the app sent.
- A replay goes to the site only when you upload it from History and
  confirm. It is kept there for 180 days; delete it in History or on the
  account page.

CRASH REPORTS
- Off by default. A report of an unexpected error goes to hearthpulse.net only
  when you press "Send report" in the error window, or when you turn on
  "Send crash reports automatically" in Settings > Data (turning it off deletes
  reports waiting to go).
- A report holds the app, system and .NET versions, the interface language,
  the error type and its text, and where in the code it happened. Names,
  BattleTags, e-mail addresses, paths, quoted values and long numbers are cut
  out of the text before it is sent. It is not tied to your account, and your
  IP address is not kept. Reports are kept for 90 days.
