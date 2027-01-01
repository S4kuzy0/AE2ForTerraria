"""Read-only review-build identity and raw source export. Never starts tModLoader."""
from __future__ import annotations
import argparse
import hashlib
import io
import json
from pathlib import Path, PurePosixPath
import re
import subprocess
import sys

MOD = "AE2ForTerraria"
MAX_SOURCE = 32 * 1024 * 1024
MAX_FILE = 10 * 1024 * 1024
PROFILE = "review-build-only-25cpu-3gib-480s"


def need(ok, reason):
    if not ok:
        raise ValueError(reason)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def json_digest(value):
    return digest(json.dumps(value, sort_keys=True, separators=(",", ":"),
                             ensure_ascii=True).encode("ascii"))


def file_digest(path):
    hashed = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            hashed.update(chunk)
    return hashed.hexdigest()


def valid_sha(value, size=64):
    return isinstance(value, str) and re.fullmatch("[0-9a-f]{" + str(size) + "}", value) is not None


def relative_parts(rel):
    need(isinstance(rel, str) and rel and chr(92) not in rel and ":" not in rel, "unsafe path")
    name = PurePosixPath(rel)
    need(not name.is_absolute() and name.as_posix() == rel and ".." not in name.parts,
         "noncanonical path")
    need(all(not p.endswith((".", " ")) and not re.fullmatch(
        r"(?i)(con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\..*)?", p) for p in name.parts),
         "unsafe Windows component")
    return name.parts


def safe(root, rel):
    target = root.joinpath(*relative_parts(rel))
    need(target.resolve().is_relative_to(root.resolve()), "path escaped source root")
    return target


def declared_version(content):
    text = content.decode("utf-8-sig")
    matches = re.findall(r"(?m)^version[ \t]*=[ \t]*([^\r\n]+)", text)
    need(len(matches) == 1, "build.txt must declare exactly one version")
    value = matches[0].strip()
    need(re.fullmatch(r"[0-9]{1,8}(?:\.[0-9]{1,8}){1,3}", value) is not None,
         "invalid source version")
    return value


def read_source(repo, commit):
    """Read verified raw Git blob bytes, not checkout or git archive filters."""
    need(valid_sha(commit, 40), "commit must be a full SHA")
    command = ["git", "-C", str(repo)]
    kind = subprocess.check_output(command + ["cat-file", "-t", commit], timeout=15).strip()
    need(kind == b"commit", "not a commit")
    listing = subprocess.check_output(
        command + ["ls-tree", "-r", "-l", "-z", commit, "--", MOD], timeout=15
    )
    rows = []
    total = 0
    for row in listing.split(b"\0"):
        if not row:
            continue
        metadata, rel = row.split(b"\t", 1)
        mode, kind, oid, size = metadata.decode("ascii").split()
        rel = rel.decode("utf-8")
        need(rel.startswith(MOD + "/") and mode == "100644" and kind == "blob"
             and valid_sha(oid, 40), "unexpected tracked source mode or path")
        relative_parts(rel)
        length = int(size)
        total += length
        need(0 <= length <= MAX_FILE and total <= MAX_SOURCE, "source budget exceeded")
        rows.append((rel, oid, length))
    need(rows and len(rows) == len(set(rel.casefold() for rel, _, _ in rows)),
         "empty source or case-fold collision")
    request = "".join(oid + "\n" for _, oid, _ in rows).encode("ascii")
    result = subprocess.run(command + ["cat-file", "--batch"], input=request,
                            capture_output=True, check=True, timeout=60)
    stream = io.BytesIO(result.stdout)
    contents = {}
    files = {}
    for rel, oid, size in rows:
        header = stream.readline().decode("ascii").split()
        need(header == [oid, "blob", str(size)], "raw Git object header mismatch")
        raw = stream.read(size)
        need(len(raw) == size and stream.read(1) == b"\n", "truncated Git blob")
        need(hashlib.sha1(b"blob " + str(size).encode("ascii") + b"\0" + raw).hexdigest() == oid,
             "raw Git blob digest mismatch")
        contents[rel] = raw
        files[rel] = {"git_blob": oid, "sha256": digest(raw), "bytes": size}
    need(not stream.read(1), "unexpected Git blob data")
    version_path = MOD + "/build.txt"
    need(version_path in contents, "missing build.txt")
    manifest = {"format": "ae2-review-source-v1", "source_commit": commit,
                "source_declared_version": declared_version(contents[version_path]),
                "files": files}
    return manifest, contents


def export_source(destination, contents):
    destination.mkdir(parents=True, exist_ok=False)
    for rel, raw in contents.items():
        path = safe(destination, rel)
        path.parent.mkdir(parents=True, exist_ok=True)
        with path.open("xb") as output:
            output.write(raw)


def verify_export(destination, manifest):
    for rel, expected in manifest["files"].items():
        path = safe(destination, rel)
        need(path.is_file() and not path.is_symlink()
             and path.stat().st_size == expected["bytes"]
             and file_digest(path) == expected["sha256"], "tracked exported source changed")


def read_runtime_manifest(document):
    data = document.get("runtime_file_sha256")
    need(isinstance(data, dict) and data, "runtime inputs missing")
    for rel, hexdigest in data.items():
        relative_parts(rel)
        need(valid_sha(hexdigest), "invalid runtime input fingerprint")
    need(len(data) == len({p.casefold() for p in data}), "runtime case-fold collision")
    for required in ("dotnet/dotnet.exe", "tModLoader.dll", "tMLMod.targets"):
        need(required in data, "runtime mandatory pin missing")
    return data


def make_identity(manifest, runtime, tml_version, runner_sha):
    need(valid_sha(runner_sha) and re.fullmatch(r"[0-9]+(?:\.[0-9]+){1,3}", tml_version),
         "invalid runner/runtime identity")
    identity = {"format": "ae2-exact-build-input-v1", "profile": PROFILE,
                "source_commit": manifest["source_commit"],
                "source_declared_version": manifest["source_declared_version"],
                "source_manifest_sha256": json_digest(manifest),
                "source_files": len(manifest["files"]),
                "runtime_manifest_sha256": json_digest(runtime), "runtime_files": len(runtime),
                "tml_version": tml_version, "runner_sha256": runner_sha}
    return identity


def reuse_decision(identity, receipt, package):
    """Reuse only an identical build-only receipt and unchanged artifact; still REVIEW."""
    try:
        need(receipt.get("identity") == identity and receipt.get("build_key") == json_digest(identity),
             "different or missing build input identity")
        for field in ("source_declared_version", "isolated_build_version", "internal_mod_version"):
            need(receipt.get(field) == identity["source_declared_version"], "version mismatch or override")
        need(receipt.get("source_commit") == identity["source_commit"] and receipt.get("version_override") is False,
             "unbound source or version override")
        need(receipt.get("tml_header") == identity["tml_version"] and
             receipt.get("actual_game_loaded") is False and receipt.get("public_release") is False
             and receipt.get("no_production_install") is True, "receipt boundary mismatch")
        need(receipt.get("process", {}).get("state") == "exited" and
             receipt.get("process", {}).get("exit_code") == 0, "no successful build")
        need(package.is_file() and not package.is_symlink() and
             package.stat().st_size == receipt.get("bytes") and
             file_digest(package) == receipt.get("package_sha256"), "artifact missing or changed")
        return {"state": "REUSABLE_BUILD_ONLY", "release_status": "REVIEW_GAME_NOT_RUN"}
    except (ValueError, OSError, TypeError, AttributeError) as error:
        return {"state": "BUILD_REQUIRED", "reason": str(error), "release_status": "REVIEW"}


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--repo", type=Path, default=Path(__file__).resolve().parents[1])
    p.add_argument("--commit", required=True)
    p.add_argument("--runtime-inputs", type=Path, required=True)
    p.add_argument("--tml-version", required=True)
    p.add_argument("--runner-sha256", required=True)
    p.add_argument("--export", type=Path, help="new source directory, no override")
    p.add_argument("--reuse-receipt", type=Path)
    p.add_argument("--package", type=Path)
    p.add_argument("--expect-receipt-sha256", help="previously anchored review receipt hash")
    args = p.parse_args(argv)
    try:
        need(bool(args.reuse_receipt) == bool(args.package) == bool(args.expect_receipt_sha256),
             "reuse requires receipt, pinned receipt digest, and package")
        manifest, contents = read_source(args.repo, args.commit)
        runtime = read_runtime_manifest(json.loads(args.runtime_inputs.read_text(encoding="utf-8-sig")))
        identity = make_identity(manifest, runtime, args.tml_version, args.runner_sha256)
        result = {"identity": identity, "build_key": json_digest(identity),
                  "will_build": False, "game_load": False, "release_status": "REVIEW"}
        if args.reuse_receipt:
            need(valid_sha(args.expect_receipt_sha256) and
                 file_digest(args.reuse_receipt) == args.expect_receipt_sha256, "review receipt digest mismatch")
            receipt = json.loads(args.reuse_receipt.read_text(encoding="utf-8-sig"))
            result["reuse"] = reuse_decision(identity, receipt, args.package)
        if args.export:
            need(result.get("reuse", {}).get("state") != "REUSABLE_BUILD_ONLY",
                 "identical verified build can be reused; no export required")
            export_source(args.export, contents)
            verify_export(args.export, manifest)
            result["exported_files"] = len(contents)
        print(json.dumps(result, sort_keys=True))
        return 0
    except (ValueError, OSError, UnicodeError, subprocess.SubprocessError) as error:
        print(json.dumps({"status": "BLOCK", "error": str(error)}), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
