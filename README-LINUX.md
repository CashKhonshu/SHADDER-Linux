# SHADDER on Linux (experimental Proton support)

Runs the **Windows SHADDER engine** through [umu-launcher](https://github.com/Open-Wine-Components/umu-launcher) and Proton. It is not a native Linux build and not officially supported upstream.

## Requirements

- `umu-launcher` (provides `umu-run`) and a Proton install (GE-Proton recommended)
- `curl`, `unzip`, `sha256sum`
- A legally obtained copy of the game
- Optional, to build the engine yourself: Rust via [rustup](https://rustup.rs/) and `cargo install cargo-xwin`

## Quick start

```bash
./setup.sh      # download the engine runtime (~385 MB, checksum-verified)
./settings.sh   # set the game path, Proton, prefix and graphics options
./launch.sh
```

`setup.sh` downloads the official [SHADDER v11.0 release](https://github.com/shadder6/SHADDER/releases/tag/v11.0), verifies its SHA-256, and extracts `engine/` into this folder. That includes the DLSS, FSR, XeSS and Streamline DLLs, the D3D12 Agility SDK, SDL3, and the shader replacements. If you already have the zip, run `./setup.sh path/to/SHADDER-v11.0-Windows.zip` to skip the download. The download is deleted once it has been unpacked.

Each run's full output is saved to `logs/shadder-<date>.log`.

### Building the engine yourself (optional)

```bash
./build-linux.sh   # cross-compiles and installs into engine/
```

`launch.sh` always runs the newest engine in `engine/`. The source in this repository is upstream's latest published source (currently v10; v11's source isn't public yet), so a v11 runtime from `setup.sh` takes priority over a v10 build.

## Settings

`./settings.sh` creates a private `config.sh` from `config.example.sh` the first time you run it.

- **Game executable:** the `.exe`, or the game's folder (`settings.sh` then finds `game_scarlett_master.exe` in it), as a Linux path (`~/Games/...`) or a Windows path (`X:\Games\...`). Linux paths are converted to Proton's `Z:` drive.
- **Proton path:** the directory that contains the `proton` script. When empty, the newest installed GE-Proton (or Valve Proton) is used.
- **Wine prefix:** the prefix the game runs in.
- **Graphics:** resolution, upscaler (off/DLSS/FSR/XeSS), upscaler mode, frame generation (off/2x/3x/4x) and its backend. FSR frame generation supports 2x only.

Every other option is in the in-game **F10** menu and is saved across launches. `launch.sh` only re-applies the upscaler mode from `config.sh` on each start.

## Performance tips

Proton translates Direct3D 12 to Vulkan (vkd3d-proton), so expect somewhat lower performance than on Windows, especially with ray tracing on AMD cards. In F10:

- **Texture detail → 1 level down** if VRAM is nearly full (F9 overlay); this gives much better 1% lows on 8 GB cards.
- Lower the ray-tracing options (ray-tracing structure quality, ray-traced sun and local shadows) instead of turning ray tracing off. `LARP_RT=off` breaks the lighting.
- With frame generation on, run the game on your highest-refresh monitor; on a 60 Hz monitor it waits for the display twice per frame.

## Known issues

- **Protagonist's mouth renders wrong** (stuck open on v10, twitching on v11) on AMD/RADV. NPCs are fine. It's an engine-side issue under vkd3d-proton and has been reported upstream.

## Licensing

This repository contains source code and scripts only. `engine/`, `config.sh`, `logs/` and `.cache/` are git-ignored, so never commit them. The vendor runtimes (NVIDIA, AMD, Intel) keep their own licenses, which SHADDER's own licence does not cover.

## Troubleshooting

- **`umu-run` not found:** install umu-launcher.
- **Engine or DLL missing:** run `./setup.sh`.
- **Mouse escapes the window or display issues (Wayland):** the launcher enables Wine's Wayland driver on Wayland sessions. Run `PROTON_ENABLE_WAYLAND=0 ./launch.sh` to go back to XWayland.
- **Proton not detected:** set the path in `./settings.sh`.
- **Game does not start:** check the executable path and the prefix.
- **Crash right after start with "prefix has an invalid version":** the prefix was made by a newer Proton. Select that Proton again, or move the prefix aside so a fresh one is created.

When reporting a problem, include your distro, GPU, driver, Proton version and the newest file from `logs/`.
