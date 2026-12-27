from pathlib import Path
import sys

project = Path(__file__).resolve().parents[1]
tools = project / "tools"
if not (tools / "melvor_build.py").is_file():
    tools = project / "reference" / "tools"
sys.path.insert(0, str(tools))
from melvor_build import compare, report

def build(build_id):
    return {"schema": 1, "steam": {"buildid": build_id}, "engine": "4.7.2",
            "api": {}, "assets": {}, "data": {}, "files": {}}
def check(test, message):
    global checks
    if not test:
        raise AssertionError(message)
    checks += 1
    print("PASS " + message)

checks = 0
original, updated = build("123"), build("124")
original["files"] = {"Game.dll": {"sha256": "a"}, "old.dll": {"sha256": "x"}}
updated["files"] = {"Game.dll": {"sha256": "b"}, "new.dll": {"sha256": "y"}}
original["api"] = {"TickTimer": ["Stop", "Start"], "Removed": []}
updated["api"] = {"TickTimer": ["Start", "Restart"], "Added": []}
original["assets"] = {"Main.tscn": [1], "OldTheme": [2]}
updated["assets"] = {"Main.tscn": [2], "NewTheme": [3]}
original["data"] = {"Potato": {"Yield": "4", "Duration": "1000"}, "OldRecipe": {}}
updated["data"] = {"Potato": {"Yield": "6", "SeedCost": "3"}, "NewRecipe": {}}
delta = compare(original, updated)
check(delta["files"]["changed"]["Game.dll"]["after"]["sha256"] == "b" and delta["files"]["added"] == ["new.dll"]
      and delta["files"]["removed"] == ["old.dll"], "game files report additions, removals and content changes")
check(delta["api"]["changed"]["TickTimer"] == {"added_members": ["Restart"], "removed_members": ["Stop"]}
      and delta["api"]["added"] == ["Added"] and delta["api"]["removed"] == ["Removed"], "managed types identify changed signatures")
check(delta["assets"]["changed"]["Main.tscn"] == {"before": [1], "after": [2]}
      and delta["assets"]["removed"] == ["OldTheme"] and delta["assets"]["added"] == ["NewTheme"], "Godot scene and theme differences are visible")
check(delta["data"]["changed"]["Potato"] == {"Duration": {"before": "1000", "after": None},
      "SeedCost": {"before": None, "after": "3"}, "Yield": {"before": "4", "after": "6"}}
      and delta["data"]["added"] == ["NewRecipe"] and delta["data"]["removed"] == ["OldRecipe"],
      "game data shows new and removed definitions with before and after fields")
summary = report(delta)
check("Steam build 123 → 124" in summary and "Farming and Ranching" in summary and "action boundaries" in summary,
      "the human report flags potentially affected automation areas")
check("matches the baseline" in report(compare(original, original)), "identical builds report no changes")
try:
    compare({"schema": 0}, updated)
except ValueError:
    check(True, "an unsupported capture schema surfaces an explicit failure")
else:
    raise AssertionError("unsupported capture schema was accepted")
print(f"TOTAL {checks}/{checks} passed")
