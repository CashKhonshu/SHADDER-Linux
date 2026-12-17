#!/usr/bin/env bash
set -Eeuo pipefail

ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
CONFIG="$ROOT/config.sh"
# The newest engine in engine/ (each release renames it: shadder-v10-engine.exe, shadder-v11-engine.exe, ...).
ENGINE="$(printf '%s\n' "$ROOT"/engine/shadder-v*-engine.exe | sort -V | tail -n1)"

fail() { printf 'SHADDER: ERROR: %s\n' "$*" >&2; exit 1; }
expand_home() {
  case "$1" in
    '~') printf '%s' "$HOME" ;;
    '~/'*) printf '%s/%s' "$HOME" "${1#\~/}" ;;
    *) printf '%s' "$1" ;;
  esac
}

# Accept either a Windows path already understood by Proton or a native
# Linux path. Wine's Z: drive maps to the host filesystem root.
linux_to_proton_path() {
  local path="$1" native
  path="$(expand_home "$path")"
  if [[ "$path" =~ ^[A-Za-z]:[/\\] ]]; then
    printf '%s' "${path//\//\\}"
    return 0
  fi
  if [[ "$path" == /* || "$path" == ./* || "$path" == ../* ]]; then
    if [[ "$path" != /* ]]; then path="$ROOT/$path"; fi
    native="$(realpath -m -- "$path")"
    printf 'Z:%s' "${native//\//\\}"
    return 0
  fi
  printf '%s' "$path"
}

[[ -f "$CONFIG" ]] || fail "config.sh is missing. Run ./settings.sh first."
# shellcheck source=/dev/null
source "$CONFIG"

[[ -f "$ENGINE" ]] || fail "Engine not found: $ENGINE. Run ./setup.sh first."
command -v umu-run >/dev/null 2>&1 || fail "umu-run not found. Install umu-launcher and ensure it is on PATH."
[[ -n "${GAME_EXE:-}" ]] || fail "No game executable configured. Run ./settings.sh and enter either a native Linux path (for example /home/user/Games/game.exe) or a Proton path (for example Z:\\home\\user\\Games\\game.exe)."
GAME_EXE="$(linux_to_proton_path "$GAME_EXE")"
[[ "$GAME_EXE" == *.exe || "$GAME_EXE" == *.EXE ]] || fail "GAME_EXE must point to a .exe file (native Linux or Proton path)."

WINEPREFIX="$(expand_home "${WINE_PREFIX:-$HOME/.local/share/shadder/pfx}")"
[[ -n "$WINEPREFIX" ]] || fail "Wine prefix path is empty."
mkdir -p -- "$WINEPREFIX"
WINEPREFIX="$(cd -- "$WINEPREFIX" && pwd -P)"

PROTONPATH="$(expand_home "${PROTON_PATH:-}")"
[[ -n "$PROTONPATH" && -d "$PROTONPATH" && -f "$PROTONPATH/proton" ]] || fail "No valid Proton set. Run ./settings.sh (Detect Proton, then Save and exit)."
PROTONPATH="$(cd -- "$PROTONPATH" && pwd -P)"

# Normalize and validate the options before launching.
case "${UPSCALER:-xess}" in off|dlss|fsr|xess) ;; *) fail "Unsupported UPSCALER: ${UPSCALER}" ;; esac
case "${UPSCALER_MODE:-quality}" in native|'ultra quality'|quality|balanced|performance|'ultra performance') ;; *) fail "Unsupported UPSCALER_MODE: ${UPSCALER_MODE}" ;; esac
case "${FRAME_GENERATION:-off}" in off|2x|3x|4x) ;; *) fail "Unsupported FRAME_GENERATION: ${FRAME_GENERATION}" ;; esac
case "${FRAME_GENERATOR:-xess}" in dlss|fsr|xess) ;; *) fail "Unsupported FRAME_GENERATOR: ${FRAME_GENERATOR}" ;; esac
if [[ "${FRAME_GENERATION:-off}" != off ]]; then
  [[ "${UPSCALER:-xess}" != off ]] || fail "Frame generation requires an upscaler."
  if [[ "${FRAME_GENERATOR:-xess}" == fsr && "${FRAME_GENERATION}" != 2x ]]; then
    fail "FSR frame generation supports 2x only."
  fi
fi

export PROTONPATH WINEPREFIX
# Under XWayland Wine can't confine the cursor; Wine's Wayland driver can. Set PROTON_ENABLE_WAYLAND=0 to opt out.
[[ -z "${WAYLAND_DISPLAY:-}" ]] || export PROTON_ENABLE_WAYLAND="${PROTON_ENABLE_WAYLAND:-1}"
if [[ -n "${RESOLUTION:-}" && "$RESOLUTION" != default ]]; then
  export LARP_RESOLUTION="$RESOLUTION"
else
  unset LARP_RESOLUTION || true
fi
export LARP_UPSCALER="${UPSCALER:-xess}"
# Pass the mode by name through the engine's settings.ini, as the Windows launcher does:
# LARP_UPSCALER_SCALE only takes a number, which F10 then shows raw (0.6667) instead of "quality".
unset LARP_UPSCALER_SCALE || true
INI="$WINEPREFIX/drive_c/users/steamuser/AppData/Local/larp/data/7952987A/settings.ini"
mkdir -p -- "${INI%/*}"
if grep -q '^upscaler_mode *=' "$INI" 2>/dev/null; then
  sed -i "s/^upscaler_mode *=.*/upscaler_mode = ${UPSCALER_MODE:-quality}/" "$INI"
else
  printf '[picture]\nupscaler_mode = %s\n' "${UPSCALER_MODE:-quality}" >> "$INI"
fi
export LARP_FRAME_GENERATION="${FRAME_GENERATION:-off}"
export LARP_FRAME_GENERATOR="${FRAME_GENERATOR:-xess}"
export LARP_LOG="${LARP_LOG:-info}"
export NO_COLOR=1

# Mirror the engine paths configured by the upstream Windows launcher.
# The engine is a Windows process under Proton; these paths are supplied
# through the same environment mechanism used by umu/Proton.
[[ -d "$ROOT/engine/dlss" ]] && export LARP_DLSS_PATH="$ROOT/engine/dlss"
[[ -d "$ROOT/engine/fsr" ]] && export LARP_FSR_PATH="$ROOT/engine/fsr"
[[ -d "$ROOT/engine/xess" ]] && export LARP_XESS_PATH="$ROOT/engine/xess"
[[ -d "$ROOT/engine/streamline" ]] && export LARP_STREAMLINE_DIR="$ROOT/engine/streamline"
[[ -d "$ROOT/engine/shader-replace" ]] && export LARP_SHADER_REPLACE="$ROOT/engine/shader-replace"
[[ -f "$ROOT/engine/bindings.ini" ]] && export LARP_MNK_BINDINGS="$ROOT/engine/bindings.ini"
export LARP_OVERLAY_THEME="shadder"

# XeSS frame generation reads its multiplier separately from the generic
# frame-generation setting. The value is 2, 3 or 4 (not "2x", etc.).
if [[ "$LARP_FRAME_GENERATOR" == xess && "$LARP_FRAME_GENERATION" != off ]]; then
  export LARP_XESS_FG="${LARP_FRAME_GENERATION%x}"
else
  unset LARP_XESS_FG || true
fi

# Catch missing runtime components before Proton starts, with actionable errors.
case "$LARP_UPSCALER" in
  dlss) [[ -f "$ROOT/engine/dlss/nvngx_dlss.dll" ]] || fail "DLSS selected, but engine/dlss/nvngx_dlss.dll is missing. Run ./setup.sh." ;;
  fsr) [[ -f "$ROOT/engine/fsr/amd_fidelityfx_loader_dx12.dll" ]] || fail "FSR selected, but its FidelityFX loader is missing from engine/fsr/. Run ./setup.sh." ;;
  xess) [[ -f "$ROOT/engine/xess/libxess.dll" ]] || fail "XeSS selected, but engine/xess/libxess.dll is missing. Run ./setup.sh." ;;
esac
if [[ "$LARP_FRAME_GENERATION" != off ]]; then
  case "$LARP_FRAME_GENERATOR" in
    fsr) [[ -f "$ROOT/engine/fsr/amd_fidelityfx_framegeneration_dx12.dll" ]] || fail "FSR frame generation selected, but its DLL is missing. Run ./setup.sh." ;;
    xess)
      [[ -f "$ROOT/engine/xess/libxess_fg.dll" && -f "$ROOT/engine/xess/libxell.dll" ]] || fail "XeSS frame generation selected, but libxess_fg.dll or libxell.dll is missing. Run ./setup.sh."
      ;;
    dlss)
      [[ -f "$ROOT/engine/streamline/sl.interposer.dll" && -f "$ROOT/engine/streamline/sl.dlss_g.dll" && -f "$ROOT/engine/streamline/nvngx_dlssg.dll" ]] || fail "DLSS frame generation selected, but Streamline files are missing from engine/streamline/. Run ./setup.sh."
      ;;
  esac
fi

printf 'Launching SHADDER through umu/Proton\n'
printf '  Game:              %s\n' "$GAME_EXE"
printf '  Resolution:        %s\n' "${LARP_RESOLUTION:-default}"
printf '  Upscaler:          %s (%s)\n' "$LARP_UPSCALER" "${UPSCALER_MODE:-quality}"
printf '  Frame generation:  %s (%s)\n' "$LARP_FRAME_GENERATION" "$LARP_FRAME_GENERATOR"
printf '  Proton:            %s\n' "$PROTONPATH"
printf '  Prefix:            %s\n' "$WINEPREFIX"
printf '\n'

# Keep a log of each run, like the Windows launcher (logs/ is git-ignored).
mkdir -p -- "$ROOT/logs"
LOG="$ROOT/logs/shadder-$(date +%Y%m%d-%H%M%S).log"
printf 'Log: %s\n\n' "$LOG"
cd "$ROOT/engine"
# A Windows path makes Proton start the engine directly; a unix path goes through umu.exe,
# which drops the engine's stdout (its whole log).
umu-run "$(linux_to_proton_path "$ENGINE")" run "$GAME_EXE" --execute 2>&1 | tee "$LOG"
