#!/usr/bin/env bash
set -euo pipefail

script_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
fixture=$(mktemp -d)
trap 'rm -rf -- "$fixture"' EXIT
root=$fixture/install
bin=$fixture/bin
bundle=$fixture/bundle
mkdir -p "$bundle/payload/bin"
cp "$script_dir/Install.sh" "$bundle/Install.sh"

make_bundle() {
	local version=$1
	printf '#!/usr/bin/env bash\nprintf "%%s\\n" "%s"\n' "$version" > "$bundle/payload/bin/hotpotato"
	chmod +x "$bundle/payload/bin/hotpotato"
	printf '{}\n' > "$bundle/payload/release.json"
	(cd "$bundle/payload"; sha256sum bin/hotpotato release.json) > "$bundle/payload.sha256"
}

install_bundle() {
	bash "$bundle/Install.sh" --install-root "$root" --bin-dir "$bin"
}

assert_active() {
	[[ $("$bin/hotpotato" --version) == "$1" && $(readlink "$root/current") == "versions/$1" ]]
}

for version in 1.0.0-pre.2+11111111 1.0.0-pre.10+22222222 1.0.0+33333333 1.0.0+44444444; do
	make_bundle "$version"
	install_bundle
	assert_active "$version"
done
# An older semantic version must not replace the current one.
make_bundle 0.9.9+55555555
install_bundle
assert_active 1.0.0+44444444
make_bundle 1.0.0+44444444
install_bundle
assert_active 1.0.0+44444444
[[ -x $root/versions/1.0.0-pre.2+11111111/bin/hotpotato ]]
# A modified bundle must not change the active installation.
make_bundle 2.0.0+66666666
printf 'tampered\n' >> "$bundle/payload/bin/hotpotato"
if install_bundle; then echo 'Tampered bundle accepted.' >&2; exit 1; fi
assert_active 1.0.0+44444444
# A user-owned file at the launcher path must never be replaced.
mkdir "$fixture/other-bin"
printf 'existing\n' > "$fixture/other-bin/hotpotato"
make_bundle 2.0.0+66666666
if bash "$bundle/Install.sh" --install-root "$root" --bin-dir "$fixture/other-bin"; then
	echo 'Unrelated launcher replaced.' >&2; exit 1
fi
[[ $(cat "$fixture/other-bin/hotpotato") == existing ]]
assert_active 1.0.0+44444444
printf 'Linux installer integrity, upgrade, downgrade and reinstall tests passed.\n'

# Standalone SDKs install separately and cannot overwrite a version with different contents.
sdk_bundle=$fixture/sdk-bundle
mkdir -p "$sdk_bundle/payload/sdk"
printf '1.2.3\n' > "$sdk_bundle/payload/sdk/VERSION"
printf 'public i32 Answer() { return 42; }\n' > "$sdk_bundle/payload/sdk/Core.hp"
printf '{}\n' > "$sdk_bundle/release.json"
(cd "$sdk_bundle/payload"; sha256sum sdk/VERSION sdk/Core.hp) > "$sdk_bundle/payload.sha256"
cp "$script_dir/Install-Sdk.sh" "$sdk_bundle/Install-Sdk.sh"
bash "$sdk_bundle/Install-Sdk.sh" --install-root "$root"
bash "$sdk_bundle/Install-Sdk.sh" --install-root "$root"
[[ -f $root/sdks/1.2.3/sdk/Core.hp ]]
printf 'changed\n' >> "$sdk_bundle/payload/sdk/Core.hp"
(cd "$sdk_bundle/payload"; sha256sum sdk/VERSION sdk/Core.hp) > "$sdk_bundle/payload.sha256"
if bash "$sdk_bundle/Install-Sdk.sh" --install-root "$root"; then
	echo 'Conflicting SDK accepted.' >&2; exit 1
fi
printf 'Linux standalone SDK installation and conflict checks passed.\n'
