#!/usr/bin/env python3
# Builds ForeverAppearances.tsv: which items have each look (appearance) in WoW Forever. Blizzard's item search
# leaves thousands of Forever's items out, so looks a player collected had no name there; the game files have all.
# One line per look: appearance id, icon, then a column per item: "item id:quality:source:name".
# quality is the game's number (0 poor ... 5 legendary), blank when unknown; name is blank when no file has it.
# icon is the picture's file id on Blizzard's render server, or "wowhead/<name>" for the few it doesn't have; 0 is none.
# source is the game's TransmogSourceTypeEnum: 6 can't be collected, 9 not a valid look (developer and NPC items).
# Rerun after a Forever patch that adds items, then restart the server:
#   for t in ItemModifiedAppearance ItemAppearance ItemSearchName ItemSparse; do
#     curl -o /tmp/$t.csv "https://wago.tools/db2/$t/csv?product=wowf"; done
#   curl -o /tmp/EraItemSparse.csv "https://wago.tools/db2/ItemSparse/csv?product=wow_classic_era"
#   for t in ItemSearchName ItemSparse; do curl -o /tmp/Retail$t.csv "https://wago.tools/db2/$t/csv?product=wow"; done
#   python3 -I tools/forever_appearances.py /tmp ForeverAppearances.tsv
# Forever's newest items have no name in those files, so Wowhead's tooltips are asked for theirs, one a second: a
# first run takes about half an hour. Names already in the output file are kept, so later runs only ask for new
# ones. The file is written every 100 names, so a stopped run carries on where it was. NAMES=0 asks for none.
# What nobody names in Forever takes the name the same item has in retail (the Spirit-Touched weapons).
import csv, json, os, sys, time, urllib.error, urllib.request
from collections import defaultdict
from concurrent.futures import ThreadPoolExecutor

csv.field_size_limit(10**8)
folder, out_path = sys.argv[1:3]


def rows(name):
    with open(os.path.join(folder, name + ".csv"), encoding="utf-8", newline="") as f:
        yield from csv.DictReader(f)


# Forever's own names win over Classic Era's
names = {}
for table in ("EraItemSparse", "ItemSparse", "ItemSearchName"):
    for row in rows(table):
        if row["Display_lang"]:
            names[row["ID"]] = (row["OverallQualityID"], " ".join(row["Display_lang"].split()))

icons = {row["ID"]: row["DefaultIconFileDataID"] for row in rows("ItemAppearance")}
looks = defaultdict(dict)
for row in rows("ItemModifiedAppearance"):
    looks[int(row["ItemAppearanceID"])][int(row["ItemID"])] = row["TransmogSourceTypeEnum"]

kept = {}
if os.path.exists(out_path):
    with open(out_path, encoding="utf-8") as f:
        for line in f:
            for column in line.rstrip("\n").split("\t")[2:]:
                item, quality, source, name = column.split(":", 3)
                if name:
                    kept[item] = (quality, name)
for item, value in kept.items():
    names.setdefault(item, value)


def write():
    # beside the file and then renamed, so the server never starts on half of it
    with open(out_path + ".new", "w", encoding="utf-8", newline="") as f:
        for look in sorted(looks):
            columns = [str(look), icons.get(str(look), "0")]
            for item in sorted(looks[look]):
                quality, name = names.get(str(item), ("", ""))
                columns.append(f"{item}:{quality}:{looks[look][item]}:{name}")
            f.write("\t".join(columns) + "\n")
    os.replace(out_path + ".new", out_path)


write()
print(len(looks), "looks,", sum(len(i) for i in looks.values()), "items")

# 6 and 9 never name a look, so their names aren't needed
missing = sorted({item for items in looks.values() for item, source in items.items()
                  if source not in ("6", "9") and str(item) not in names})
if os.environ.get("NAMES") == "0":
    missing = []
print(len(missing), "names to ask Wowhead for", flush=True)
unknown = 0
for count, item in enumerate(missing, 1):
    time.sleep(1)
    try:
        request = urllib.request.Request(f"https://nether.wowhead.com/forever/tooltip/item/{item}", headers={"User-Agent": "Mozilla/5.0"})
        with urllib.request.urlopen(request, timeout=20) as response:
            tooltip = json.load(response)
        names[str(item)] = (str(tooltip.get("quality", "")), " ".join(tooltip["name"].split()))
    except urllib.error.HTTPError as error:
        if error.code in (403, 429):
            print("Wowhead is refusing requests; run this again later")
            break
        unknown += 1
    except (KeyError, ValueError, OSError):
        unknown += 1
    if count % 100 == 0:
        write()
        print(count, flush=True)
print(unknown, "items Wowhead couldn't name")

for table in ("RetailItemSparse", "RetailItemSearchName"):
    for row in rows(table):
        if row["Display_lang"]:
            names.setdefault(row["ID"], (row["OverallQualityID"], " ".join(row["Display_lang"].split())))


def status(url):
    # 0 when the server can't be reached, which says nothing about the picture
    try:
        request = urllib.request.Request(url, method="HEAD", headers={"User-Agent": "Mozilla/5.0"})
        with urllib.request.urlopen(request, timeout=10) as response:
            return response.status
    except urllib.error.HTTPError as error:
        return error.code
    except OSError:
        return 0


def wowhead_icons(items):
    # what Wowhead calls the items' own icons
    for item in items:
        for game in ("forever/", "classic/", ""):
            try:
                request = urllib.request.Request(f"https://nether.wowhead.com/{game}tooltip/item/{item}", headers={"User-Agent": "Mozilla/5.0"})
                with urllib.request.urlopen(request, timeout=20) as response:
                    icon = json.load(response).get("icon")
                if icon:
                    yield icon.lower()
            except (ValueError, OSError):
                pass


def reachable(icon):
    if status(f"https://render.worldofwarcraft.com/forever-us/icons/56/{icon}.jpg") not in (403, 404):
        return icon
    items = [item for look in looks if icons.get(str(look)) == icon for item in sorted(looks[look])]
    for name in [icon, *wowhead_icons(items[:3])]:
        if status(f"https://wow.zamimg.com/images/wow/icons/large/{name}.jpg") == 200:
            return "wowhead/" + name
    print("no picture anywhere for icon", icon)
    return icon


used = sorted({icons.get(str(look), "0") for look in looks} - {"0"})
with ThreadPoolExecutor(16) as pool:
    found = dict(zip(used, pool.map(reachable, used)))
icons = {look: found.get(icon, icon) for look, icon in icons.items()}
print(sum("/" in icon for icon in found.values()), "icons Blizzard's Forever pictures don't have")
write()
