#!/usr/bin/env bash
set -euo pipefail
export LC_ALL=C

fail() { printf '%s\n' "$*" >&2; exit 1; }
bundle=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
root=${XDG_DATA_HOME:-$HOME/.local/share}/HotPotato
if (($#)); then
	[[ $# == 2 && $1 == --install-root ]] || fail 'Usage: bash Install-Sdk.sh [--install-root <directory>]'
	root=$2
fi

verify_payload() {
	(cd -- "$1" && sha256sum --check --quiet "$bundle/payload.sha256")
}

verify_payload "$bundle/payload" || fail 'Invalid or missing SDK payload.'
version=$(cat "$bundle/payload/sdk/VERSION")
pattern='^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$'
[[ $version =~ $pattern ]] || fail "Invalid SDK version: $version"
[[ -f $bundle/release.json ]] || fail 'Missing SDK release manifest.'
mkdir -p -- "$root/sdks"
root=$(cd -- "$root" && pwd -P)
destination=$root/sdks/$version
if [[ -e $destination || -L $destination ]]; then
	[[ -d $destination && ! -L $destination && -f $destination/release.json ]] || fail "Invalid SDK installation: $destination"
	verify_payload "$destination" || fail "SDK $version is already installed with different contents."
	[[ $(find "$destination/sdk" -type f | wc -l) == $(find "$bundle/payload/sdk" -type f | wc -l) ]] ||
		fail "SDK $version is already installed with different contents."
else
	stage=$(mktemp -d "$root/sdks/.install-XXXXXXXX")
	trap 'rm -rf -- "$stage"' EXIT
	cp -a -- "$bundle/payload/." "$stage/"
	verify_payload "$stage"
	cp -- "$bundle/release.json" "$stage/"
	mv -T -- "$stage" "$destination"
	trap - EXIT
fi
printf 'Hot Potato SDK %s installed at %s\n' "$version" "$destination"
