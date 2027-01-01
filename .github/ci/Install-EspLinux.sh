#!/usr/bin/env bash
set -euo pipefail

for tool in curl sha256sum unzip install rustup; do
	command -v "$tool" >/dev/null
done

cargo_bin="${CARGO_HOME:-$HOME/.cargo}/bin"
mkdir -p "$cargo_bin"
downloads="$(mktemp -d)"
trap 'rm -f -- "$downloads/espup" "$downloads/ldproxy.zip" "$downloads/ldproxy"; rmdir -- "$downloads"' EXIT

curl --fail --location --retry 3 -o "$downloads/espup" \
	https://github.com/esp-rs/espup/releases/download/v0.19.0/espup-x86_64-unknown-linux-gnu
printf '%s  %s\n' f31411c64dffff4da0f0e23c432b9a5fda48942ff8695b8b21009ceb7007bcc0 "$downloads/espup" | sha256sum -c
install -m 755 "$downloads/espup" "$cargo_bin/espup"

curl --fail --location --retry 3 -o "$downloads/ldproxy.zip" \
	https://github.com/esp-rs/embuild/releases/download/ldproxy-v0.3.2/ldproxy-x86_64-unknown-linux-gnu.zip
printf '%s  %s\n' fb7792b951ef5540bea3d840b6f38545dc202f78fcd73009d384c14c3f0a1ad2 "$downloads/ldproxy.zip" | sha256sum -c
unzip -j "$downloads/ldproxy.zip" ldproxy -d "$downloads"
install -m 755 "$downloads/ldproxy" "$cargo_bin/ldproxy"

"$cargo_bin/espup" install --targets esp32 --toolchain-version 1.100.0.0
rustup run esp rustc --version
