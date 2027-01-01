#!/usr/bin/env bash
set -euo pipefail
export LC_ALL=C

fail() { printf '%s\n' "$*" >&2; exit 1; }
bundle=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
root=${XDG_DATA_HOME:-$HOME/.local/share}/HotPotato
bin=$HOME/.local/bin
while (($#)); do
	case "$1" in
		--install-root) (($# >= 2)) || fail 'Missing install root.'; root=$2; shift 2 ;;
		--bin-dir) (($# >= 2)) || fail 'Missing bin directory.'; bin=$2; shift 2 ;;
		*) fail "Unknown installer option: $1" ;;
	esac
done

verify_payload() {
	(cd -- "$1" && sha256sum --check --quiet "$bundle/payload.sha256")
}

# Compare SemVer precedence, excluding build metadata. Numeric identifiers
# sort before text identifiers, and a release sorts after its prereleases.
greater_number() {
	[[ ${#1} -gt ${#2} || ( ${#1} -eq ${#2} && $1 > $2 ) ]]
}

greater_version() {
	local l=${1%%+*} r=${2%%+*} i a b
	local -a left right
	IFS=. read -ra left <<< "${l%%-*}"
	IFS=. read -ra right <<< "${r%%-*}"
	for i in 0 1 2; do
		if [[ ${left[i]} != "${right[i]}" ]]; then
			greater_number "${left[i]}" "${right[i]}"; return
		fi
	done
	[[ $l == *-* ]] || { [[ $r == *-* ]]; return; }
	[[ $r == *-* ]] || return 1
	IFS=. read -ra left <<< "${l#*-}"
	IFS=. read -ra right <<< "${r#*-}"
	for ((i=0; i<${#left[@]} && i<${#right[@]}; i++)); do
		a=${left[i]}; b=${right[i]}
		[[ $a != "$b" ]] || continue
		if [[ $a =~ ^[0-9]+$ ]]; then
			[[ $b =~ ^[0-9]+$ ]] && greater_number "$a" "$b"
			return
		fi
		[[ $b =~ ^[0-9]+$ || $a > $b ]]; return
	done
	((${#left[@]} > ${#right[@]}))
}

verify_payload "$bundle/payload" || fail 'Invalid or missing release payload.'
version=$("$bundle/payload/bin/hotpotato" --version) || fail 'Cannot run this Hot Potato release on this machine.'
version_pattern='^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?\+[a-f0-9]{8}$'
[[ $version =~ $version_pattern ]] || fail "Invalid Hot Potato build version: $version"

mkdir -p -- "$root/versions" "$bin"
root=$(cd -- "$root" && pwd -P)
bin=$(cd -- "$bin" && pwd -P)
versions=$root/versions
current=$root/current
launcher=$bin/hotpotato
if [[ -e $current && ! -L $current ]]; then
	fail "Refusing to replace non-symlink: $current"
fi
if [[ -e $launcher || -L $launcher ]]; then
	[[ -L $launcher && $(readlink -- "$launcher") == "$current/bin/hotpotato" ]] ||
		fail "Refusing to replace existing launcher: $launcher"
fi

release=$versions/$version
if [[ -e $release || -L $release ]]; then
	[[ -d $release && ! -L $release ]] || fail "Invalid version directory: $release"
	verify_payload "$release" || fail "Installed payload differs: $release"
else
	stage=$(mktemp -d "$versions/.install-XXXXXXXX")
	trap 'rm -rf -- "$stage"' EXIT
	cp -a -- "$bundle/payload/." "$stage/"
	verify_payload "$stage"
	mv -T -- "$stage" "$release"
	trap - EXIT
fi

latest=$version
if [[ -L $current ]]; then
	active=$(readlink -- "$current")
	name=${active#versions/}
	if [[ $active == versions/* && $name =~ $version_pattern && -f $versions/$name/release.json && -x $versions/$name/bin/hotpotato ]] &&
		greater_version "$name" "$latest"; then
		latest=$name
	fi
fi
for candidate in "$versions"/*; do
	name=${candidate##*/}
	[[ $name =~ $version_pattern && -f $candidate/release.json && -x $candidate/bin/hotpotato ]] || continue
	if greater_version "$name" "$latest"; then latest=$name; fi
done

link=$(mktemp -d "$root/.link-XXXXXXXX")
trap 'rm -rf -- "$link"' EXIT
ln -s -- "versions/$latest" "$link/current"
mv -Tf -- "$link/current" "$current"
if [[ ! -L $launcher ]]; then
	ln -s -- "$current/bin/hotpotato" "$launcher"
fi
printf 'Hot Potato %s installed at %s\nActive CLI: %s\nCLI: %s\n' "$version" "$release" "$latest" "$launcher"
case :$PATH: in
	*":$bin:"*) ;;
	*) printf 'Add %s to PATH to run hotpotato from any directory.\n' "$bin" ;;
esac
