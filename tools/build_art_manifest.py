"""Build the shipped art index with the same logical addresses as the runtime."""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def main():
    entries = {}
    paths = list((ROOT / "assets/art").rglob("*"))
    paths.append(ROOT / "scenes/templates/panel_frame_256.png")
    for path in sorted(paths):
        if not path.is_file() or path.suffix.lower() not in {".png", ".webp"}:
            continue
        relative = path.relative_to(ROOT).as_posix()
        if relative.startswith("assets/art/battle/spine/"):
            address = "spine/" + relative.removeprefix("assets/art/battle/spine/")
        elif relative.startswith("assets/art/exploration/terrain/"):
            address = "terrain/" + relative.removeprefix("assets/art/exploration/terrain/")
        else:
            address = relative.removeprefix("assets/")
        entries[address] = "res://" + relative
    output = ROOT / "assets/presentation/art_library.json"
    output.write_text(json.dumps(entries, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
