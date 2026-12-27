"""Capture and compare the installed Windows Steam release without loading a save."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import struct


SCHEMA = 1
GAME_APP = "3218350"
REPORT_LIMIT = 25
TOPICS = {
    "Automation hooks and action boundaries": r"ActionComponent|CombatAction|TickTimer|SleepDetector|RunOfflineTicks",
    "Equipment, consumables, and healing": r"Equipment|Weapon|CombatFood|Healing|FoodCapability|Prayer|Bury",
    "Bank protection, spending, and shops": r"Inventory|Wallet|Shop|GoldPieces",
    "Helper recipes, yields, quests, and objectives": r"Recipe|Mastery|Quests?|Drops|Openable",
    "Farming and Ranching": r"Farming|Ranching|Enclosure|Maintenance|Potato",
    "Saves, resets, prestige, and game modes": r"Prestige|Rebirth|Reset|DeleteSave|Gamemode|SaveManager|Hardcore",
    "HUD, experience, and visuals": r"GameSidebar|Tooltip|Experience|NavigationButton|\.tscn|Theme|\.ctex",
}


def unpack(source, pattern):
    width = struct.calcsize(pattern)
    data = source.read(width)
    if len(data) != width:
        raise ValueError("Unexpected end of file")
    return struct.unpack(pattern, data)


def embedded_pack(source):
    source.seek(0x3C)
    (offset,) = unpack(source, "<I")
    source.seek(offset)
    if source.read(4) != b"PE\0\0":
        raise ValueError("Melvor2.exe is not a Windows PE file")
    _, sections, _, _, _, optional_header_size, _ = unpack(source, "<HHIIIHH")
    source.seek(optional_header_size, 1)
    for _ in range(sections):
        name, _, _, size, raw_offset, _ = unpack(source, "<8sIIII16s")
        if name.rstrip(b"\0") in {b"pck", b".pck"} and size > 0:
            source.seek(0, 2)
            if raw_offset + size > source.tell():
                raise ValueError("The embedded pack exceeds the executable length")
            return raw_offset, size
    raise ValueError("The executable has no embedded Godot pack")


def pack_index(source):
    base, size = embedded_pack(source)
    source.seek(base)
    magic, version, major, minor, patch, flags, content_offset, index_offset = unpack(source, "<4s5IQQ")
    if magic != b"GDPC" or version != 4 or flags & 1 or not 0 < content_offset < index_offset < size:
        raise ValueError(f"Unsupported Godot pack format {version} with flags {flags}")
    source.seek(base + index_offset)
    (count,) = unpack(source, "<I")
    entries = {}
    if not 0 < count <= 1_000_000:
        raise ValueError("Invalid Godot asset count")
    for _ in range(count):
        (path_size,) = unpack(source, "<I")
        if not 0 < path_size < 8192:
            raise ValueError("Invalid Godot asset path length")
        name = source.read(path_size).rstrip(b"\0").decode("utf-8").removeprefix("res://")
        position, length, digest, entry_flags = unpack(source, "<QQ16sI")
        if name in entries:
            raise ValueError(f"Duplicate Godot asset {name}")
        absolute = base + content_offset + position if flags & 2 else position
        if not base <= absolute <= base + size - length:
            raise ValueError(f"Asset outside the embedded pack {name}")
        entries[name] = (absolute, length, digest.hex(), entry_flags)
    return f"{major}.{minor}.{patch} (PCK {version})", entries


def file_fingerprint(path):
    with path.open("rb") as source:
        return {"bytes": path.stat().st_size, "sha256": hashlib.file_digest(source, "sha256").hexdigest()}


def json_text(value):
    return json.dumps(value, sort_keys=True, ensure_ascii=False, separators=(",", ":"))


def field_summary(value):
    encoded = json_text(value)
    return encoded if len(encoded) <= 120 else "sha256:" + hashlib.sha256(encoded.encode("utf-8")).hexdigest()


def object_key(row, index):
    if isinstance(row, dict):
        return next((str(row[key]) for key in ("ID", "Id", "id", "Key", "LocalID", "LocalId") if row.get(key)), f"#{index}")
    return row if isinstance(row, str) else f"#{index}"


def package_data(source, index):
    records = {}
    package_count = 0
    for path, (position, length, _, flags) in index.items():
        entry = PurePosixPath(path)
        if entry.suffix.lower() != ".json" or "data/packages" not in entry.parent.as_posix().lower():
            continue
        if flags & 1:
            raise ValueError(f"Game package {path} is encrypted")
        source.seek(position)
        data = json.loads(source.read(length).decode("utf-8-sig"))
        if not isinstance(data, dict):
            raise ValueError(f"Unexpected data package structure for {path}")
        package_count += 1

        def record(key, value):
            fields = value if isinstance(value, dict) else {"value": value}
            records[key] = {name: field_summary(field) for name, field in fields.items()}

        def rows(prefix, values):
            if not isinstance(values, list):
                record(prefix, values)
                return
            for index, row in enumerate(values):
                key = f"{prefix}/{object_key(row, index)}"
                if key in records:
                    key += f"#{index}"
                record(key, row)

        for group, value in data.items():
            if group == "Objects":
                for kind, objects in value.items():
                    rows(f"{path}/Objects/{kind}", objects)
            elif group == "EntityConfig":
                for entity, settings in value.items():
                    for field, definition in settings.items():
                        rows(f"{path}/EntityConfig/{entity}/{field}", definition)
            else:
                rows(f"{path}/{group}", value)
    if not package_count or not records:
        raise ValueError("No readable game data packages found")
    return records


def steam_metadata(game):
    manifest = game.parent.parent / f"appmanifest_{GAME_APP}.acf"
    if not manifest.is_file():
        return {"appid": GAME_APP, "buildid": "unknown"}
    values = dict(re.findall(r'^\s*"([^"]+)"\s*"([^"]*)"\s*$', manifest.read_text(encoding="utf-8-sig"), re.M))
    if values.get("appid") != GAME_APP or values.get("installdir") != game.name or not values.get("buildid", "").isdigit():
        raise ValueError(f"Steam manifest does not identify this game directory: {manifest}")
    return {key: values[key] for key in ("appid", "buildid", "LastUpdated") if key in values}


def capture(game, api, api_hash):
    exe = game / "Melvor2.exe"
    before = (steam_metadata(game), exe.stat().st_mtime_ns)
    managed = next(game.glob("data_GamesByMalcs.Melvor2_windows*/GamesByMalcs.Melvor2.dll"))
    files = {path.relative_to(game).as_posix(): file_fingerprint(path) for path in (exe, *sorted(managed.parent.iterdir()))
             if path.is_file() and path.suffix.lower() in {".exe", ".dll", ".json", ".pck"}}
    if files[managed.relative_to(game).as_posix()]["sha256"] != api_hash.lower():
        raise ValueError("The game assembly changed during API inspection. Run again after Steam finishes.")
    with exe.open("rb") as source:
        engine, index = pack_index(source)
        data = package_data(source, index)
    if before != (steam_metadata(game), exe.stat().st_mtime_ns):
        raise ValueError("Steam changed the installation during capture. Run the comparison after the update finishes.")
    return {
        "schema": SCHEMA, "steam": before[0], "engine": engine, "files": files,
        "api": api,
        "assets": {path: [digest, size, flags] for path, (_, size, digest, flags) in index.items()},
        "data": data,
    }


def differences(earlier, current):
    return {
        "added": sorted(current.keys() - earlier.keys()),
        "removed": sorted(earlier.keys() - current.keys()),
        "changed": {
            key: {"before": earlier[key], "after": current[key]}
            for key in sorted(earlier.keys() & current.keys()) if earlier[key] != current[key]
        },
    }


def assembly_changes(before, after):
    changes = differences(before, after)
    for name, detail in changes["changed"].items():
        old, new = set(detail["before"]), set(detail["after"])
        changes["changed"][name] = {"added_members": sorted(new - old), "removed_members": sorted(old - new)}
    return changes


def game_data_changes(before, after):
    changes = differences(before, after)
    for name, detail in changes["changed"].items():
        prior, current = detail["before"], detail["after"]
        changes["changed"][name] = {field: {"before": prior.get(field), "after": current.get(field)}
                                     for field in sorted(prior.keys() | current.keys()) if prior.get(field) != current.get(field)}
    return changes


def compare(baseline, installed):
    if baseline.get("schema") != SCHEMA or installed.get("schema") != SCHEMA:
        raise ValueError("Unsupported baseline schema. Keep that snapshot and capture a compatible one.")
    return {
        "baseline": baseline["steam"], "installed": installed["steam"],
        "engine": {"before": baseline["engine"], "after": installed["engine"]},
        "files": differences(baseline["files"], installed["files"]),
        "api": assembly_changes(baseline["api"], installed["api"]),
        "assets": differences(baseline["assets"], installed["assets"]),
        "data": game_data_changes(baseline["data"], installed["data"]),
    }


def report(delta):
    labels = {"files": "Game files", "api": "Managed types", "assets": "Godot assets", "data": "Game definitions"}
    version = delta["engine"]
    lines = ["# Melvor Idle 2 Steam build comparison", "",
             f"Steam build {delta['baseline']['buildid']} → {delta['installed']['buildid']}",
             f"Godot {version['before']} → {version['after']}", "",
             "| Surface | Added | Removed | Changed |", "| --- | ---: | ---: | ---: |"]
    names = set()
    for key, label in labels.items():
        rows = delta[key]
        lines.append(f"| {label} | {len(rows['added'])} | {len(rows['removed'])} | {len(rows['changed'])} |")
        for change in rows.values():
            names.update(change)
    if not names and delta["baseline"]["buildid"] == delta["installed"]["buildid"] and version["before"] == version["after"]:
        lines += ["", "The installed build matches the baseline across all captured surfaces."]
        return "\n".join(lines) + "\n"
    lines += ["", "The JSON report contains every diff, including individual definition fields and changed members.", ""]
    topics = [label for label, regex in TOPICS.items() if any(re.search(regex, name, re.I) for name in names)]
    if topics:
        lines += ["## Areas to review", ""] + [f"- {label}" for label in topics] + [""]
    for key, label in labels.items():
        rows = delta[key]
        examples = [f"- {status.capitalize()} `{name}`" for status in ("removed", "changed", "added") for name in rows[status]]
        if examples:
            lines += [f"## {label}", ""] + examples[:REPORT_LIMIT] + [""]
    return "\n".join(lines).rstrip() + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", required=True, type=Path)
    parser.add_argument("--api-json", required=True, type=Path)
    parser.add_argument("--api-hash", required=True)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--baseline", type=Path)
    args = parser.parse_args()
    game = args.game.resolve(strict=True)
    output = args.output.resolve()
    if output == game or output.is_relative_to(game):
        raise ValueError("Choose an output directory outside the Steam game folder.")
    api = json.loads(args.api_json.read_text(encoding="utf-8"))
    installed = capture(game, api, args.api_hash)
    output.mkdir(parents=True, exist_ok=True)
    build = installed["steam"]["buildid"]
    digest = installed["files"]["Melvor2.exe"]["sha256"][:12]
    name = f"steam-{build}-{digest}"
    snapshot = output / (name + ".json.gz")
    payload = json_text(installed)
    if snapshot.exists():
        with gzip.open(snapshot, "rt", encoding="utf-8") as saved:
            prior_payload = saved.read()
        if prior_payload != payload:
            content_sha = hashlib.sha256(payload.encode("utf-8")).hexdigest()[:12]
            name = f"{name}-{content_sha}"
            snapshot = output / (name + ".json.gz")
    if not snapshot.exists():
        with gzip.open(snapshot, "xt", encoding="utf-8") as out:
            out.write(payload)
    print(f"Snapshot {snapshot}")
    print(f"Steam build {build}, {len(installed['api'])} managed types, {len(installed['assets'])} Godot assets, {len(installed['data'])} game definitions")
    if args.baseline:
        with gzip.open(args.baseline, "rt", encoding="utf-8") as original:
            delta = compare(json.load(original), installed)
        markdown = output / f"{name}-comparison.md"
        markdown.write_text(report(delta), encoding="utf-8")
        (output / f"{name}-comparison.json").write_text(json_text(delta) + "\n", encoding="utf-8")
        print(f"Comparison report {markdown}")


if __name__ == "__main__":
    main()
