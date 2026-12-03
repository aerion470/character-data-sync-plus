"""Package the built plugin for the ChatMGP updater."""
import argparse
import hashlib
import json
import re
import tempfile
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

PLUGIN = "CharacterDataSyncPlus"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tag", required=True, help="Four-part release version, prefixed with v")
    parser.add_argument("--build", type=Path, required=True, help="Release build output")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if not re.fullmatch(r"v(?:0|[1-9]\d*)(?:\.(?:0|[1-9]\d*)){3}", args.tag, re.ASCII):
        parser.error("expected a release tag such as v2.1.2.0")

    version = args.tag[1:]
    names = [f"{PLUGIN}.dll", f"{PLUGIN}.json", f"{PLUGIN}.deps.json", "images/icon.png", "warningtex.png"]
    files = {name: (args.build / name).read_bytes() for name in names}
    manifest = json.loads(files[f"{PLUGIN}.json"])
    if (manifest["InternalName"], manifest["AssemblyVersion"], manifest["DalamudApiLevel"]) != (PLUGIN, version, 15):
        raise ValueError("Plugin identity, assembly version or Dalamud API level differs from the requested release")
    if manifest["LoadRequiredState"] != 1 or manifest["LoadSync"] is not True:
        raise ValueError("Character settings must be routed synchronously at game boot")
    deps = json.loads(files[f"{PLUGIN}.deps.json"])
    if f"{PLUGIN}/{version}" not in deps["libraries"]:
        raise ValueError("Dependency manifest does not match the requested plugin and version")

    control = {
        "version": version,
        "internalName": PLUGIN,
        "files": {name: hashlib.sha256(data).hexdigest() for name, data in sorted(files.items())},
    }
    files["update-manifest.json"] = (json.dumps(control, indent=2) + "\n").encode()
    args.output.mkdir(parents=True, exist_ok=True)
    archive = args.output / f"{PLUGIN}-{version}.zip"
    with tempfile.TemporaryDirectory(dir=args.output) as staging:
        temporary = Path(staging) / archive.name
        with ZipFile(temporary, "w") as zipped:
            for name, data in sorted(files.items()):
                entry = ZipInfo(name, date_time=(1980, 1, 1, 0, 0, 0))
                entry.create_system = 3
                entry.external_attr = 0o100644 << 16
                zipped.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=6)
        with ZipFile(temporary) as zipped:
            if zipped.testzip() is not None:
                raise ValueError("Release ZIP failed CRC validation")
        temporary.replace(archive)
    print(f"{hashlib.sha256(archive.read_bytes()).hexdigest()}  {archive}")


if __name__ == "__main__":
    main()
