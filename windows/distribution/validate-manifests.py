"""Checks the manifests New-DistributionManifests.ps1 wrote, against the official JSON schemas.

    python -I validate-manifests.py --manifests <OutputDir> --version 0.3.0 [--sums SHA256SUMS.txt]

<OutputDir> is the folder with winget/ and scoop/. The schemas are the official ones, vendored in
schemas/ (winget-cli schemas/JSON/manifests/v1.9.0 and ScoopInstaller/Scoop schema.json), so the check
needs no network. Besides the schemas it checks what the schemas cannot: one package id and version
in every file, the release URLs, the hashes against SHA256SUMS.txt, and the Scoop checkver regex.
Needs PyYAML and jsonschema. Exits 1 on any problem.
"""

import argparse
import json
import re
import sys
from pathlib import Path

import jsonschema
import yaml

HERE = Path(__file__).resolve().parent
SCHEMAS = HERE / "schemas"
PACKAGE_ID = "KaruneshPalekar.DevSweep"
PRODUCT_CODE = "{3F6C7A52-8B1E-4D5A-9C3E-6D1F0A7B2E94}_is1"
REPO = "https://github.com/karuneshpalekar/DevSweep"

problems = []


def check(ok, message):
    if ok:
        print(f"  ok    {message}")
    else:
        print(f"  FAIL  {message}")
        problems.append(message)


def schema_errors(document, schema_file):
    schema = json.loads((SCHEMAS / schema_file).read_text(encoding="utf-8"))
    validator = jsonschema.Draft7Validator(schema)
    return sorted(validator.iter_errors(document), key=lambda e: list(e.path))


def read_sums(path):
    sums = {}
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        m = re.match(r"^\s*([0-9A-Fa-f]{64})\s+\*?(.+?)\s*$", line)
        if m:
            sums[m.group(2)] = m.group(1).lower()
    return sums


def check_winget(root, version, sums):
    print("winget")
    folder = root / "winget" / "manifests" / PACKAGE_ID[0].lower() / Path(*PACKAGE_ID.split(".")) / version
    check(folder.is_dir(), f"folder {folder.relative_to(root)}")
    files = {
        "version": (folder / f"{PACKAGE_ID}.yaml", "manifest.version.1.9.0.json"),
        "installer": (folder / f"{PACKAGE_ID}.installer.yaml", "manifest.installer.1.9.0.json"),
        "defaultLocale": (folder / f"{PACKAGE_ID}.locale.en-US.yaml", "manifest.defaultLocale.1.9.0.json"),
    }
    present = sorted(p.name for p in folder.glob("*.yaml")) if folder.is_dir() else []
    check(present == sorted(f.name for f, _ in files.values()), f"exactly three manifest files ({', '.join(present)})")
    docs = {}
    for kind, (path, schema) in files.items():
        if not path.is_file():
            check(False, f"{path.name} exists")
            continue
        raw = path.read_bytes()
        check(not raw.startswith(b"\xef\xbb\xbf") and b"\r\n" not in raw, f"{path.name}: UTF-8 without BOM, LF line ends")
        # BaseLoader keeps every scalar a string, as winget reads them (no 1.10 -> 1.1 surprises).
        doc = yaml.load(raw.decode("utf-8"), Loader=yaml.BaseLoader)
        docs[kind] = doc
        errors = schema_errors(doc, schema)
        for e in errors:
            print(f"        {path.name}: {'/'.join(map(str, e.path)) or '(root)'}: {e.message}")
        check(not errors, f"{path.name}: valid against {schema}")
        check(doc.get("PackageIdentifier") == PACKAGE_ID, f"{path.name}: PackageIdentifier {PACKAGE_ID}")
        check(doc.get("PackageVersion") == version, f"{path.name}: PackageVersion {version}")
        check(doc.get("ManifestType") == kind and doc.get("ManifestVersion") == "1.9.0", f"{path.name}: ManifestType {kind}, 1.9.0")

    inst = docs.get("installer")
    if inst:
        installers = inst.get("Installers", [])
        check(len(installers) == 1, "one installer")
        if installers:
            i = installers[0]
            setup = f"DevSweep-{version}-win-x64-setup.exe"
            check(i.get("InstallerUrl") == f"{REPO}/releases/download/windows-v{version}/{setup}", f"InstallerUrl is the windows-v{version} release's {setup}")
            check(i.get("Architecture") == "x64", "Architecture x64")
            sha = i.get("InstallerSha256", "")
            check(re.fullmatch(r"[0-9A-F]{64}", sha) is not None, "InstallerSha256 is 64 upper-case hex digits")
            if sums is not None:
                check(sha.lower() == sums.get(setup), f"InstallerSha256 matches SHA256SUMS.txt ({setup})")
        check(inst.get("InstallerType") == "inno" and inst.get("Scope") == "user", "InstallerType inno, Scope user")
        check(inst.get("ProductCode") == PRODUCT_CODE, f"ProductCode {PRODUCT_CODE}")
        check(inst.get("Commands") == ["devsweep"], "Commands: devsweep (Setup puts it on the user PATH)")
        entries = inst.get("AppsAndFeaturesEntries") or [{}]
        check(entries[0].get("DisplayVersion") == version and entries[0].get("ProductCode") == PRODUCT_CODE, "AppsAndFeaturesEntries: version and product code")
    loc = docs.get("defaultLocale")
    if loc:
        check(loc.get("ReleaseNotesUrl") == f"{REPO}/releases/tag/windows-v{version}", "ReleaseNotesUrl points at the release")
    ver = docs.get("version")
    if ver:
        check(ver.get("DefaultLocale") == "en-US", "DefaultLocale en-US")


def check_scoop(root, version, sums):
    print("Scoop")
    path = root / "scoop" / "devsweep.json"
    if not path.is_file():
        check(False, "scoop/devsweep.json exists")
        return
    doc = json.loads(path.read_text(encoding="utf-8"))
    check(True, "devsweep.json parses as JSON")
    errors = schema_errors(doc, "scoop.schema.json")
    for e in errors:
        print(f"        devsweep.json: {'/'.join(map(str, e.path)) or '(root)'}: {e.message}")
    check(not errors, "devsweep.json: valid against Scoop's schema.json")
    check(doc.get("version") == version, f"version {version}")
    x64 = doc.get("architecture", {}).get("64bit", {})
    portable = f"DevSweep-{version}-win-x64-portable.zip"
    check(x64.get("url") == f"{REPO}/releases/download/windows-v{version}/{portable}", f"url is the windows-v{version} release's {portable}")
    check(x64.get("extract_dir") == f"DevSweep-{version}-portable", "extract_dir is the portable zip's top folder")
    check(re.fullmatch(r"[0-9a-f]{64}", x64.get("hash", "")) is not None, "hash is 64 lower-case hex digits")
    if sums is not None:
        check(x64.get("hash") == sums.get(portable), f"hash matches SHA256SUMS.txt ({portable})")
    check(doc.get("bin") == "scripts\\devsweep.exe", "bin scripts\\devsweep.exe (the shim is devsweep)")
    check(doc.get("shortcuts") == [["DevSweep.exe", "DevSweep"]], "Start Menu shortcut DevSweep")
    check("persist" not in doc, "no persist (settings live in %LOCALAPPDATA%\\DevSweep)")
    regex = re.compile(doc.get("checkver", {}).get("regex", "^$"))
    sample = '[{"tag_name": "v0.9.0"}, {"tag_name": "windows-v0.3.1-rc.1"}, {"tag_name":"windows-v0.3.0"}, {"tag_name": "windows-v0.2.0"}]'
    m = regex.search(sample)
    check(m is not None and m.group(1) == "0.3.0", "checkver takes the newest windows-v x.y.z tag, skips Mac tags and pre-releases")
    auto = doc.get("autoupdate", {})
    a64 = auto.get("architecture", {}).get("64bit", {})
    check(a64.get("url", "").replace("$version", version) == x64.get("url"), "autoupdate url gives this version's url")
    check(a64.get("extract_dir", "").replace("$version", version) == x64.get("extract_dir"), "autoupdate extract_dir")
    check(auto.get("hash", {}).get("url", "").endswith("/SHA256SUMS.txt"), "autoupdate hash from SHA256SUMS.txt")
    # Scoop turns $sha256 into a 64-hex group and $basename into the file name; our sums lines are "<hash> *<file>".
    hash_regex = auto.get("hash", {}).get("regex", "").replace("$sha256", r"([a-fA-F0-9]{64})").replace("$basename", re.escape(portable))
    line = f"{'ab' * 32} *{portable}"
    hm = re.search(hash_regex, line) if hash_regex else None
    check(hm is not None and hm.group(1) == "ab" * 32, "autoupdate hash regex reads a SHA256SUMS.txt line")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--manifests", required=True, type=Path)
    parser.add_argument("--version", required=True)
    parser.add_argument("--sums", type=Path, help="SHA256SUMS.txt; without it hashes are only checked for form")
    args = parser.parse_args()
    sums = read_sums(args.sums) if args.sums else None
    root = args.manifests.resolve()
    print(f"Validating {root} for {args.version}" + ("" if sums else " (no SHA256SUMS.txt: hash values not compared)"))
    check_winget(root, args.version, sums)
    check_scoop(root, args.version, sums)
    if problems:
        print(f"\n{len(problems)} problem(s).")
        return 1
    print("\nAll manifest checks passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
