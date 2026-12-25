"""Builds the release and writes what Dalamud downloads: dist/MitRhythm.zip and repo.json.

    python Tools/publish.py 0.1.1.0     sets the version, builds, and writes both files
    python Tools/publish.py             the same, with the version as it is

Commit and push afterwards: .github/workflows/release.yml then puts the zip in a GitHub release,
which is where players download it from (GitHub counts those downloads).
Dalamud only offers an update when the version is higher.
"""
import json
import re
import shutil
import subprocess
import sys
import time
import urllib.request
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PROJECT = ROOT / "MitRhythm/MitRhythm.csproj"
REPO = "BeirutaNa1na/MitRhythm"


def downloads():
    """Downloads of all releases so far, shown in Dalamud's plugin installer. Keeps the last number if GitHub can't be reached."""
    try:
        with urllib.request.urlopen(f"https://api.github.com/repos/{REPO}/releases?per_page=100", timeout=10) as r:
            return sum(a["download_count"] for release in json.load(r) for a in release["assets"])
    except OSError as e:
        print(f"Couldn't get the download count: {e}")
        return json.loads((ROOT / "repo.json").read_text(encoding="utf-8"))[0]["DownloadCount"]


def main():
    if len(sys.argv) > 1:
        version = sys.argv[1]
        if not re.fullmatch(r"\d+\.\d+\.\d+\.\d+", version):
            sys.exit("The version needs four numbers, such as 0.1.1.0.")
        text = PROJECT.read_text(encoding="utf-8")
        PROJECT.write_text(re.sub(r"<Version>.*?</Version>", f"<Version>{version}</Version>", text), encoding="utf-8", newline="\n")

    out = ROOT / "bin/MitRhythm/Release"
    shutil.rmtree(out, ignore_errors=True)
    subprocess.run(["dotnet", "build", "MitRhythm.sln", "-c", "Release", "-nologo", "-v", "q"], cwd=ROOT, check=True)
    package = out / "MitRhythm/latest.zip"
    with zipfile.ZipFile(package) as z:
        manifest = json.loads(z.read("MitRhythm.json").decode("utf-8-sig"))
        names = [n.replace("\\", "/") for n in z.namelist()]
        if "MitRhythm.dll" not in names or not any(n.endswith("timeline.csv") for n in names):
            sys.exit("The package has no plugin or no timelines in it.")
        if any(str(Path.home()).encode(e) in z.read(n) for n in z.namelist() for e in ("utf-8", "utf-16-le")):
            sys.exit("The package has this PC's user folder in it.")

    (ROOT / "dist").mkdir(exist_ok=True)
    shutil.copyfile(package, ROOT / "dist/MitRhythm.zip")
    link = f"https://github.com/{REPO}/releases/download/v{manifest['AssemblyVersion']}/MitRhythm.zip"
    manifest |= {"IsHide": False, "IsTestingExclusive": False, "LastUpdate": int(time.time()), "DownloadCount": downloads(),
                 "DownloadLinkInstall": link, "DownloadLinkUpdate": link, "DownloadLinkTesting": link}
    (ROOT / "repo.json").write_text(json.dumps([manifest], indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"MitRhythm {manifest['AssemblyVersion']}: {package.stat().st_size // 1024} KB, {len(names)} files. Commit and push to publish it.")


main()
