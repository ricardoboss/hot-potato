import re
import subprocess
import sys
import tomllib
from pathlib import Path

root = Path(__file__).resolve().parents[2]
extension = root / "editors" / "zed"


def read_toml(name: str) -> dict:
    with (extension / name).open("rb") as file:
        return tomllib.load(file)


def require(condition: bool, message: str) -> None:
    if not condition:
        raise SystemExit(message)


def git(*args: str) -> None:
    subprocess.run(["git", "-C", str(root), *args], check=True)


manifest = read_toml("extension.toml")
version = manifest["version"]
numeric = r"(?:0|[1-9][0-9]*)"
identifier = rf"(?:{numeric}|[0-9]*[A-Za-z-][0-9A-Za-z-]*)"
semver = rf"{numeric}\.{numeric}\.{numeric}(?:-{identifier}(?:\.{identifier})*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?"
require(re.fullmatch(semver, version) is not None, "Expected an independent Zed SemVer.")
require(len(sys.argv) == 2 and sys.argv[1] == f"zed/v{version}",
        f"Expected tag zed/v{version}.")
package = read_toml("Cargo.toml")["package"]
require(package["version"] == version, "Cargo.toml version must match extension.toml.")
lock = read_toml("Cargo.lock")
require(any(item["name"] == package["name"] and item["version"] == version for item in lock["package"]),
        "Cargo.lock package version must match extension.toml.")

grammar = manifest["grammars"]["hot_potato"]
require(manifest["repository"] == grammar["repository"] and
        grammar["repository"].startswith("https://github.com/"),
        "The release manifest must reference the public GitHub repository.")
require(grammar["path"] == "editors/zed/grammar", "Unexpected grammar path.")
revision = grammar["rev"]
require(re.fullmatch(r"[a-f0-9]{40}", revision) is not None, "Pin the grammar to a Git commit SHA.")
git("merge-base", "--is-ancestor", revision, "HEAD")
git("diff", "--exit-code", revision, "HEAD", "--", grammar["path"])
print(version)
