import hashlib
import json
import re
import subprocess
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[2]
extension = root / "editors" / "zed"
license_directory = extension / "licenses"
license_name = re.compile(r"^(LICENSE|COPYING|NOTICE|THIRD.PARTY.NOTICES)([._-]|$)", re.IGNORECASE)
wit_revision = "d8994a329a74f6eb96c080b42765e42af6ef5be6"

if len(sys.argv) != 2:
    raise SystemExit("Usage: Write-ThirdPartyNotices.py <destination>")

metadata = json.loads(subprocess.check_output([
    "cargo", "metadata", "--manifest-path", str(extension / "Cargo.toml"),
    "--format-version", "1", "--filter-platform", "wasm32-wasip2", "--locked",
]))
packages = {package["id"]: package for package in metadata["packages"]}
nodes = {node["id"]: node for node in metadata["resolve"]["nodes"]}

# Walk normal target dependencies only. Proc macros run at build time, not in the extension.
pending = [metadata["resolve"]["root"]]
visited = set()
while pending:
    package_id = pending.pop()
    if package_id in visited:
        continue
    package = packages[package_id]
    if any("proc-macro" in target["kind"] for target in package["targets"]):
        continue
    visited.add(package_id)
    pending.extend(dependency["pkg"] for dependency in nodes[package_id]["deps"]
                   if any(kind["kind"] is None for kind in dependency["dep_kinds"]))

notices = ["Hot Potato for Zed — license and third-party notices"]
seen = {}


def add_notice(title: str, path: Path) -> None:
    text = path.read_text(encoding="utf-8-sig")
    digest = hashlib.sha256(text.encode("utf-8")).hexdigest()
    if digest in seen:
        notices.append(f"--- {title} (identical license text included under {seen[digest]}) ---")
    else:
        seen[digest] = title
        notices.append(f"--- {title} ---\n{text.rstrip()}")


add_notice("Hot Potato / LICENSE", root / "LICENSE")
notices.append("Tree-sitter 0.27.3 — generated parser and bundled headers\n"
               "Source: https://github.com/tree-sitter/tree-sitter/blob/v0.27.3/LICENSE")
add_notice("Tree-sitter 0.27.3 / MIT", license_directory / "tree-sitter-0.27.3-MIT.txt")

for package in sorted((packages[package_id] for package_id in visited if packages[package_id]["source"]),
                      key=lambda item: (item["name"], item["version"])):
    name = package["name"]
    version = package["version"]
    title = f"{name} {version}"
    directory = Path(package["manifest_path"]).parent
    notices.append(f"=== {title} ===\nLicense: {package['license'] or 'see distributed license file'}"
                   + (f"\nRepository: {package['repository']}" if package["repository"] else "")
                   + (f"\nDeclared authors: {', '.join(package['authors'])}" if package["authors"] else ""))

    files = {path for path in directory.iterdir() if path.is_file() and license_name.match(path.name)}
    if package["license_file"]:
        files.add(directory / package["license_file"])

    if not files:
        # The two 0.41.0 guest runtime crates omit the workspace LICENSE-MIT from
        # their crates.io archives. The published package VCS metadata identifies
        # the same upstream commit; preserve its original MIT text rather than
        # silently dropping the licenses or inventing copyright claims.
        if (name, version) not in {("wit-bindgen", "0.41.0"), ("wit-bindgen-rt", "0.41.0")}:
            raise SystemExit(f"Missing distributed license or reviewed upstream notice for {title}.")
        vcs = json.loads((directory / ".cargo_vcs_info.json").read_text(encoding="utf-8"))
        if vcs["git"]["sha1"] != wit_revision or "MIT" not in package["license"]:
            raise SystemExit(f"Reviewed upstream license no longer matches {title}.")
        notices.append("MIT option selected from the upstream wit-bindgen project.\n"
                       f"Source: https://github.com/bytecodealliance/wit-bindgen/blob/{wit_revision}/LICENSE-MIT")
        add_notice(f"{title} / upstream LICENSE-MIT", license_directory / "wit-bindgen-0.41.0-MIT.txt")
    else:
        for path in sorted(files):
            add_notice(f"{title} / {path.name}", path)

destination = Path(sys.argv[1])
destination.write_text("\n\n".join(notices) + "\n", encoding="utf-8", newline="\n")
print(f"Wrote {len(visited) - 1} normal Cargo dependency notices and the project and Tree-sitter licenses.")
