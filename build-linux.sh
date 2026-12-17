#!/usr/bin/env bash
# Optional: cross-compile the Windows engine from this source tree.
# ./setup.sh already provides the prebuilt engine from the official release.
set -Eeuo pipefail
ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
cd "$ROOT"

command -v cargo >/dev/null 2>&1 || {
  printf 'Rust/Cargo not found. Install Rust using rustup: https://rustup.rs/\n' >&2
  exit 1
}
command -v cargo-xwin >/dev/null 2>&1 || {
  printf 'cargo-xwin not found. Install it with: cargo install cargo-xwin\n' >&2
  exit 1
}

printf 'Building SHADDER Windows engine for use under Proton...\n'
cargo xwin build --release -p larp --target x86_64-pc-windows-msvc
BIN="$ROOT/target/x86_64-pc-windows-msvc/release/shadder-v10-engine.exe"
[[ -f "$BIN" ]] || { printf 'Build finished but expected binary was not found: %s\n' "$BIN" >&2; exit 1; }

# The engine loads D3D12\D3D12Core.dll relative to its own folder, so it must
# run from engine/.
if [[ -d "$ROOT/engine" ]]; then
  install -m 755 -- "$BIN" "$ROOT/engine/shadder-v10-engine.exe"
  printf '\nBuild installed to engine/shadder-v10-engine.exe\n'
  printf 'Note: launch.sh runs the newest engine in engine/, so a newer release engine from ./setup.sh wins.\n'
else
  printf '\nBuild successful: %s\nRun ./setup.sh to install the runtime next to it.\n' "$BIN"
fi
