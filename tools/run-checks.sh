#!/bin/bash
# Run the project's regression checks on Linux with PowerShell 7.6 (.NET 10, matching the game).
# Copies tests to a scratch dir and converts Windows separators inside quoted path literals only.
ROOT="$1"; export PATH=$HOME/pwsh76:$PATH; W=$HOME/testrun
rm -rf $W; mkdir -p $W/reference; cp -r "$ROOT/tests" $W/tests; cp -r "$ROOT/reference/tools" $W/reference/
python3 - "$W/tests" <<'PY'
import re,sys,os
d=sys.argv[1]
pat=re.compile(r"(?<=['\"])((?:[A-Za-z0-9_.+-]+\\)+[A-Za-z0-9_.+-]+)(?=['\"])")
for f in os.listdir(d):
    p=os.path.join(d,f)
    if f.endswith(('.ps1','.py')):
        s=open(p,encoding='utf-8-sig').read()
        s=s.replace("$MELVOR2_GAME_DIR", os.path.expanduser("~/mnt/Melvor Idle 2"))
        if f.endswith('.ps1'): s=pat.sub(lambda m:m.group(1).replace('\\','/'),s)
        open(p,'w',encoding='utf-8').write(s)
PY
cd "$ROOT"
for t in Automation BuildTracker; do echo "== $t"; python3 $W/tests/Check-$t.py "$ROOT" 2>&1 | tail -3; done
for t in Combat CombatPlanning ControlPolicy Crafting HelperQueue NativeWallet PlannerInsights RareEvents SkillStatus CoreFixes Section4; do
  echo "== $t"; pwsh -NoProfile -File $W/tests/Check-$t.ps1 -ProjectRoot "$ROOT" 2>&1 | tail -4; echo "exit ${PIPESTATUS[0]}"
done
