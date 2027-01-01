#!/usr/bin/env bash
set -euo pipefail
export DEBIAN_FRONTEND=noninteractive

# Run inside a fresh Debian container. Install only the documented native runtime libraries.
. /etc/os-release
case "$VERSION_ID" in
	12) icu=libicu72; ssl=libssl3 ;;
	13) icu=libicu76; ssl=libssl3t64 ;;
	*) echo "Unsupported acceptance-test image: $VERSION_ID" >&2; exit 1 ;;
esac
apt-get update -qq
apt-get install -y --no-install-recommends "$icu" "$ssl" zlib1g >/dev/null
cd /packages
case $(dpkg --print-architecture) in
	amd64) rid=linux-x64 ;;
	arm64) rid=linux-arm64 ;;
	armhf) rid=linux-arm ;;
	*) echo 'Unsupported acceptance-test architecture.' >&2; exit 1 ;;
esac
bundles=(*-"$rid".tar.gz)
[[ ${#bundles[@]} == 1 && -f ${bundles[0]} ]]
bundle=${bundles[0]}
sha256sum --check "$bundle.sha256"
expected=${bundle#hotpotato-}
expected=${expected%-"$rid".tar.gz}
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
chmod 755 "$work"
mkdir "$work/bundle"
tar -xzf "$bundle" -C "$work/bundle"
install -d -o nobody -g nogroup "$work/home"
runuser -u nobody -- env HOME="$work/home" XDG_DATA_HOME="$work/home/.local/share" PATH="$work/home/.local/bin:$PATH" \
	bash -euo pipefail -c '
		cd "$HOME"
		! command -v hotpotato
		bash "$1/Install.sh"
		bash "$1/Install.sh"
		[[ $(hotpotato --version) == "$2" ]]
		[[ $("$XDG_DATA_HOME/HotPotato/current/libexec/hotpotato-vm" --version) == "$2" ]]
		[[ $("$XDG_DATA_HOME/HotPotato/current/libexec/hotpotato-flasher" --version) == "$2" ]]
		hotpotato --list-sdks
		hotpotato new sandbox-app
		cd sandbox-app
		hotpotato --info
		hotpotato build
		hotpotato build --configuration Release
		[[ $(hotpotato run SandboxApp.Answer) == 42 ]]
	' bash "$work/bundle" "$expected"
printf 'Debian %s clean installation, project build and VM execution passed.\n' "$VERSION_ID"
