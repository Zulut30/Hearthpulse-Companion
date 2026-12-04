"""Refreshes src/Hearthpulse.Core/Constructed/SiteArchetypeLabels.json from hearthpulse.net.

The site's archetype catalogues (Standard and Wild) are rendered with every archetype's English name ("archetype") and
the Russian label the site shows ("archetypeLabel", "translated": true). The app shows the same labels
(ArchetypeNames.SiteLabel). Run from the repository root: python tools/archetypes/site_labels.py
"""

import datetime
import json
import re
import sys
import urllib.request

# The meta pages first: where a catalogue and the meta label one archetype differently, the meta (the tier list) wins.
PAGES = [
    "https://hearthpulse.net/standard/meta/",
    "https://hearthpulse.net/standard/meta/wild/",
    "https://hearthpulse.net/standard/archetypes/",
    "https://hearthpulse.net/standard/archetypes/?format=wild",
]
OUT = "src/Hearthpulse.Core/Constructed/SiteArchetypeLabels.json"
PAIR = re.compile(r'"archetype":"([^"]+)","archetypeLabel":"([^"]+)","translated":(true|false)')


def fetch(url):
    request = urllib.request.Request(url, headers={"User-Agent": "Hearthpulse archetype labels"})
    with urllib.request.urlopen(request, timeout=60) as response:
        return response.read().decode("utf-8")


def main():
    labels = {}
    for url in PAGES:
        page = fetch(url).replace('\\"', '"')
        for english, russian, translated in PAIR.findall(page):
            if translated == "true":
                labels.setdefault(english, russian)

    if len(labels) < 100:
        sys.exit(f"Only {len(labels)} labels found: the page layout changed, the file is left as it is.")

    # The file only grows. A kept label stays even where the site now writes another one, and a new archetype does
    # not take a label another one already has: games saved with a Russian label are read back through these labels
    # (ArchetypeTranslations), so a changed label would turn an old game into another archetype or into none.
    # Changing a label needs a table of the old ones first; the script prints the labels the site now writes otherwise.
    with open(OUT, encoding="utf-8") as file:
        kept = json.load(file).get("labels", {})
    used = set(kept.values())
    fresh = len(labels)
    for english, russian in sorted(labels.items()):
        if english in kept and kept[english] != russian:
            print(f"kept: {english}: {kept[english]} (the site now: {russian})")
    labels = {**kept, **{k: v for k, v in labels.items() if k not in kept and v not in used}}

    data = {
        "source": "https://hearthpulse.net/standard/meta/ and /standard/archetypes/ (Standard and Wild): archetype -> archetypeLabel, translated only",
        "fetched": datetime.date.today().isoformat(),
        "labels": dict(sorted(labels.items(), key=lambda pair: pair[0].lower())),
    }
    with open(OUT, "w", encoding="utf-8", newline="\n") as file:
        file.write(json.dumps(data, ensure_ascii=False, indent=2) + "\n")
    print(f"{len(labels)} labels written to {OUT} ({fresh} from the site now)")


if __name__ == "__main__":
    main()
