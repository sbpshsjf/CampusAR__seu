"""Restore the pinned Sherpa-ONNX models and check local Asset Store imports."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
import tarfile
import tempfile
import urllib.request


PROJECT_ROOT = Path(__file__).resolve().parent.parent
LOCK_FILE = PROJECT_ROOT / "Setup/assets-lock.json"
RELEASES_URL = "https://github.com/k2-fsa/sherpa-onnx/releases/download"
VOCODER_NAME = "vocos-22khz-univ.onnx"
GUID_PATTERN = re.compile(rb"^guid: ([0-9a-f]{32})", re.MULTILINE)


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def matches_sha256(path, expected):
    digest = sha256(path)
    return digest == expected if isinstance(expected, str) else digest in expected


def asset_issues(required_assets):
    issues = []
    for relative, expected in required_assets.items():
        asset = PROJECT_ROOT / relative
        meta = asset.with_name(asset.name + ".meta")
        if not asset.is_file() or not meta.is_file():
            issues.append(f"Missing Asset Store file or .meta: {relative}")
            continue
        guid = GUID_PATTERN.search(meta.read_bytes())
        if not guid or guid.group(1).decode() != expected:
            issues.append(f"Asset Store GUID mismatch: {relative} (expected {expected})")
    return issues


def model_issues(bundle):
    base = PROJECT_ROOT / bundle["destination"]
    return [
        f"Missing or unexpected speech model file: {path.relative_to(PROJECT_ROOT)}"
        for name, digest in bundle["files"].items()
        if not (path := base / name).is_file() or not matches_sha256(path, digest)
    ]


def stage_model(archive_path, bundle_name, required_files, staging_path):
    # Write only paths from the lock file. Archives may include extra metadata.
    archive_members = {f"{bundle_name}/{name}": name for name in required_files}
    staged_files = set()
    with tarfile.open(archive_path, "r|*") as archive:
        for member in archive:
            filename = archive_members.get(member.name.removeprefix("./"))
            if filename is None or not member.isfile():
                continue
            if filename in staged_files:
                raise ValueError(f"Duplicate archive member: {member.name}")
            destination = staging_path / filename
            destination.parent.mkdir(parents=True, exist_ok=True)
            with archive.extractfile(member) as source, destination.open("wb") as target:
                shutil.copyfileobj(source, target)
            if not matches_sha256(destination, required_files[filename]):
                raise ValueError(f"SHA-256 mismatch for {member.name}")
            staged_files.add(filename)
    return set(required_files) - staged_files


def download_file(url, target):
    print(f"Downloading {url}", flush=True)
    with urllib.request.urlopen(url, timeout=60) as response, target.open("wb") as output:
        shutil.copyfileobj(response, output)


def install_model(bundle_name, bundle, archive_path, download, vocoder_path=None):
    if not model_issues(bundle):
        return
    destination = PROJECT_ROOT / bundle["destination"]
    with tempfile.TemporaryDirectory(prefix=".srtp-model-", dir=PROJECT_ROOT) as temporary:
        staging_path = Path(temporary)
        if archive_path is None:
            if not download:
                return
            model_group = destination.parent.name
            archive_path = staging_path / (bundle_name + ".tar.bz2")
            download_file(f"{RELEASES_URL}/{model_group}/{archive_path.name}", archive_path)
        missing = stage_model(archive_path, bundle_name, bundle["files"], staging_path)
        if VOCODER_NAME in missing and (vocoder_path or download):
            staged_vocoder = staging_path / VOCODER_NAME
            if vocoder_path:
                shutil.copyfile(vocoder_path, staged_vocoder)
            else:
                download_file(f"{RELEASES_URL}/vocoder-models/{VOCODER_NAME}", staged_vocoder)
            if not matches_sha256(staged_vocoder, bundle["files"][VOCODER_NAME]):
                raise ValueError(f"SHA-256 mismatch for {VOCODER_NAME}")
            missing.remove(VOCODER_NAME)
        if missing:
            raise ValueError(f"Missing files in {archive_path}: {', '.join(sorted(missing))}")
        for name in bundle["files"]:
            target = destination / name
            target.parent.mkdir(parents=True, exist_ok=True)
            os.replace(staging_path / name, target)
        print(f"Installed {bundle_name}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--download-models", action="store_true", help="Download missing models from upstream Sherpa-ONNX releases.")
    parser.add_argument("--asr-archive", type=Path, help="Path to the locally downloaded Paraformer .tar.bz2.")
    parser.add_argument("--tts-archive", type=Path, help="Path to the locally downloaded Matcha .tar.bz2.")
    parser.add_argument("--vocoder", type=Path, help="Path to the separately downloaded Matcha vocoder ONNX file.")
    parser.add_argument("--models-only", action="store_true", help="Check the models without checking the Unity Asset Store imports.")
    args = parser.parse_args()
    lock = json.loads(LOCK_FILE.read_text(encoding="utf-8"))
    issues = []

    try:
        for name, bundle in lock["models"].items():
            group = Path(bundle["destination"]).parent.name
            archive_path = args.asr_archive if group == "asr-models" else args.tts_archive
            if archive_path or args.download_models:
                vocoder_path = args.vocoder if group == "tts-models" else None
                install_model(name, bundle, archive_path, args.download_models, vocoder_path)
            issues.extend(model_issues(bundle))
        if not args.models_only:
            issues.extend(asset_issues(lock["unity_store"]))
    except (OSError, tarfile.TarError, ValueError) as error:
        print(error, file=sys.stderr)
        return 1

    if issues:
        print("\n".join(issues), file=sys.stderr)
        return 1

    print("Speech models ready." if args.models_only else "Speech models and Asset Store GUIDs ready.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
