"""Check tModLoader translation paths, composite format arguments and UI references."""
from pathlib import Path
import re
import sys

import hjson


ROOT = Path(__file__).resolve().parents[1] / "AE2ForTerraria"
CULTURES = ("en-US", "zh-Hans")
# Skip string literals and comments when locating a call in C# source.
SOURCE_TOKEN = re.compile(
    r'//[^\n]*|/\*.*?\*/|"""[\s\S]*?"""|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|'
    r"'(?:\\.|[^'\\])*'|\bModText\s*\.\s*(?P<method>Get|Safe|Format)\s*\(\s*",
    re.DOTALL,
)
KEY_ARGUMENT = re.compile(r'"(?P<key>\w+)"\s*(?P<end>[,+])')
STRING_ARGUMENT = re.compile(r'\s*"((?:\\.|[^"\\])*)"\s*[,)]')
FORMAT_TOKEN = re.compile(
    r"\{\{|\}\}|\{\$[\w.]+\}|\{(?P<index>[0-9]+)(?:\s*,\s*-?[0-9]+)?(?::[^{}]*)?\}|[{}]"
)


def arguments(text, *, strict=False):
    indices = set()
    for token in FORMAT_TOKEN.finditer(text):
        if token["index"] is not None:
            indices.add(int(token["index"]))
        elif strict and token[0] in ("{", "}"):
            raise ValueError(f"invalid composite format near {text[token.start():token.start() + 16]!r}")
    return indices


def unique_keys(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate HJSON key: {key}")
        result[key] = value
    return result


def leaves(tree, prefix=()):
    for key, value in tree.items():
        path = (*prefix, key)
        if isinstance(value, dict):
            yield from leaves(value, path)
        elif isinstance(value, str):
            yield path, value
        else:
            raise ValueError(f"{'.'.join(path)} must be a text value")


def check(root):
    catalogs = {}
    for culture in CULTURES:
        path = root / "Localization" / f"{culture}_Mods.AE2ForTerraria.hjson"
        try:
            tree = hjson.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=unique_keys)
            catalogs[culture] = dict(leaves(tree))
        except (ValueError, OSError) as error:
            raise ValueError(f"{path.name}: {error}") from error

    referenced, prefixes, dynamic = set(), set(), set()
    expected_formats = {}
    sources = [file.read_text(encoding="utf-8-sig") for file in sorted(root.rglob("*.cs"))
               if not {"bin", "obj"}.intersection(file.relative_to(root).parts)]
    for source in sources:
        for token in SOURCE_TOKEN.finditer(source):
            if not token["method"]:
                continue
            match = KEY_ARGUMENT.match(source, token.end())
            if not match:
                dynamic.add(source[token.end():].split(",", 1)[0].strip())
                continue
            key = match["key"]
            if match["end"] == "+":
                prefixes.add(key)
                if key == "Vanilla_":
                    referenced.update(key + stage for stage in re.findall(r'new\s+Checkpoint\s*\(\s*"(\w+)"', source))
                continue
            referenced.add(key)
            if token["method"] == "Format":
                fallback = STRING_ARGUMENT.match(source, match.end())
                expected_formats.setdefault(key, set())
                if fallback:
                    expected_formats[key].add(frozenset(arguments(fallback[1], strict=True)))

    # The partition editor accepts a key via an initializer, including its default.
    if "HintKey" in dynamic:
        for source in sources:
            referenced.update(re.findall(r'\bHintKey\s*=\s*"(\w+)"', source))

    errors = []
    all_paths = set.union(*(set(table) for table in catalogs.values()))
    for culture, table in catalogs.items():
        ui = {path[1] for path in table if len(path) == 2 and path[0] == "UI"}
        print(f"{culture}: {len(table)} translation paths, {len(ui)} UI keys")
        errors.extend(f"{culture}: missing {'.'.join(path)}" for path in sorted(all_paths - table.keys()))
        errors.extend(f"{culture}: code references missing UI.{key}" for key in sorted(referenced - ui))
        errors.extend(f"{culture}: no UI key with dynamic prefix {prefix}" for prefix in sorted(prefixes)
                      if not any(key.startswith(prefix) for key in ui))

    first, second = CULTURES
    for path in sorted(catalogs[first].keys() & catalogs[second].keys()):
        formats = expected_formats.get(path[1]) if len(path) == 2 and path[0] == "UI" else None
        try:
            en, zh = (arguments(catalogs[c][path], strict=formats is not None) for c in CULTURES)
        except ValueError as error:
            errors.append(f"{'.'.join(path)}: {error}")
            continue
        if en != zh:
            errors.append(f"{'.'.join(path)}: format indices differ, {first} {sorted(en)}, {second} {sorted(zh)}")
        elif formats and any(indices != en for indices in formats):
            errors.append(f"{'.'.join(path)}: indices {sorted(en)} differ from the C# fallback")

    print(f"{len(referenced)} referenced UI keys; dynamic prefixes: {', '.join(sorted(prefixes)) or 'none'};"
          f" variable expressions: {', '.join(sorted(dynamic)) or 'none'}")
    for error in errors:
        print(error, file=sys.stderr)
    return not errors


if __name__ == "__main__":
    try:
        sys.exit(0 if check(ROOT) else 1)
    except ValueError as error:
        sys.exit(str(error))
