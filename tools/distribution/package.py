#!/usr/bin/env python3
"""Create a Dalamud repository index and a flat plugin release archive."""
import argparse
import json
import re
import time
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

PLUGIN_FILES = ("Fantasia.dll", "Fantasia.json", "KamiToolKit.dll", "Jint.dll", "Acornima.dll")
LICENSE_FILES = ("LICENSE", "THIRD_PARTY_NOTICES.md")

def main():
    p = argparse.ArgumentParser()
    p.add_argument("--build-dir", type=Path, required=True)
    p.add_argument("--output", type=Path, required=True)
    p.add_argument("--version", required=True)
    p.add_argument("--repo", required=True)
    args = p.parse_args()
    if not re.fullmatch(r"\d+\.\d+\.\d+\.\d+", args.version):
        p.error("version must be a four-component assembly version")
    if not re.fullmatch(r"[\w.-]+/[\w.-]+", args.repo):
        p.error("repo must be owner/name")
    root = Path(__file__).resolve().parents[2]
    for name in PLUGIN_FILES:
        if not (args.build_dir / name).is_file():
            p.error(f"missing build file: {name}")
    manifest = json.loads((args.build_dir / "Fantasia.json").read_text(encoding="utf-8-sig"))
    if manifest.get("InternalName") != "Fantasia" or manifest.get("AssemblyVersion") != args.version:
        p.error("build manifest identity/version mismatch")
    if manifest.get("DalamudApiLevel") != 15:
        p.error("unexpected Dalamud API level; review compatibility before publishing")
    repo_url = f"https://github.com/{args.repo}"
    manifest["RepoUrl"] = repo_url
    args.output.mkdir(parents=True, exist_ok=True)
    icon = (root / "images" / "icon.png").read_bytes()
    if icon[:8] != b'\x89PNG\r\n\x1a\n' or len(icon) < 24:
        p.error("invalid plugin icon PNG")
    width, height = int.from_bytes(icon[16:20], 'big'), int.from_bytes(icon[20:24], 'big')
    if width != height or not 64 <= width <= 512:
        p.error("plugin icon must be square and 64–512 pixels")
    (args.output / "icon.png").write_bytes(icon)
    manifest["IconUrl"] = f"{repo_url}/releases/download/v{args.version}/icon.png"
    archive = args.output / "latest.zip"
    with ZipFile(archive, "w", ZIP_DEFLATED, compresslevel=6) as z:
        for name in PLUGIN_FILES:
            if name == "Fantasia.json":
                z.writestr(name, json.dumps(manifest, ensure_ascii=False, indent=2) + "\n")
            else:
                z.write(args.build_dir / name, name)
        for name in LICENSE_FILES:
            z.write(root / name, name)
        z.write(root / "README-Fantasia.md", "README-Fantasia.md")
    download = f"{repo_url}/releases/download/v{args.version}/latest.zip"
    index = dict(manifest, DownloadLinkInstall=download, DownloadLinkUpdate=download,
                 DownloadLinkTesting=download, IsHide=False, IsTestingExclusive=False,
                 DownloadCount=0, LastUpdate=int(time.time()))
    (args.output / "pluginmaster.json").write_text(json.dumps([index], ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    with ZipFile(archive) as z:
        assert z.testzip() is None
        assert set(z.namelist()) == set(PLUGIN_FILES) | set(LICENSE_FILES) | {"README-Fantasia.md"}
        archive_manifest = json.loads(z.read("Fantasia.json"))
        assert archive_manifest["AssemblyVersion"] == index["AssemblyVersion"]
        assert archive_manifest["IconUrl"] == index["IconUrl"] and index["IconUrl"].endswith("/icon.png")
    print(f"Packaged {args.version}: {archive.stat().st_size} bytes")

if __name__ == "__main__":
    main()

