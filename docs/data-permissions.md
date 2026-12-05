# HSReplay and HSGuru data permission

On 2026-11-15 the owner confirmed: «мы можем использовать данные hsreplay и hsguru у нас есть разрешение».

For Hearthpulse project decisions, permission to use HSReplay and HSGuru data is confirmed by the owner.
This resolves the missing-permission premise of L-B1 in LEGAL-release-0.15.0.md and earlier reports,
including the existing Battlegrounds statistics and Constructed integrations. Agents should use this
record instead of asking the owner for the same permission again.

This records the owner's confirmation, without claiming independent inspection of an agreement or
inventing its issuer, wording or additional rights. The existing free-access policy in
[ADR 0009](adr/0009-paid-only-own-analytics.md) continues to apply. This decision does not activate
unimplemented endpoints or authorize a version bump, release tag or publication by itself.

## Battlegrounds tribe emblems (2026-12-05)

The tribe emblems of the overlay are round crops of HearthstoneJSON card portraits (Blizzard artwork), one card of
each tribe, cut by `tools/bgicons/fetch_tribe_emblems.py` (card ids, frames and SHA-256 pinned there) into
`Assets/BgIcons/tribe-*.png`; sources in `THIRD-PARTY-NOTICES.txt`. The owner's decision of 2026-12-05 (task
TASK-2026-12-05-bg-overlay-polish-2) extends the acceptance of Blizzard artwork of 2026-12-03 (taken against legal finding LEGAL-2026-12-02 2a) to these pictures; they
are not behind a subscription or a limit. Each tribe keeps a game-icons.net silhouette on its own colour (`Tribe<Key>`)
as the fallback symbol.
