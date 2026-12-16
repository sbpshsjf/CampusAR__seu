"""Install locally obtained SDK packages for the Unity project."""

import argparse
import json
from pathlib import Path
import shutil
import tarfile
from tempfile import TemporaryDirectory


PICO_PACKAGE = "com.unity.xr.picoxr"
PICO_VERSION = "3.4.0"
VUFORIA_PACKAGE = "com.ptc.vuforia.engine"
VUFORIA_VERSION = "11.4.4"


def check_package(metadata, name, version, path):
    if not isinstance(metadata, dict) or (
        metadata.get("name"), metadata.get("version")
    ) != (name, version):
        raise ValueError(f"{path} must contain {name} {version}")


def check_pico(path):
    with (path / "package.json").open(encoding="utf-8-sig") as metadata:
        check_package(json.load(metadata), PICO_PACKAGE, PICO_VERSION, path)
    required = (
        "Editor/PXR_BuildProcessor.cs",
        "Enterprise/PICOXR.TobSupport.asmdef",
        "Enterprise/Scripts/PXR_Enterprise.cs",
    )
    for filename in required:
        if not (path / filename).is_file():
            raise ValueError(f"{path} lacks {filename}. Use the full PICO Integration SDK.")


def check_vuforia(path):
    with tarfile.open(path, "r:gz") as archive:
        metadata = archive.extractfile("package/package.json")
        if metadata is None:
            raise ValueError(f"{path} is missing readable package metadata")
        with metadata:
            check_package(json.load(metadata), VUFORIA_PACKAGE, VUFORIA_VERSION, path)


def install_package(source, destination, validate, copy):
    if destination.exists():
        validate(destination)
        print(f"Already installed at {destination}")
        return

    destination.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=destination.parent, prefix=".sdk-install-") as temp:
        staged = Path(temp) / destination.name
        copy(source, staged)
        validate(staged)
        staged.rename(destination)
    print(f"Installed at {destination}")


def copy_pico(source, destination):
    shutil.copytree(source, destination, ignore=shutil.ignore_patterns(".git"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--pico", type=Path, required=True,
        help="extracted full PICO Integration SDK 3.4.0 directory containing package.json",
    )
    parser.add_argument(
        "--vuforia", type=Path, required=True,
        help="Vuforia Engine 11.4.4 Unity Package Manager .tgz file",
    )
    args = parser.parse_args()
    root = Path(__file__).resolve().parent.parent
    pico_destination = root / "LocalPackages" / PICO_PACKAGE
    vuforia_destination = root / "Packages" / f"{VUFORIA_PACKAGE}-{VUFORIA_VERSION}.tgz"

    try:
        check_pico(pico_destination if pico_destination.exists() else args.pico)
        check_vuforia(vuforia_destination if vuforia_destination.exists() else args.vuforia)
        install_package(args.pico, pico_destination, check_pico, copy_pico)
        install_package(args.vuforia, vuforia_destination, check_vuforia, shutil.copyfile)
    except (OSError, ValueError, KeyError, tarfile.TarError) as error:
        parser.exit(1, f"Could not install the Unity SDKs. {error}\n")


if __name__ == "__main__":
    main()
