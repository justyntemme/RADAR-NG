import importlib.util
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest import mock
import zipfile

SPEC = importlib.util.spec_from_file_location("ci_references", Path(__file__).resolve().parents[1] / "scripts/ci-references.py")
CI = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(CI)


class ReferencePackagingTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        root = Path(self.temp.name)
        self.patchers = [mock.patch.object(CI, "ROOT", root),
                         mock.patch.object(CI, "LOCK_FILE", root / "lock.json"),
                         mock.patch.object(CI, "BUNDLE", root / "references"),
                         mock.patch.dict(os.environ, {"GITHUB_STEP_SUMMARY": ""})]
        for patcher in self.patchers:
            patcher.start()
            self.addCleanup(patcher.stop)
        self.data = {"schema": 1, "server_build_id": "123", "game_dlls": ["Assembly-CSharp.dll"], "bepinex_dlls": ["BepInEx.dll"]}
        CI.LOCK_FILE.write_text(json.dumps(self.data))
        files = CI.expected_files(self.data)
        for file in files:
            path = CI.BUNDLE / file
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(b"reference fixture")
        evidence = {"lock_sha256": CI.digest(CI.LOCK_FILE.read_bytes()), "server_build_id": "123",
                    "files": {file: CI.digest((CI.BUNDLE / file).read_bytes()) for file in files}}
        (CI.BUNDLE / "manifest.json").write_text(json.dumps(evidence))

    def test_modified_cached_dll_is_rejected(self):
        CI.verify()
        (CI.BUNDLE / "managed/Assembly-CSharp.dll").write_bytes(b"changed")
        with self.assertRaisesRegex(RuntimeError, "checksum mismatch"):
            CI.verify()

    def test_changed_lock_cannot_reuse_old_bundle(self):
        self.data["server_build_id"] = "124"
        CI.LOCK_FILE.write_text(json.dumps(self.data))
        with self.assertRaisesRegex(RuntimeError, "committed lock"):
            CI.verify()

    def test_unexpected_cached_files_are_rejected(self):
        (CI.BUNDLE / "game.exe").write_bytes(b"unwanted")
        with self.assertRaisesRegex(RuntimeError, "Unexpected files"):
            CI.verify()

    def package_fixture(self):
        (CI.ROOT / "src").mkdir()
        (CI.ROOT / "src/Plugin.cs").write_text('public const string Version = "0.2.0";')
        (CI.ROOT / "RDA.csproj").write_text('<Project><PropertyGroup><Version>0.2.0</Version></PropertyGroup></Project>')
        (CI.ROOT / "bin/Release").mkdir(parents=True)
        (CI.ROOT / "bin/Release/RDA.dll").write_bytes(b"our plugin fixture")
        (CI.ROOT / "bin/Release/Assembly-CSharp.dll").write_bytes(b"accidental copy-local reference")
        for doc in CI.DOCS:
            (CI.ROOT / doc).write_text("Documentation")

    def test_package_never_sweeps_up_other_dlls(self):
        self.package_fixture()
        with mock.patch.object(CI.subprocess, "check_output", return_value="a" * 40):
            CI.package("v0.2.0-test")
        path = CI.ROOT / "dist/RADAR-NG-v0.2.0-test.zip"
        with zipfile.ZipFile(path) as archive:
            self.assertEqual([n for n in archive.namelist() if n.endswith(".dll")], ["RDA.dll"])
            for line in archive.read("SHA256SUMS").decode().splitlines():
                checksum, filename = line.split("  ", 1)
                self.assertEqual(checksum, CI.digest(archive.read(filename)))

    def test_wrong_release_version_is_rejected(self):
        self.package_fixture()
        with self.assertRaisesRegex(RuntimeError, "must match"):
            CI.package("v0.3.0")

    def test_steam_manifest_requires_explicit_build(self):
        self.assertEqual(CI.vdf_value('"AppState" { "buildid" "123" }', "buildid"), "123")
        with self.assertRaises(ValueError):
            CI.vdf_value('"AppState" {}', "buildid")


if __name__ == "__main__":
    unittest.main()
