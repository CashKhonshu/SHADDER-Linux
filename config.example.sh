#!/usr/bin/env bash
# Per-user SHADDER Linux Port configuration.
# Run ./settings.sh to configure these values.

# The game's .exe as a Linux path (converted to Proton's Z: drive) or a Windows path.
# In ./settings.sh you can also enter the game folder; it finds game_scarlett_master.exe.
GAME_EXE=''

# Linux paths. Leave PROTON_PATH empty to use the newest detected Proton.
PROTON_PATH=''
WINE_PREFIX="$HOME/.local/share/shadder/pfx"

# Values supported by the SHADDER engine.
RESOLUTION='1920x1080'
UPSCALER='xess'                 # off | dlss | fsr | xess
UPSCALER_MODE='quality'         # native | ultra quality | quality | balanced | performance | ultra performance
FRAME_GENERATION='off'         # off | 2x | 3x | 4x
FRAME_GENERATOR='xess'          # dlss | fsr | xess
