"""No-game synthetic source-identity and reuse contracts."""
from pathlib import Path
import subprocess
import tempfile
import unittest
import review_build_inputs as gate


class BuildInputsTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.repo = self.root / "repo"
        self.repo.mkdir()

    def git(self, *args):
        return subprocess.check_output(["git", "-C", str(self.repo), *args],
                                       stderr=subprocess.DEVNULL, timeout=20)

    def fixture(self):
        self.git("init")
        self.git("config", "user.name", "Fixture")
        self.git("config", "user.email", "fixture@example.invalid")
        self.git("config", "core.autocrlf", "false")
        mod = self.repo / gate.MOD
        mod.mkdir()
        (mod/"build.txt").write_bytes(b"version = 0.29.7\nside = fixture\n")
        (mod/"fixture.txt").write_bytes(b"synthetic LF\n")
        self.git("add", gate.MOD)
        self.git("commit", "-m", "synthetic fixture")
        sha = self.git("rev-parse", "HEAD").decode().strip()
        return sha

    @staticmethod
    def runtime():
        return {name: str(i)*64 for i, name in enumerate(
            ("dotnet/dotnet.exe","tModLoader.dll","tMLMod.targets"), 1)}

    def test_raw_commit_ignores_dirty_checkout_and_untracked_files(self):
        sha = self.fixture()
        mod = self.repo / gate.MOD
        (mod/"build.txt").write_bytes(b"version = 9.9.9\r\n")
        (mod/"fixture.txt").write_bytes(b"changed checkout\r\n")
        (mod/"untracked.txt").write_bytes(b"not part of commit")
        manifest, data = gate.read_source(self.repo, sha)
        self.assertEqual(manifest["source_declared_version"], "0.29.7")
        self.assertEqual(data[gate.MOD+"/fixture.txt"], b"synthetic LF\n")
        self.assertNotIn(gate.MOD+"/untracked.txt",data)
        out = self.root/"export"
        gate.export_source(out, data)
        gate.verify_export(out, manifest)
        with self.assertRaises(FileExistsError):
            gate.export_source(out, data)
        (out/gate.MOD/"build.txt").write_bytes(b"version = 0.29.13\n")
        with self.assertRaisesRegex(ValueError,"tracked exported source changed"):
            gate.verify_export(out,manifest)

    def test_version_must_have_single_exact_source_declaration(self):
        for raw in (b"version = 0.1\nversion = 0.2\n",b"version = invalid\n",b"no version"):
            with self.subTest(raw=raw),self.assertRaises(ValueError):
                gate.declared_version(raw)
        self.assertEqual(gate.declared_version(b"version = 0.29.7\r\n"),"0.29.7")

    def test_changed_runtime_source_and_runner_invalidate_identity(self):
        sha = self.fixture()
        manifest, _ = gate.read_source(self.repo,sha)
        runtime=self.runtime()
        a=gate.make_identity(manifest,runtime,"2026.10.3.1","f"*64)
        for m,r,runner in ((manifest,runtime|{"tModLoader.dll":"9"*64},"f"*64),
                            (manifest|{"source_declared_version":"0.29.8"},runtime,"f"*64),
                            (manifest,runtime,"e"*64)):
            self.assertNotEqual(gate.json_digest(a),gate.json_digest(gate.make_identity(m,r,"2026.10.3.1",runner)))

    def test_cache_reuse_never_accepts_override_missing_evidence_or_changed_artifact(self):
        sha=self.fixture()
        manifest,_=gate.read_source(self.repo,sha)
        identity=gate.make_identity(manifest,self.runtime(),"2026.10.3.1","f"*64)
        pkg=self.root/"fixture.tmod"
        # Opaque fixture bytes: this test checks cache provenance, not TMOD format.
        pkg.write_bytes(b"synthetic build bytes")
        receipt={"identity":identity,"build_key":gate.json_digest(identity),
                 "source_commit":sha,"source_declared_version":"0.29.7",
                 "isolated_build_version":"0.29.7","internal_mod_version":"0.29.7",
                 "version_override":False,"tml_header":"2026.10.3.1",
                 "actual_game_loaded":False,"public_release":False,"no_production_install":True,
                 "process":{"state":"exited","exit_code":0},
                 "package_sha256":gate.file_digest(pkg),"bytes":pkg.stat().st_size}
        self.assertEqual(gate.reuse_decision(identity,receipt,pkg)["state"],"REUSABLE_BUILD_ONLY")
        for changes in ({"version_override":True},{"isolated_build_version":"0.29.13"},
                        {"identity":{}},{"actual_game_loaded":True},
                        {"process":{"state":"deadline","exit_code":1}},{"build_key":"bad"}):
            with self.subTest(changes=changes):
                self.assertEqual(gate.reuse_decision(identity,receipt|changes,pkg)["state"],"BUILD_REQUIRED")
        pkg.write_bytes(b"tampered synthetic fixture")
        self.assertEqual(gate.reuse_decision(identity,receipt,pkg)["state"],"BUILD_REQUIRED")

    def test_runtime_manifest_rejects_unsafe_path_and_duplicate_case(self):
        self.assertEqual(gate.read_runtime_manifest({"runtime_file_sha256":self.runtime()}),self.runtime())
        for name in ("../bad.dll","DOTNET/dotnet.exe","a\\b.dll","NUL"):
            with self.subTest(name=name),self.assertRaises(ValueError):
                gate.read_runtime_manifest({"runtime_file_sha256":self.runtime()|{name:"a"*64}})
