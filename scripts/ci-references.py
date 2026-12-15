"""Prepare a small Steam-sourced reference cache; package only explicit mod files."""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import urllib.request
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
LOCK_FILE = ROOT / "build/reference-lock.json"
BUNDLE = ROOT / ".build/references"
DOCS = ("README.md", "NG-QUICKSTART.md", "INTEGRATION-API.md", "GROUND-ATTACK.md", "SURFACE-M1.md")


def digest(data):
    return hashlib.sha256(data).hexdigest()


def lock():
    data = json.loads(LOCK_FILE.read_text())
    if data["schema"] != 1 or not re.fullmatch(r"[0-9]+", data["server_build_id"]):
        raise ValueError("Invalid reference lock")
    for name in data["game_dlls"] + data["bepinex_dlls"]:
        if Path(name).name != name or not name.endswith(".dll"):
            raise ValueError("Invalid reference filename")
    return data


def download(url):
    with urllib.request.urlopen(url, timeout=120) as response:
        return response.read()


def vdf_value(text, name):
    match = re.search(r'"' + re.escape(name) + r'"\s+"([^"\r\n]+)"', text)
    if not match:
        raise ValueError("Steam manifest missing " + name)
    return match.group(1)


def expected_files(data):
    return ["managed/" + n for n in data["game_dlls"]] + ["bepinex/" + n for n in data["bepinex_dlls"]]


def fetch():
    if sys.platform != "win32":
        raise RuntimeError("Steam reference acquisition uses the Windows dedicated-server build")
    data = lock()
    if BUNDLE.exists():
        raise RuntimeError("Reference destination already exists; verify it or use a new cache revision")
    # Full server contents are temporary. Only the allowlisted compile references survive.
    with tempfile.TemporaryDirectory(prefix="radar-ng-steam-") as temp:
        temp = Path(temp)
        steam = temp / "steamcmd"
        steam.mkdir()
        archive = zipfile.ZipFile(io.BytesIO(download("https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip")))
        for info in archive.infolist():
            destination = (steam / info.filename).resolve()
            if not destination.is_relative_to(steam.resolve()):
                raise ValueError("Unexpected SteamCMD archive path")
        archive.extractall(steam)
        server = temp / "server"
        manifest = server / ("steamapps/appmanifest_" + data["server_app_id"] + ".acf")
        command = [str(steam / "steamcmd.exe"), "+force_install_dir", str(server),
                   "+login", "anonymous", "+app_update", data["server_app_id"], "validate", "+quit"]
        for attempt in range(2):
            # SteamCMD can return an error during its bootstrap update. Installed state
            # and the app manifest, not an ignored exit status, determine success.
            result = subprocess.run(command, cwd=steam, timeout=1200)
            if manifest.exists() and vdf_value(manifest.read_text(), "StateFlags") == "4":
                break
            if attempt == 1:
                raise RuntimeError(f"Steam download incomplete (exit {result.returncode})")
        actual = vdf_value(manifest.read_text(), "buildid")
        if actual != data["server_build_id"]:
            raise RuntimeError(f"Steam serves build {actual}, expected {data['server_build_id']}. "
                               "Review the game update and change build/reference-lock.json; no cache saved.")
        managed = server / "NuclearOptionServer_Data/Managed"
        missing = [name for name in data["game_dlls"] if not (managed / name).is_file()]
        if missing:
            raise RuntimeError("Server lacks required client references: " + ", ".join(missing))
        bep_bytes = download(data["bepinex_url"])
        if digest(bep_bytes) != data["bepinex_sha256"]:
            raise RuntimeError("BepInEx archive checksum mismatch")
        with zipfile.ZipFile(io.BytesIO(bep_bytes)) as bep:
            (BUNDLE / "managed").mkdir(parents=True)
            (BUNDLE / "bepinex").mkdir()
            for name in data["game_dlls"]:
                shutil.copyfile(managed / name, BUNDLE / "managed" / name)
            for name in data["bepinex_dlls"]:
                (BUNDLE / "bepinex" / name).write_bytes(bep.read("BepInEx/core/" + name))
        evidence = {"lock_sha256": digest(LOCK_FILE.read_bytes()), "server_build_id": actual,
                    "files": {name: digest((BUNDLE / name).read_bytes()) for name in expected_files(data)}}
        (BUNDLE / "manifest.json").write_text(json.dumps(evidence, indent=2) + "\n")
    verify()


def verify():
    data = lock()
    evidence = json.loads((BUNDLE / "manifest.json").read_text())
    if evidence["lock_sha256"] != digest(LOCK_FILE.read_bytes()) or evidence["server_build_id"] != data["server_build_id"]:
        raise RuntimeError("Cached references do not match the committed lock")
    files = expected_files(data)
    if set(evidence["files"]) != set(files):
        raise RuntimeError("Unexpected cached reference manifest")
    actual_files = {p.relative_to(BUNDLE).as_posix() for p in BUNDLE.rglob("*") if p.is_file()}
    if actual_files != set(files) | {"manifest.json"}:
        raise RuntimeError("Unexpected files in reference cache")
    for name in files:
        if digest((BUNDLE / name).read_bytes()) != evidence["files"][name]:
            raise RuntimeError("Cached reference checksum mismatch: " + name)
    print(f"Verified {len(files)} reference DLLs, server build {data['server_build_id']}", flush=True)
    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    if summary:
        size = sum((BUNDLE / name).stat().st_size for name in files)
        with open(summary, "a", encoding="utf-8") as stream:
            stream.write(f"\nReferences: NO server build **{data['server_build_id']}**, {len(files)} DLLs, {size / 1048576:.1f} MiB.\n")
    return evidence


def package(tag):
    evidence = verify()
    version = ET.parse(ROOT / "RDA.csproj").findtext(".//Version")
    plugin = re.search(r'public const string Version = "([^"]+)"', (ROOT / "src/Plugin.cs").read_text()).group(1)
    if version != plugin:
        raise RuntimeError("Project and plugin versions disagree")
    if tag and (not re.fullmatch(r"v\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?", tag) or tag[1:].split("-")[0] != version):
        raise RuntimeError(f"Release tag {tag!r} must match project/plugin version {version}")
    commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    name = tag or "ci-" + commit[:8]
    output = ROOT / "dist"
    output.mkdir(exist_ok=True)
    metadata = {"version": version, "tag": tag or None, "commit": commit,
                "game_references": evidence, "game_binaries_included": False}
    contents = {"RDA.dll": (ROOT / "bin/Release/RDA.dll").read_bytes()}
    contents.update({doc: (ROOT / doc).read_bytes() for doc in DOCS})
    contents["build-info.json"] = (json.dumps(metadata, indent=2) + "\n").encode()
    contents["SHA256SUMS"] = "".join(f"{digest(value)}  {key}\n" for key, value in sorted(contents.items())).encode()
    destination = output / f"RADAR-NG-{name}.zip"
    with zipfile.ZipFile(destination, "w", zipfile.ZIP_DEFLATED) as archive:
        for filename, body in contents.items():
            archive.writestr(filename, body)
    # No recursive output-directory uploads: only this explicit plugin/docs package.
    with zipfile.ZipFile(destination) as archive:
        if {n for n in archive.namelist() if n.lower().endswith(".dll")} != {"RDA.dll"}:
            raise RuntimeError("Release contains an unexpected DLL")
    destination.with_suffix(".zip.sha256").write_text(f"{digest(destination.read_bytes())}  {destination.name}\n")
    print("Packaged " + str(destination), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=["fetch", "verify", "package"])
    parser.add_argument("--tag", default="")
    args = parser.parse_args()
    if args.command == "fetch":
        fetch()
    elif args.command == "verify":
        verify()
    else:
        package(args.tag)
