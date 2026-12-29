"""Writes ForeverToys.tsv: which item each WoW: Forever toy is, and its icon's name on Wowhead.

Blizzard lists toys in characters' collections that its API then has no page for (Orb of Deception), so
their item and icon come from the game's own Toy table instead. Run it after a Forever patch adds toys:

    python3 tools/forever_toys.py
"""
import csv
import io
import json
import pathlib
import urllib.request


def fetch(url):
    request = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
    with urllib.request.urlopen(request, timeout=60) as response:
        return response.read().decode("utf-8")


def main():
    lines = []
    toys = csv.DictReader(io.StringIO(fetch("https://wago.tools/db2/Toy/csv?product=wowf")))
    for toy in sorted(toys, key=lambda row: int(row["ID"])):
        item = json.loads(fetch(f"https://nether.wowhead.com/tooltip/item/{toy['ItemID']}?dataEnv=16&locale=0"))
        icon = item.get("icon", "")
        if icon == "":
            print("no icon:", toy["ID"], toy["ItemID"])
        lines.append(f"{toy['ID']}\t{toy['ItemID']}\t{icon}\n")
    target = pathlib.Path(__file__).resolve().parent.parent / "ForeverToys.tsv"
    target.write_text("".join(lines), encoding="utf-8", newline="\n")
    print(len(lines), "toys")


if __name__ == "__main__":
    main()
