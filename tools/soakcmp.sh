#!/bin/bash
# usage: soakcmp.sh <modsubdir> <hours> <save> <out>
cd $HOME/soak && DOTNET_ROOT=$HOME/dotnet-root DOTNET_ROLL_FORWARD=Major timeout 178 xvfb-run -a $HOME/godot/Godot_v4.7.2-stable_mono_linux_x86_64/Godot_v4.7.2-stable_mono_linux.x86_64 --headless --path $HOME/soak -- moddir=$HOME/mods/$1 hours=$2 "gameroot=$HOME/mnt/Melvor Idle 2" save=$3 trace=Smithing > $4 2>&1
python3 - "$4" "$2" <<'PY'
import sys,re
f=open(sys.argv[1]).read(); H=float(sys.argv[2])*3600
xs=dict(re.findall(r'(\w+)=(\d+)',re.search(r'XPSTART (.*)',f).group(1))); xe=dict(re.findall(r'(\w+)=(\d+)',re.search(r'XPEND (.*)',f).group(1)))
gain={k:int(xe[k])-int(xs.get(k,0)) for k in xe if int(xe[k])-int(xs.get(k,0))>0}
rows=[(float(a),b) for a,b in re.findall(r'TRACE t=([\d.]+)s Smithing: (.*)',f)]+[(H,'')]
idle=sum(t2-t for (t,s),(t2,_) in zip(rows,rows[1:]) if s.startswith(('Need','Waiting','Recipe')))
last=[l for l in f.splitlines() if l.startswith('SOAK t=')][-1]
print('total XP/h %.0f | Smithing XP/h %.0f | Smithing idle %.0f%%'%(sum(gain.values())/(H/3600), gain.get('Smithing',0)/(H/3600), 100*idle/H))
print(' '.join(f'{k}:{v}' for k,v in sorted(gain.items(),key=lambda x:-x[1])))
print(last[:170])
PY
