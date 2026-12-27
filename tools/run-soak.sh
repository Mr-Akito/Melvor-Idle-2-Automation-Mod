#!/bin/bash
# usage: run-soak.sh <new|old> <hours> [timeout]
cd $HOME/soak && DOTNET_ROOT=$HOME/dotnet-root DOTNET_ROLL_FORWARD=Major timeout ${3:-175} xvfb-run -a \
  $HOME/godot/Godot_v4.7.2-stable_mono_linux_x86_64/Godot_v4.7.2-stable_mono_linux.x86_64 --headless --path $HOME/soak -- \
  moddir=$HOME/mods/$1 hours=$2 "gameroot=$HOME/mnt/Melvor Idle 2" save=${SAVE:-$HOME/soak-save.sav} $4 2>&1 | grep -E "SOAK|STATUS|FAIL|rror" | grep -v ALSA
