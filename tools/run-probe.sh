#!/bin/bash
# usage: run-probe.sh <mod dll>
cp "$1" $HOME/probe/Melvor2MultiSkillMod.dll
$HOME/pwsh76/pwsh -NoProfile -File $HOME/tools/build-probe.ps1 || exit 1
cd $HOME/probe && DOTNET_ROOT=$HOME/dotnet-root DOTNET_ROLL_FORWARD=Major timeout 170 xvfb-run -a -s "-screen 0 1920x1080x24" \
  $HOME/godot/Godot_v4.7.2-stable_mono_linux_x86_64/Godot_v4.7.2-stable_mono_linux.x86_64 --path $HOME/probe --rendering-driver opengl3 2>&1 \
  | grep -v "^\s*$" > $HOME/probe/run.log; echo "godot exit ${PIPESTATUS[0]}"
grep -E "PASS|FAIL|TOTAL|ERROR|rror|Exception" $HOME/probe/run.log | tail -${2:-15}
