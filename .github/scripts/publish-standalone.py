"""Publish the verified Windows runtime and matching integration SDK together."""
import hashlib
import json
import os
from datetime import datetime, timezone
from pathlib import Path
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen
from zipfile import ZipFile

TAG = "standalone-latest"
REPO = os.environ["GITHUB_REPOSITORY"]
SHA = os.environ["GITHUB_SHA"]
API = f"https://api.github.com/repos/{REPO}"


def api(method, path, data=None):
    binary = isinstance(data, bytes)
    headers = {"Authorization": "Bearer " + os.environ["GH_TOKEN"],
               "Content-Type": "application/octet-stream" if binary else "application/json"}
    if data is not None and not binary:
        data = json.dumps(data).encode()
    request = Request(path if binary else f"{API}/{path}", data, headers, method=method)
    with urlopen(request, timeout=120) as response:
        return json.loads(response.read() or b"null")


def lookup(path):
    try:
        return api("GET", path)
    except HTTPError as error:
        if error.code != 404:
            raise
        return None


def verify(package):
    checksum = package.with_suffix(".zip.sha256")
    digest = hashlib.sha256(package.read_bytes()).hexdigest()
    if checksum.read_text().strip() != f"{digest.upper()}  {package.name}":
        raise ValueError("MelonLoader checksum mismatch")
    with ZipFile(package) as archive:
        if archive.comment.decode() != SHA or archive.testzip() is not None:
            raise ValueError("Corrupt bundle or unexpected source commit")
    return digest


def publish():
    packages = (Path("Output/MelonLoader.win-x64.zip"), Path("Output/MelonLoader.Integrations.zip"))
    digests = {package.name: verify(package) for package in packages}
    files = [file for package in packages for file in (package, package.with_suffix(".zip.sha256"))]
    names = [file.name for file in files]

    # A rerun of an older build must never replace a newer bundle.
    if api("GET", "git/ref/heads/Standalone")["object"]["sha"] != SHA:
        print("Skipping superseded Standalone commit", SHA)
        return

    tag = lookup(f"git/ref/tags/{TAG}")
    release = lookup(f"releases/tags/{TAG}")
    if not release:
        release = api("POST", "releases", {
            "tag_name": TAG, "target_commitish": SHA, "draft": True, "prerelease": True,
            "name": "MelonLoader Standalone (win-x64)",
        })
    if not release["prerelease"] or release.get("immutable"):
        raise RuntimeError(f"{TAG} must be a mutable prerelease")

    assets = {asset["name"]: asset["id"] for asset in release["assets"]}
    upload = release["upload_url"].split("{")[0]
    url = f"releases/{release['id']}"
    ref = f"git/refs/tags/{TAG}"
    old_sha = None
    renamed = []
    try:
        # Verify every upload before touching the live filenames.
        for file in files:
            pending = "pending-" + file.name
            if pending in assets:
                api("DELETE", f"releases/assets/{assets[pending]}")
            data = file.read_bytes()
            asset = api("POST", f"{upload}?name={pending}", data)
            if asset["digest"] != "sha256:" + hashlib.sha256(data).hexdigest():
                raise ValueError(f"Upload digest mismatch for {file.name}")
            assets[pending] = asset["id"]

        for name in names:
            backup = "previous-" + name
            if name in assets and backup in assets:
                api("DELETE", f"releases/assets/{assets[backup]}")
            for source, target in ((name, backup), ("pending-" + name, name)):
                if source in assets:
                    asset_url = f"releases/assets/{assets[source]}"
                    api("PATCH", asset_url, {"name": target})
                    renamed.append((asset_url, source))

        # GitHub creates a missing tag on publication but ignores target_commitish for existing tags.
        if tag and tag["object"]["sha"] != SHA:
            api("PATCH", ref, {"sha": SHA, "force": True})
            old_sha = tag["object"]["sha"]
        date = datetime.now(timezone.utc).strftime("%Y-%m-%d %H:%M UTC")
        notes = f"Standalone [{SHA}](https://github.com/{REPO}/commit/{SHA}) built {date}.\n\n"
        notes += "Use the win-x64 archive for the game. The Integrations SDK is optional for mod authors.\n\n"
        notes += "\n".join(f"- {name} SHA-256 `{digest}`" for name, digest in digests.items())
        api("PATCH", url, {"draft": False, "prerelease": True, "make_latest": "false",
                           "target_commitish": SHA, "body": notes})
    except Exception:
        if release["draft"]:
            # The server may have published the draft before a connection dropped.
            if not api("GET", url)["draft"]:
                raise
            api("DELETE", url)
        else:
            for asset_url, original in reversed(renamed):
                api("PATCH", asset_url, {"name": original})
        if old_sha:
            api("PATCH", ref, {"sha": old_sha, "force": True})
        raise

    for asset_url, original in renamed:
        if original in names:
            try:
                api("DELETE", asset_url)
            except URLError as error:
                print(f"::warning::Could not clean up previous-{original} ({error})")
    print(f"Published {TAG} for {SHA}")


if __name__ == "__main__":
    try:
        publish()
    except HTTPError as error:
        if error.code in (403, 404):
            print("::error::Check tag protection and release permissions. When Standalone changes "
                  "workflows relative to the default branch, set STANDALONE_RELEASE_TOKEN "
                  "with Contents and Workflows write access.")
        raise
