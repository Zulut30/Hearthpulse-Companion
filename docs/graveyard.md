# Graveyard panel ("Кладбище")

An overlay panel (MovablePanel `graveyard`, Constructed and Arena) with the minions that died this game: the
opponent's above the player's, as on the board. Setting "Graveyard" in Settings → Overlay, off until turned on
(`AppSettings.ShowGraveyard`).

- **Data:** `GraveyardView.Of` (`Core/Tracking/GameSession.Graveyard.cs`) from the counter log (`CounterTracker`): a
  minion that went from `PLAY` to `GRAVEYARD`. Deaths on the board are public for both players. Not counted: a card
  discarded or burned from the hand or the deck, a minion returned to the hand or the deck, a transformation, spells
  and Secrets. A minion that dies again after a resurrection counts again.
- **Look:** a token (a skull in a ring, "how many of yours" and, muted, "how many of the opponent's"); a click opens
  the sheet under it, another click closes it, the choice is kept (`AppSettings.OpenDetails`, closed at first). The
  sheet: 236 wide, "Opponent's · N" and "Yours · N", tracker rows with cost gem, name over the art strip, rarity strip,
  "×N" for repeats; compact rows on the panel's compact switch. At most 7 rows a side, then "+N more"; a side with no
  deaths says "None died yet". The panel shows from the first death and hides between games. The full card shows on
  hover over a row (the sheet takes the pointer: it scrolls).
- **Default spot:** right, top, `0,14,276,0` in 1920 × 1080 units: left of the deck list, over the likely deck. The open
  sheet takes the likely deck's column (that deck is back once it closes; a panel the player moved shares no column),
  ends above End Turn and the timers (`PanelLayout.AboveEndTurn`, longer lists scroll) and stands left of the number of
  the opponent's cards (`PanelLayout.LeftOfCount`). The player can move it.
- A card missing from the card data shows as "Unknown card", never its id.
- The sidebar's overlay card: the "⋯" menu has "Graveyard" next to "Opponent's Secrets" (the same setting).
- Render scenes: `overlay-graveyard.png` (`GraveyardView.Sample`), `tokens-game.png` (closed), `tokens-game-open.png`.
