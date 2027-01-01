"""Map changed repository inputs to the CI jobs that consume them."""

import argparse
import os
import subprocess

JOBS = {"compiler_vm", "flasher", "zed", "vscode", "website"}


def classify(paths):
    jobs = set()
    for path in paths:
        name = path.rsplit("/", 1)[-1]
        if path.startswith("docs/") or (
            name in {"README.md", "CHANGELOG.md", "TODO.md", "AGENTS.md", "BRAND.md"}
            and not path.startswith("website/content/")
        ):
            continue
        if path.startswith(("sdk/", "examples/")):
            jobs.update({"compiler_vm", "zed", "website"})
        elif path.startswith("src/"):
            jobs.add("compiler_vm")
            if not path.startswith(("src/HotPotato.Cli/", "src/HotPotato.Projects/")):
                jobs.add("website")
            if path.startswith("src/HotPotato.Grammar/"):
                jobs.update({"zed", "vscode"})
        elif path.startswith(("tests/", "runtime/tests/")):
            jobs.add("compiler_vm")
        elif path.startswith("runtime/flasher/") or path == "runtime/esp32/partitions.csv":
            jobs.add("flasher")
        elif path.startswith("runtime/web/"):
            jobs.add("website")
        elif path.startswith("runtime/esp32/"):
            jobs.add("compiler_vm")
        elif path == "runtime/rustfmt.toml":
            jobs.update({"compiler_vm", "flasher"})
        elif path.startswith("runtime/.cargo/"):
            jobs.update({"compiler_vm", "flasher", "website"})
        elif path.startswith("runtime/"):
            jobs.update({"compiler_vm", "website"})
        elif path.startswith("editors/zed/"):
            jobs.add("zed")
        elif path.startswith(("editors/vscode/", ".github/actions/package-vscode/")) or path == ".github/workflows/vscode-release.yml":
            jobs.add("vscode")
        elif path.startswith(("website/", "packaging/licenses/")) or path == "LICENSE":
            jobs.add("website")
        elif path.startswith("packaging/"):
            jobs.update({"compiler_vm", "flasher"})
        elif path.startswith(".github/actions/setup-dotnet/"):
            jobs.update({"compiler_vm", "website"})
        elif path.startswith(".github/actions/setup-tree-sitter/"):
            jobs.add("zed")
        else:
            # Shared build inputs, workflow changes, and unknown paths are conservative.
            jobs.update(JOBS)
    return jobs


def changed_paths(base, head):
    if not base or not head or set(base) == {"0"}:
        return None
    result = subprocess.run(
        ["git", "diff", "--no-renames", "--name-only", "-z", base, head],
        capture_output=True,
        check=False,
    )
    if result.returncode:
        return None
    return result.stdout.decode("utf-8", errors="surrogateescape").split("\0")[:-1]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--base", default="")
    parser.add_argument("--head", default="")
    parser.add_argument("--release", action="store_true")
    args = parser.parse_args()
    paths = changed_paths(args.base, args.head)
    # Release callers build and verify their own documentation exactly once.
    jobs = JOBS - {"website"} if args.release else JOBS if paths is None else classify(paths)
    with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
        for job in sorted(JOBS):
            print(f"{job}={str(job in jobs).lower()}", file=output)
    print("Selected jobs: " + (", ".join(sorted(jobs)) or "none"))


if __name__ == "__main__":
    main()
