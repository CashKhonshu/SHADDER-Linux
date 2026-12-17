# SHADDER Linux

An **unofficial Linux port of [SHADDER](https://github.com/shadder6/SHADDER)**. It runs the official Windows SHADDER engine through [umu-launcher](https://github.com/Open-Wine-Components/umu-launcher) and Proton, with a setup script, a terminal settings menu and a launcher made for Linux.

> All credit for SHADDER itself (engine, shaders, launcher, overlays) goes to the **[SHADDER team](https://github.com/shadder6/SHADDER)** and the contributors listed in [CREDITS.md](CREDITS.md). This fork only adds the Linux tooling. Please report engine bugs that also happen on Windows upstream, and Linux-specific problems here.
>
> - Upstream repository: https://github.com/shadder6/SHADDER
> - Upstream releases: https://github.com/shadder6/SHADDER/releases
> - Official website: https://shadder6.github.io/website/
> - Community Discord: https://discord.gg/wyNFTC5TtH

---

## What this port adds

- **`setup.sh`:** downloads the official SHADDER v11.0 Windows release from upstream's GitHub, verifies its SHA-256 and installs the engine runtime (DLSS, FSR, XeSS, Streamline, D3D12, SDL3, replacement shaders). **No vendor DLLs or game files are stored in this repository.**
- **`settings.sh`:** a terminal menu (arrow keys + Enter) for the game path, Proton, Wine prefix, resolution, upscaler, upscaler mode and frame generation. It accepts the game's `.exe` or just its folder, and auto-detects your newest GE-Proton.
- **`launch.sh`:** starts the engine through `umu-run` with the same settings the Windows launcher passes. On Wayland it enables Wine's Wayland driver so the mouse is captured properly, and it saves a log of every run in `logs/`.
- **`build-linux.sh`** (optional): cross-compiles the engine from source with `cargo-xwin`.

It is **not a native Linux build**: the Windows engine runs through Proton's Direct3D 12 → Vulkan translation (vkd3d-proton).

## Quick start

Requirements: `umu-launcher`, a Proton install (GE-Proton recommended), `curl`, `unzip`, `sha256sum`, and your own legally obtained copy of the game.

```bash
git clone https://github.com/CashKhonshu/SHADDER-Linux.git
cd SHADDER-Linux
./setup.sh      # download the engine runtime (~385 MB)
./settings.sh   # point it at your game_scarlett_master.exe (or its folder)
./launch.sh
```

The full guide (settings, building, performance tips, troubleshooting) is in **[README-LINUX.md](README-LINUX.md)**.

## Performance example

Measured on my PC in one outdoor spot in the city, SHADDER v11.0, **default settings with ray tracing on**, from the F9 overlay:

| Component | |
|---|---|
| GPU | AMD Radeon RX 9060 XT 8 GB |
| CPU | AMD Ryzen 5 5600X (6 cores) |
| RAM | 32 GB |
| OS / Kernel | Arch Linux, kernel 7.3.7 |
| Driver | Mesa 26.3.1 (RADV) |
| Proton | GE-Proton11-18 via umu-launcher 1.4.4 |
| Desktop | Hyprland (Wayland) |

| Settings (1920x1080 output, XeSS Quality = 1280x720 render) | Avg FPS | 1% low |
|---|---|---|
| Default, ray tracing on, frame generation off | ~30 | ~12–13 |
| Same, **Texture detail: 1 level down** (F10) | ~32 | **~22** |
| Same, ray tracing off (`LARP_RT=off`, lighting breaks, not recommended) | ~36 | ~15 |

GPU usage is at 100% and VRAM is nearly full (~6.3 of 6.7 GB) on this 8 GB card, so the GPU is the limit. On 8 GB cards, *Texture detail: 1 level down* is the most useful setting for smoothness. Expect somewhat lower performance than on Windows, mostly from the D3D12 → Vulkan translation and AMD's ray tracing on Linux.

## In-game hotkeys (SHADDER v11)

| Key | Action |
|---|---|
| `F9` | Performance overlay (compact / expanded) |
| `F10` | SHADDER settings menu (upscaler, frame generation, visuals, restart / exit) |
| `F8` | WorldSmith mod menu |
| `F7` | First-person view |

## Known issues

- **The protagonist's mouth renders wrong** on AMD/RADV (stuck open on v10, twitching on v11). NPCs are fine, and the same PC renders it correctly on Windows. It's engine-side under vkd3d-proton and has been reported upstream.

## Source code and building

The source in this repository is upstream's latest published SHADDER source (currently v10.0; v11's source isn't public yet), plus the Linux scripts. `setup.sh` always installs the official prebuilt engine; `./build-linux.sh` is only needed if you want to build it yourself. For the original Windows build instructions, see the [upstream README](https://github.com/shadder6/SHADDER#readme).

## Legal notice

This repository contains source code and scripts only. No copyrighted game executables, game assets or proprietary third-party SDK binaries are included. You must supply your own legal game files. The vendor runtimes downloaded by `setup.sh` (NVIDIA, AMD, Intel) keep their own licenses. This is an unofficial community port, not affiliated with or endorsed by the SHADDER team.
