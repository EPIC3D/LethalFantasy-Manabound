"""Build Manabound and make the release zip: python tools/pack.py

The version comes from [BepInPlugin] in Plugin.cs. An existing or signed zip is never overwritten:
the signature covers exactly that file.
"""
import re
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "src/Manabound"
FOLDER = "BepInEx/plugins/Manabound/"
FILES = [
    SRC / "bin/Release/netstandard2.1/manabound.dll",
    ROOT / "bundles/manabound.bundle",
    SRC / "game-versions.txt",
]

version = re.search(r'Version = "([^"]+)"', (SRC / "Plugin.cs").read_text(encoding="utf-8-sig")).group(1)
if f"<Version>{version}</Version>" not in (SRC / "Manabound.csproj").read_text(encoding="utf-8-sig"):
    sys.exit(f"The version in Manabound.csproj is not {version}")
target = ROOT / f"dist/LethalFantasy-Manabound-{version}.zip"
if target.exists() or target.with_name(target.name + ".sig").exists():
    sys.exit(f"{target} (or its .sig) exists already: raise the version, or delete an unsigned one yourself")

subprocess.run(["dotnet", "build", str(SRC / "Manabound.csproj"), "-c", "Release", "--no-incremental"], check=True)
missing = [str(f) for f in FILES if not f.exists()]
if missing:
    sys.exit(f"Missing: {missing}")
target.parent.mkdir(exist_ok=True)
with zipfile.ZipFile(target, "x", zipfile.ZIP_DEFLATED) as z:
    for f in FILES:
        z.write(f, FOLDER + f.name)
print(target)
