"""Run the Melvor automation policy checks against one managed source tree."""
import argparse
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path


def section(text, start, end):
    offset = text.index(start) + len(start)
    return text[offset:text.index(end, offset)]


def bank_method(source, name, optional=False):
    pattern = rf"^        (?:public|private) [^\n{{]*? {name}\("
    signature = re.search(pattern, source, flags=re.MULTILINE)
    if signature is None:
        if optional:
            return ""
        raise ValueError(f"Missing bank method {name}")
    end = re.search(r"^        \}", source[signature.start():], flags=re.MULTILINE)
    if end is None:
        raise ValueError(f"Missing closing brace for {name}")
    return source[signature.start():signature.start() + end.end()]


def render_fixture(project_root):
    def read(name):
        # Areas split into partial files (Name.cs, Name.*.cs) are read as one text.
        src = project_root / "src"
        parts = [src / f"{name}.cs"] + sorted(src.glob(f"{name}.*.cs"))
        return "\n".join(part.read_text(encoding="utf-8-sig") for part in parts)

    engine = read("SkillAutomationEngine")
    planner = read("SkillFocusAndGear")
    handlers = read("SkillAutomationHandlers")
    bank = ["ComputeBankSignature", "GetItemCount", "GetUsableItemCount",
            "TryOpenContainersFor", "TryOpenBankContainer", "TryOpenMasteryBatch", "OpenAndRecord", "OpenAllOpenablesKeepOne",
            "TryBuyShopItem"]
    sections = {
        "BANKMETHODS": "\n".join(bank_method(handlers, name, optional=name == "TryOpenBankContainer")
                                 for name in bank),
        "PREVIEW": section(engine,
                           "// Quest assignments have priority on their workers; the independent plan continues.",
                           "long reservedUpgradeGold ="),
        "SUPPLY": section(planner[planner.index("public static void BuildPlan("):],
                          "shopTargetName = string.Empty;", "int bankSig"),
        "COMBAT": section(handlers[handlers.index("public static string HandleCombat("):],
                          'if (combat == null) return "Combat unavailable";', "CombatFocusAutomation.ClearManagedPrayers(combat);"),
        "GEAR": section(planner, "// A bank copy is only extra when another copy is owned or equipped.",
                        "foreach (var iu in ctx.Cache.ItemUpgradeByOutput.Values)"),
    }
    sections["COMBAT"] += 'return "All off";\n            }'
    fixture = Path(__file__).with_name("Fixture.template").read_text(encoding="utf-8")
    for name, body in sections.items():
        marker = f"// {name}"
        if fixture.count(marker) != 1:
            raise ValueError(f"Expected one test fixture marker for {name}")
        fixture = fixture.replace(marker, body, 1)
    return "#pragma warning disable CS8632, CS0162, CS0219\n" + fixture


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project_root", type=Path, help="Directory containing the mod's src folder")
    options = parser.parse_args()
    fixture = render_fixture(options.project_root)
    with tempfile.TemporaryDirectory(prefix="MelvorChecks-") as work:
        source = Path(work) / "AutomationChecks.cs"
        source.write_text(fixture, encoding="utf-8")
        command = ("$ErrorActionPreference = 'Stop'\n"
                   "Add-Type -Path $env:MELVOR_REVIEW_FIXTURE -IgnoreWarnings\n"
                   "exit [ReviewTests]::Run()")
        process = subprocess.run(
            ["pwsh", "-NoProfile", "-NonInteractive", "-Command", command],
            env={**os.environ, "MELVOR_REVIEW_FIXTURE": str(source)},
        )
        return process.returncode


if __name__ == "__main__":
    sys.exit(main())
