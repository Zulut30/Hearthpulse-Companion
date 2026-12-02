"""The card data snapshot of tools/effects/fetch_bg_data.py, shared by the effect table generators.

A snapshot folder holds HearthstoneJSON enUS (cards.enUS.json: texts, stats, mechanics, golden links, hero powers) and
the Hearthpulse data API v1 libraries (api-<library>.json, with the current pool flag `in_pool`), plus snapshot.json
(build, patch, dates). The generators record `Snapshot.source` in their headers, so a table says which data it is.
"""
import json
import pathlib
import re
import sys

TRIBES = {
    "BEAST": "Tribe.Beast",
    "DEMON": "Tribe.Demon",
    "DRAGON": "Tribe.Dragon",
    "ELEMENTAL": "Tribe.Elemental",
    "MECHANICAL": "Tribe.Mech",
    "MURLOC": "Tribe.Murloc",
    "NAGA": "Tribe.Naga",
    "PIRATE": "Tribe.Pirate",
    "QUILBOAR": "Tribe.Quilboar",
    "UNDEAD": "Tribe.Undead",
    "ABERRATION": "Tribe.Aberration",
    "ALL": "Tribe.All",
}

KEYWORDS = {
    "TAUNT": "Keyword.Taunt",
    "DIVINE_SHIELD": "Keyword.DivineShield",
    "POISONOUS": "Keyword.Poisonous",
    "VENOMOUS": "Keyword.Venomous",
    "REBORN": "Keyword.Reborn",
    "WINDFURY": "Keyword.Windfury",
    "MEGA_WINDFURY": "Keyword.MegaWindfury",
    "STEALTH": "Keyword.Stealth",
    "RESILIENT": "Keyword.Resilient",
}

# Words of a keyword line ("<b>Taunt</b>, <b>Resilient</b>"): a line holding only these prints its keywords.
KEYWORD_WORDS = {"Taunt", "Divine Shield", "Poisonous", "Venomous", "Reborn", "Windfury", "Mega-Windfury", "Stealth",
                 "Magnetic", "Resilient", "Cleave"}

MECHANICS = {
    "DEATHRATTLE": "CardMechanic.Deathrattle",
    "BACON_RALLY": "CardMechanic.Rally",
    "AVENGE": "CardMechanic.Avenge",
    "BATTLECRY": "CardMechanic.Battlecry",
    "START_OF_COMBAT": "CardMechanic.StartOfCombat",
    "MAGNETIC": "CardMechanic.Magnetic",
}


def printed_resilient(card):
    """Resilient printed on the card: HearthstoneJSON 258741 has no RESILIENT mechanic (Hardy Felhound's mechanics are
    null), so a keyword line of the English text decides - a line holding only keywords, one of them Resilient. "Give it
    Resilient until next turn" is not a keyword line."""
    if "RESILIENT" in (card.get("mechanics") or []):
        return True
    text = (card.get("text") or "").split("@")[0].replace("[x]", "")
    for line in text.split("\n"):
        words = [w.strip() for w in re.sub(r"<[^>]+>", "", line).replace("\u00a0", " ").split(",")]
        if "Resilient" in words and all(w in KEYWORD_WORDS for w in words):
            return True
    return False


def mechanics(card):
    """The card's HearthstoneJSON mechanics, plus RESILIENT when the text prints it (see printed_resilient)."""
    values = list(card.get("mechanics") or [])
    if "RESILIENT" not in values and printed_resilient(card):
        values.append("RESILIENT")
    return values


def flags(values, table, none):
    parts = [table[v] for v in values if v in table]
    return " | ".join(parts) if parts else none


class Snapshot:
    def __init__(self, folder):
        self.folder = pathlib.Path(folder)
        self.meta = json.loads((self.folder / "snapshot.json").read_text(encoding="utf-8"))
        self.cards = json.loads((self.folder / "cards.enUS.json").read_text(encoding="utf-8"))
        self.by_id = {c["id"]: c for c in self.cards}
        self.by_dbf = {c["dbfId"]: c for c in self.cards if "dbfId" in c}
        self._libraries = {}

    @property
    def build(self):
        return self.meta["build"]

    @property
    def patch(self):
        return self.meta.get("patch") or str(self.build)

    @property
    def source(self):
        """One line for a generated header: which data, which patch, from when."""
        return (f"HearthstoneJSON enUS build {self.build} ({self.meta.get('hsjson_date', '')}) and the Hearthpulse data API v1 "
                f"(in_pool, fetched {self.meta['fetched_at']}); patch {self.patch}")

    def library(self, name):
        """An API v1 library's items. An item the API names "blizzard:<dbfId>" (the season's new Timewarped at 258741)
        gets its HearthstoneJSON card id through the dbfId, a golden card its normal one; how many, and any dbfId
        HearthstoneJSON lacks (kept as it is, so no table gets it), go to stderr."""
        if name not in self._libraries:
            path = self.folder / f"api-{name}.json"
            items = json.loads(path.read_text(encoding="utf-8"))["data"] if path.exists() else []
            resolved, golden, unknown = 0, 0, []
            for item in items:
                prefix, _, dbf = str(item.get("card_id", "")).partition(":")
                if prefix != "blizzard":
                    continue
                card = self.by_dbf.get(int(dbf)) if dbf.isdigit() else None
                normal = self.by_dbf.get(card.get("battlegroundsNormalDbfId")) if card else None
                if normal:
                    golden += 1
                    card = normal
                if card:
                    item["card_id"] = card["id"]
                    resolved += 1
                else:
                    unknown.append(item["card_id"])
            if resolved or unknown:
                print(f"bgdata: api-{name}: blizzard:<dbfId> ids resolved {resolved} (golden made normal {golden}), "
                      f"unknown {len(unknown)}{': ' + ', '.join(unknown) if unknown else ''}", file=sys.stderr)
            self._libraries[name] = items
        return self._libraries[name]

    def golden_id(self, card_id):
        card = self.by_id.get(card_id) or {}
        golden = self.by_dbf.get(card.get("battlegroundsPremiumDbfId"))
        return golden["id"] if golden else ""

    def pool_minions(self):
        """The Tavern pool's minions (normal cards) with their Duos-only flag: API `in_pool`, else HearthstoneJSON."""
        api = [a for a in self.library("cards")
               if a.get("in_pool") and (a.get("card_type") or {}).get("slug") == "minion"
               and (a.get("variant") or {}).get("kind", "base") == "base"]
        if api:
            return [(self.by_id[a["card_id"]], bool(a.get("duos_only"))) for a in api if a["card_id"] in self.by_id]
        return [(c, bool(c.get("isBattlegroundsDuosExclusive"))) for c in self.cards
                if c.get("isBattlegroundsPoolMinion") and c.get("type") == "MINION" and not c.get("battlegroundsNormalDbfId")]

    def in_game(self):
        """Card ids in today's game by the API (pool cards, Timewarped cards, minions seen on boards this patch, library
        items with `in_pool`, every hero and its hero power; golden versions too) and HearthstoneJSON's Timewarped flag
        (R12 of patch 37.2: Timewarped = the API's library and the flag together), or None when the snapshot has no API
        libraries."""
        if not self.library("cards"):
            return None
        ids = {a["card_id"] for a in self.library("cards") if a.get("in_pool")}
        ids |= {t["card_id"] for t in self.library("timewarped-cards")}
        ids |= {c["id"] for c in self.cards if c.get("battlegroundsTimewarpCard")}
        ids |= {m["card_id"] for m in self.library("minions-seen") if m.get("card_id")}
        for name in ("trinkets", "rewards", "anomalies", "quests", "dark-gifts"):
            ids |= {x["card_id"] for x in self.library(name) if x.get("in_pool")}
        for hero in self.library("heroes"):
            power = self.by_dbf.get((self.by_id.get(hero["card_id"]) or {}).get("heroPowerDbfId"))
            ids |= {hero["card_id"]} | ({power["id"]} if power else set())
        return ids | {g for g in (self.golden_id(i) for i in ids) if g}

    def timewarped_minions(self):
        """Timewarped minions (normal cards): the API's Timewarped library and HearthstoneJSON's flag together (at 258741
        the API named the season's new ones only by dbfId, and HearthstoneJSON still flags the earlier BG34_Giant ones)."""
        api = [t["card_id"] for t in self.library("timewarped-cards") if (t.get("card_type") or {}).get("slug") == "minion"]
        flagged = [c["id"] for c in self.cards if c.get("battlegroundsTimewarpCard") and c.get("type") == "MINION"
                   and not c.get("battlegroundsNormalDbfId")]
        ids = list(dict.fromkeys(api + flagged))
        return [self.by_id[i] for i in ids if i in self.by_id]
