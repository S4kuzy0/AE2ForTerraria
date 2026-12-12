"""Compare two opt-in acquisition audits. Never load worlds or start the client."""
import argparse
from collections import Counter
import json
from pathlib import Path
import re


def read(path):
    with path.open(encoding="utf-8-sig") as stream:
        return json.load(stream)


def require(condition, message):
    if not condition:
        raise ValueError(message)


def records(data, section, fields):
    return Counter(json.dumps([row[field] for field in fields], sort_keys=True) for row in data[section])


def guide_links(guide, page):
    # Material groups sort by translated name. Identities, quantities and readiness must agree.
    return Counter((row["link"], row["Item"], row["Npc"], row["Quantity"], row["Satisfied"], row["Heading"])
                   for row in guide[page])


def verify(english, chinese):
    require(english["version"] == chinese["version"], "Mod versions differ")
    item_fields = ("type", "id", "tier")
    if any("equipment" in row for audit in (english, chinese) for row in audit["items"]):
        item_fields += ("equipment",)
    for section, fields in {
        "items": item_fields,
        "tiers": ("index", "id", "npcs"),
        "recipes": ("output", "ingredients", "tiles", "conditions", "decraftDisabled", "decraftConditions", "customShimmer"),
        "drops": ("npc", "item", "conditions"),
        "containers": ("input", "output", "conditions"),
        "captures": ("npc", "item", "critter"),
        "shops": ("npc", "entries"),
    }.items():
        left, right = (records(data, section, fields) for data in (english, chinese))
        if section in {"items", "tiers", "recipes"}:
            require(left and right, f"Empty {section} section")
        if left != right:
            sample = next(iter((left - right) or (right - left)))
            raise ValueError(f"{section} differs · {sample[:160]}")
        print(f'{section} {len(english[section])}')

    if "gear" in english or "gear" in chinese:
        routes = ("item", "tier", "accessory", "recipe")
        require(records(english, "equipmentRoutes", routes) == records(chinese, "equipmentRoutes", routes),
                "Equipment recipe stages differ")
        for data in (english, chinese):
            for example in data["gear"]:
                for new, all_known in (("weapons", "allWeapons"), ("accessories", "allAccessories")):
                    require(set(example[new]).issubset(example[all_known]), "Stage-only equipment omitted from full list")
                    for key in (new, all_known):
                        require(len(example[key]) == len(set(example[key])), f"Repeated equipment in {key}")
        require(english["gear"] == chinese["gear"], "Equipment picker examples differ")
        print("equipment routes", len(english["equipmentRoutes"]), "stage examples", len(english["gear"]))

    def pages(data):
        by_type = {case["type"]: case for case in data["guide"]}
        require(len(by_type) == len(data["guide"]) > 0, "Missing or duplicate guide samples")
        return by_type

    en, zh = pages(english), pages(chinese)
    require(en.keys() == zh.keys(), "Guide sample items differ")
    rows = 0
    for item, case in en.items():
        for language in (case, zh[item]):
            require(2 <= len(language["summary"]) <= 6 and language["summary"][-1]["link"] == "SourceDetails",
                    f"Missing or overlong source summary for item {item}")
            require(len(language["full"]) > 1 and language["full"][1]["link"] == "SourceDetails",
                    f"Cannot return to summary for item {item}")
        for page in ("summary", "full", "check", "members"):
            require(guide_links(case, page) == guide_links(zh[item], page), f"Guide link mismatch for {item} / {page}")
            rows += len(case[page])
            for language in (case, zh[item]):
                for row in language[page]:
                    text = row["Text"]
                    require(text.strip() and not re.search(r"Mods\.AE2ForTerraria\.UI\.|\{\d+(?::[^}]+)?\}", text),
                            f"Missing translation or format argument for {item} / {page}")
                    require(row["Quantity"] > 0, f"Invalid amount for {item} / {page}")
        require(case["summary"][0]["Text"] != zh[item]["summary"][0]["Text"],
                f"Guide sample {item} was not translated. Check the server language.")
    cjk = re.compile(r"[\u4e00-\u9fff]")
    # Other mods supply names and condition descriptions. Report these for review without
    # treating any non-English mod content as a missing translation in this project.
    for field in ("name", "reason", "sources"):
        hits = [x["id"] for x in english["items"] if cjk.search(str(x[field]))]
        print(f"English {field} with CJK text · {len(hits)}", ", ".join(hits[:4]))
    print(f"PASS {english['version']} · {len(en)} items · {rows} guide rows per language")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("english", type=Path)
    parser.add_argument("chinese", type=Path)
    args = parser.parse_args()
    try:
        verify(read(args.english), read(args.chinese))
    except (OSError, ValueError, KeyError, IndexError, TypeError) as error:
        parser.error(str(error))
