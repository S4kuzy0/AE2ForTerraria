#!/usr/bin/env python3
"""Read-only verifier for the recorded 0.29.12 AE2-only headless research candidate.
A consistent receipt is not an independent game run or proof of GUI/multiplayer.
No package extraction, game launch, writes, or network calls.
"""
from pathlib import Path
import argparse
import hashlib
import io
import json
import struct
import sys
import zlib

VERSION = "0.29.12"
PIN = "6bad349361d5924426349bc524448d833fbf3a8051a07a02c1ba2252db4afdb8"
MAX_PACKAGE = 64 * 1024**2
MAX_ENTRY = 10 * 1024**2
MAX_INFLATED = 128 * 1024**2


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def load(path):
    require(path.is_file(), "receipt missing: " + path.name)
    require(path.stat().st_size <= 2 * 1024**2, "oversized receipt")
    return json.loads(path.read_text(encoding="utf-8-sig"))


def verify_receipts(root):
    expectation = load(root / "package-verification.json")
    compare = load(root / "bilingual-comparison.json")
    require(expectation["internal_mod_version"] == VERSION and
            expectation["package_sha256"] == PIN and
            expectation["entries_and_lengths_verified"] == 53,
            "unexpected package receipt")
    require(compare["package_sha256"] == PIN and compare["both_gate_true"] is True and
            compare["duplicate_or_failed_suite_count"] == 0 and
            compare["en_pass_count"] == compare["zh_pass_count"] == 1199 and
            compare["no_gui_or_dual_client_or_real_world"] is True,
            "bilingual comparison gate")
    for k in ("stage_id_index_npcs_equal", "item_type_id_tier_multiset_equal",
              "recipe_multisets_equal", "drop_multisets_equal",
              "unverified_goblin_tinkerer_shop_stage",
              "unverified_solar_tablet_earliest_route"):
        require(compare[k] is True, "missing comparison assertion/boundary: " + k)
    for k, n in (("stage_rows_each", 22), ("item_rows_each", 5536),
                 ("unique_item_ids_each", 5530), ("duplicate_rows_each", 6),
                 ("item_tier_rows_missing_or_extra", 0), ("recipe_rows_each", 2952),
                 ("drop_rows_each", 18709)):
        require(type(compare[k]) is int and compare[k] == n, "count mismatch: " + k)
    require(compare["known_tier_rows_each"] + compare["unknown_tier_rows_each"] ==
            compare["item_rows_each"], "item total mismatch")
    for short, lang in (("en", "en-US"), ("zh", "zh-Hans")):
        receipt = load(root / f"receipt-{short}-summary.json")
        require(receipt["actual_loaded_version"] == VERSION and receipt["candidate_hash_after"] == PIN,
                "candidate identity mismatch")
        require(receipt["observed_language_markers"] == [lang], "actual language mismatch")
        require(receipt["gate_pass"] is True and receipt["overall_failure"] is False and
                receipt["fatal"] is False and receipt["failed_suites"] == [] and
                receipt["pass_marker_count"] == receipt["complete_pass_count"] == 1199,
                "incomplete or failed " + lang)
        require(receipt["worlds_after"] == receipt["players_after"] == [] and
                receipt["unexpected_listener_count"] == 0 and
                receipt["stop_reason"] == "regression_complete", "scope/termination mismatch")
        for name, count in (("stage_identity", 8), ("lunar_routes", 14), ("event_routes", 8),
                            ("eclipse_evidence", 2)):
            group = receipt["regression_groups"][name]
            require(group["pass"] is True and len(group["assertions"]) == count and
                    all(v is True for v in group["assertions"].values()),
                    "regression group failed: " + name)
        markers = receipt["eclipse_evidence_actual_markers"]
        require(len(markers) == 15 and len(set(markers)) == 15 and
                receipt["solar_tablet_unproven_tier"] == -1, "eclipse markers/unknown route mismatch")
    return expectation, {"receipt_consistency": True, "en": 1199, "zh": 1199,
                         "scope": compare["scope"], "new_game_test_performed": False,
                         "gui_or_multiplayer_verified": False}


def verify_package(path, expected):
    require(path.is_file(), "candidate package not found")
    require(0 < path.stat().st_size <= MAX_PACKAGE, "package size limit")
    raw = path.read_bytes()
    digest = hashlib.sha256(raw).hexdigest()
    require(digest == PIN, "package SHA-256 differs from the actually tested candidate")
    f = io.BytesIO(raw)

    def read(n):
        require(type(n) is int and n >= 0 and n <= MAX_PACKAGE, "invalid read size")
        b = f.read(n)
        require(len(b) == n, "truncated tmod")
        return b

    def string():
        n = 0
        for i in range(5):
            ch = read(1)[0]
            n |= (ch & 127) << (7*i)
            if not ch & 128:
                require(n <= 1024*1024, "invalid string length")
                return read(n).decode("utf8")
        raise ValueError("invalid 7-bit string prefix")

    def integer():
        return struct.unpack("<i", read(4))[0]

    require(read(4) == b"TMOD", "wrong tmod magic")
    tml = string()
    oldhash = read(20)
    signature = read(256)
    length = integer()
    require(tml == expected["tmod_header_version"], "wrong tML header")
    require(len(raw)-f.tell() == length, "bad container length")
    require(hashlib.sha1(raw[f.tell():]).digest() == oldhash and
            oldhash.hex() == expected["internal_data_sha1_verified"], "container SHA-1 mismatch")
    name, version, count = string(), string(), integer()
    require(name == expected["mod_name"] and version == VERSION and
            count == expected["entries_and_lengths_verified"], "name/version/entry mismatch")
    entries = []
    for _ in range(count):
        n, sz, cs = string(), integer(), integer()
        require(n and 0 <= cs <= sz <= MAX_ENTRY, "illegal entry size")
        entries.append((n, sz, cs))
    require(len({n for n,_,_ in entries}) == count and
            sum(sz for _,sz,_ in entries) <= MAX_INFLATED, "duplicate or oversized entries")
    locale_hashes = {}
    found = set()
    for n, sz, cs in entries:
        data = read(cs)
        if cs != sz:
            d = zlib.decompressobj(wbits=-15)
            data = d.decompress(data, sz + 1)
            require(d.eof and not d.unconsumed_tail and not d.unused_data, "bad deflate record")
        require(len(data) == sz, "entry length mismatch")
        if n == "AE2ForTerraria.dll":
            require(data.startswith(b"MZ"), "bad assembly header")
            found.add(n)
        elif n in ("Info", "icon.png"):
            found.add(n)
        for lang in ("en-US", "zh-Hans"):
            if n == f"Localization/{lang}_Mods.AE2ForTerraria.hjson":
                locale_hashes[lang] = hashlib.sha256(data).hexdigest()
    require(f.tell() == len(raw), "extra package bytes")
    require(found == {"AE2ForTerraria.dll", "Info", "icon.png"}, "missing essential entries")
    require(locale_hashes == expected["localization_exact_byte_hashes"], "locale resources differ")
    require((not any(signature)) == expected["signature_is_zero"], "signature shape differs")
    return {"package_sha256": digest, "version": version, "tml_header": tml,
            "entry_count": count, "locale_sha256_matches": True,
            "package_structure_matches_record": True, "actually_loaded_now": False}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--receipts", type=Path, required=True)
    parser.add_argument("--package", type=Path)
    args = parser.parse_args()
    try:
        expected, result = verify_receipts(args.receipts)
        if args.package:
            result["package"] = verify_package(args.package, expected)
        else:
            result["package"] = "not supplied; actual package bytes not rechecked"
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except (OSError, ValueError, KeyError, TypeError, zlib.error, struct.error) as exc:
        print("BLOCKED/FAIL: " + str(exc), file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
