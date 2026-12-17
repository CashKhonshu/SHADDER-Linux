#!/usr/bin/env bash
# Downloads the official SHADDER Windows release from the upstream GitHub
# project and extracts its engine/ runtime (DLSS, FSR, XeSS, Streamline,
# D3D12 Agility SDK, SDL3, shader replacements, bindings) into ./engine.
# Nothing third-party is stored in this repository.
#
# Usage: ./setup.sh [path/to/SHADDER-v11.0-Windows.zip]   (skip the download)
set -Eeuo pipefail

ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
VERSION='v11.0'
URL="https://github.com/shadder6/SHADDER/releases/download/$VERSION/SHADDER-$VERSION-Windows.zip"
SHA256='6ee8d26818539176d00b6d85aa92b90af6f79f60281145ccc01bee492dde3209'
ZIP="${1:-$ROOT/.cache/SHADDER-$VERSION-Windows.zip}"

fail() { printf 'setup: ERROR: %s\n' "$*" >&2; exit 1; }
for cmd in curl unzip sha256sum; do
  command -v "$cmd" >/dev/null 2>&1 || fail "'$cmd' is required. Install it with your package manager."
done

if [[ ! -f "$ZIP" ]] || ! printf '%s  %s\n' "$SHA256" "$ZIP" | sha256sum -c --status; then
  [[ $# -eq 0 ]] || fail "$ZIP does not match the official $VERSION release checksum."
  mkdir -p -- "$(dirname -- "$ZIP")"
  printf 'Downloading the official SHADDER %s runtime (~385 MB) from GitHub...\n' "$VERSION"
  curl -fL --retry 3 -C - -o "$ZIP" "$URL" || fail "Download failed: $URL"
  printf '%s  %s\n' "$SHA256" "$ZIP" | sha256sum -c --quiet || {
    rm -f -- "$ZIP"; fail "Checksum mismatch; the corrupt download was deleted. Run ./setup.sh again."
  }
fi

mkdir -p -- "$ROOT/.cache"
TMP="$(mktemp -d "$ROOT/.cache/extract.XXXXXX")"
trap 'rm -rf -- "$TMP"' EXIT
# Some releases use Windows backslash paths; unzip converts them and exits 1 (warning).
unzip -q "$ZIP" -d "$TMP" 2>/dev/null || [[ $? -eq 1 ]] || fail "Could not extract $ZIP"
# Releases differ in whether engine/ sits at the top or inside a version folder.
EXE="$(find "$TMP" -maxdepth 3 -path '*/engine/shadder-v*-engine.exe' -print -quit)"
[[ -n "$EXE" ]] || fail "Unexpected archive layout: engine/ not found."
SRC="${EXE%/*}"
# Not used by launch.sh: DLSS-INT8 proxies (208 MB), the NVIDIA MFG unlocker and a duplicate of mods/.
rm -rf -- "$SRC/dlss-int8" "$SRC/mfg" "$SRC/mods-optional"
mkdir -p -- "$ROOT/engine"
# Replace, not merge: a replacement shader an older release had must not linger.
rm -rf -- "$ROOT/engine/shader-replace"
cp -a -- "$SRC/." "$ROOT/engine/"
# Free the download; a user-supplied zip is left alone.
[[ $# -gt 0 ]] || rm -f -- "$ZIP"

printf '\nSHADDER %s runtime installed to %s\n' "$VERSION" "$ROOT/engine"
printf 'Vendor DLLs keep their own licenses (see engine/xess/LICENSE-XeSS.txt etc.).\n'
printf 'Next: ./settings.sh, then ./launch.sh\n'
