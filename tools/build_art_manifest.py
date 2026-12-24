"""Build the shipped art index with the same logical addresses as the runtime."""
import json
from pathlib import PurePosixPath

from art_requirements import ROOT, requirements, read_json
from art_theme import theme_outputs


def packed_entries(root=ROOT):
    """Godot rasterizes UI vectors. The content pack address remains a replaceable PNG."""
    entries = {}
    current = root / "tools/art/current.json"
    addresses = read_json(current)["addresses"] if current.is_file() else {}
    unused = set(addresses)
    paths = list((root / "assets/art").rglob("*"))
    paths.extend((root / "scenes").rglob("*"))
    for path in sorted(paths):
        if not path.is_file() or path.suffix.lower() not in {".png", ".webp", ".svg"}:
            continue
        relative = path.relative_to(root).as_posix()
        if relative.startswith("assets/art/battle/spine/"):
            address = "spine/" + relative.removeprefix("assets/art/battle/spine/")
        elif relative.startswith("assets/art/exploration/terrain/"):
            address = "terrain/" + relative.removeprefix("assets/art/exploration/terrain/")
        elif relative.startswith("assets/art/icons/buffs/"):
            address = "buffs/" + relative.removeprefix("assets/art/icons/buffs/")
        else:
            address = relative.removeprefix("assets/")
        if path.suffix.lower() == ".svg":
            address = address[:-4] + ".png"
        # 文件归类可以调整。已发布的内容包依旧能按同一逻辑地址替换对应部件。
        if relative in addresses:
            address = addresses[relative]
            unused.remove(relative)
            if (not isinstance(address, str) or not address.endswith((".png", ".webp"))
                    or PurePosixPath(address).is_absolute() or any(c in address for c in ('\\', ':', '"', '\n', '\r'))
                    or any(part in ('', '.', '..') for part in address.split('/')) or address.startswith("src/")):
                raise ValueError(f"非法图片地址 {relative}  {address!r}")
        if address in entries:
            raise ValueError(f"重复的随包地址 {address}，涉及 {entries[address]} 和 {relative}")
        entries[address] = "res://" + relative
    if unused:
        raise ValueError("逻辑地址缺少原件 " + "、".join(sorted(unused)))
    return entries


def usage_entries(packed, requirements, current):
    """从双向绑定生成浏览信息，不用现存图片反推永久要求。"""
    addresses = {resource.removeprefix("res://"): address for address, resource in packed.items()}
    uses = {}
    for key, files in current["bindings"].items():
        item = requirements[key]
        for file in files:
            address = file[4:] if file.startswith("src/") else addresses.get(file)
            if not address or not address.endswith((".png", ".webp")):
                continue
            scope = item["area"]
            uses.setdefault(address, []).append(f'{scope} · {item["name"]}')
    for file, reason in current["unassigned"].items():
        address = file[4:] if file.startswith("src/") else addresses.get(file)
        if address:
            uses[address] = [reason]
    return dict(sorted(uses.items()))


def shared_entries(current):
    # 客户端只需知道哪些定义明确使用了公共表现。缺少专用映射仍应报告。
    return {member: target for target, members in current["shared"].items() for member in members}


def main():
    entries = packed_entries()
    current = read_json("tools/art/current.json")
    uses = usage_entries(entries, requirements(), current)
    outputs = theme_outputs(entries)
    for name, data in (("art_library", entries), ("art_usage", uses), ("art_shared", shared_entries(current))):
        outputs[f"assets/presentation/{name}.json"] = json.dumps(data, ensure_ascii=False, indent=2) + "\n"
    # 只更新有差异的派生资源，避免 Godot 因时间戳变动重载整个主题。
    for file, text in outputs.items():
        output = ROOT / file
        if output.is_file() and output.read_text(encoding="utf-8-sig") == text:
            continue
        output.parent.mkdir(exist_ok=True, parents=True)
        output.write_text(text, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
