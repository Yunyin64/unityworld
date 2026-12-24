"""制作要求只包含游戏功能。导出时不读取本代绑定、图像或运行时样式。"""
from __future__ import annotations

import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
NEEDS = "tools/art/requirements.json"
DEFINITIONS = "tools/art/definitions.json"
# 与 GameDataMgr 的实际定义目录对应。战外修正不进入战斗状态栏。
SOURCES = {
    "card": "Card",
    "buff": "Modifier/CombatModifierDefines",
    "terrain": "TileDefines",
    "landmark": "LandMarkDefines",
    "behavior": "BehaviorCardDefines.json",
    "npcModifier": "Modifier/NpcModifierDefines.json",
    "tileModifier": "TileModifierDefines.json",
}
LEGACY_VISUAL = re.compile(r"#[A-Fa-f0-9]{6,8}\b|res://|[/\\].*\.(?:png|webp|svg)|\d+\s*(?:px|像素|[x×]\s*\d+)|"
                           r"提示词|美术风格|描边|配色|九宫格|底色|圆角|金边|透明背景|圆形|渐变|纹理|水墨|色调")
TITLE_KEYS = {"area", "name", "use"}


def unique(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"重复键 {key}")
        result[key] = value
    return result


def read_json(rel):
    return json.loads((ROOT / rel).read_text(encoding="utf-8-sig"), object_pairs_hook=unique)


def definition_needs():
    groups = read_json(DEFINITIONS)
    if not isinstance(groups, dict) or groups.keys() != SOURCES.keys():
        raise ValueError(f"{DEFINITIONS} 必须逐类覆盖玩法定义")
    entries = {}
    for group, block in groups.items():
        if not isinstance(block, dict) or set(block) != {"area", "use", "names"} or not isinstance(block["names"], dict):
            raise ValueError(f"{group} 只允许 area、use 和按 ID 登记的 names")
        for key, name in block["names"].items():
            if not key or key.strip() != key:
                raise ValueError(f"{group} 的定义标识无效")
            entries[f"{group}.{key}"] = {"name": name, "area": block["area"], "use": block["use"]}
    return entries


def requirements():
    needs = read_json(NEEDS)
    if not isinstance(needs, dict) or not needs:
        raise ValueError(f"{NEEDS} 应保留独立的功能要求")
    definitions = definition_needs()
    if needs.keys() & definitions.keys():
        raise ValueError("同一制作要求不能同时出现在功能表和定义表")
    needs.update(definitions)
    for key, item in needs.items():
        if not re.fullmatch(r"[\w.-]+", key) or not isinstance(item, dict) or set(item) != TITLE_KEYS:
            raise ValueError(f"{NEEDS} 中 {key} 只允许 area、name、use 三个字段")
        for value in item.values():
            if not isinstance(value, str) or not value.strip() or not value.isprintable() or LEGACY_VISUAL.search(value):
                raise ValueError(f"{NEEDS} 中 {key} 的要求为空或包含当代实现细节，请人工核对")
    return needs
