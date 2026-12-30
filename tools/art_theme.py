"""把本代控件配置展开为 Godot 原生资源。工具本身不持有任何一代的颜色、字号或形状。"""
from __future__ import annotations

import math
import re

from art_requirements import read_json

DESIGN = "assets/presentation/ui_theme.json"
PALETTE = "assets/presentation/ui_colors.json"
STYLE_DIR = "assets/presentation/ui/"
THEME_DIR = "assets/presentation/themes/"
TEXTURE_DIR = "assets/presentation/textures/"
UI = "assets/presentation/ui_visuals.json"


def identifier(value):
    if not isinstance(value, str) or not re.fullmatch(r"[A-Za-z][A-Za-z0-9_]*", value):
        raise ValueError(f"无效的主题标识 {value!r}")
    return value


def number(value):
    if type(value) not in (int, float) or not math.isfinite(value):
        raise ValueError(f"主题参数必须是有限数值 {value!r}")
    return str(value)


def color(design, palette, name):
    # 文字和状态取公用配色。大于 1 的高亮倍率不能压进八位色值。
    if name in design["tints"]:
        rgba = design["tints"][name]
        if not isinstance(rgba, list) or len(rgba) != 4:
            raise ValueError(f"{name} 需要四个颜色倍率")
        return "Color(" + ", ".join(map(number, rgba)) + ")"
    value = palette[name].removeprefix("#")
    if not re.fullmatch(r"[\da-fA-F]{6}([\da-fA-F]{2})?", value):
        raise ValueError(f"{name} 需要 RGB 或 RGBA 色值")
    rgba = bytes.fromhex(value + ("ff" if len(value) == 6 else ""))
    return "Color(" + ", ".join(f"{v/255:.7g}" for v in rgba) + ")"


def read_design():
    design = read_json(DESIGN)
    # 共用底图和着色后再选择九宫格，列表和正文可以从同一张图取不同区域。
    styles = design["styles"].copy()
    for name, spec in styles.items():
        style = spec.copy()
        if "surface" in style:
            base = styles[style.pop("surface")]
            if "image" not in base or style.keys() - {"padding", "expand", "tint", "patch"}:
                raise ValueError(f"{name} 共享底板时只能指定边距、外扩、着色和九宫格")
            style = {**base, **style}
        if "patch" in style:
            patch = design["patches"][style.pop("patch")]
            if patch.keys() != {"region", "slice"} or len(patch["region"]) != 4:
                raise ValueError(f"{name} 的九宫格需要裁切矩形和切片边距")
            style.update(patch)
        design["styles"][name] = style
    return design


def style_resource(design, palette, packed, style):
    # resource_name 保存可覆盖的逻辑地址，编辑器和实际运行使用同一原件。
    address = style["image"]
    lines = ['[gd_resource type="StyleBoxTexture" format=3]', "",
             f'[ext_resource type="Texture2D" path="{packed[address]}" id="Image"]', "",
             "[resource]", f'resource_name = "{address}"']
    for key, prop in (("padding", "content_margin"), ("slice", "texture_margin"), ("expand", "expand_margin")):
        if key not in style:
            continue
        margins = style[key]
        if isinstance(margins, (int, float)):
            margins = [margins] * 4
        if len(margins) == 2:
            margins = margins * 2
        if len(margins) != 4:
            raise ValueError(f"{address} {key} 需要统一值、水平垂直值或左上右下四个值")
        for side, value in zip(("left", "top", "right", "bottom"), margins):
            lines.append(f"{prop}_{side} = {number(value)}")
    lines.append('texture = ExtResource("Image")')
    if "region" in style:
        lines.append("region_rect = Rect2(" + ", ".join(map(number, style["region"])) + ")")
    if "tint" in style:
        lines.append("modulate_color = " + color(design, palette, style["tint"]))
    if "center" in style:
        if not isinstance(style["center"], bool):
            raise ValueError("九宫格中心开关必须为布尔值")
        lines.append(f'draw_center = {str(style["center"]).lower()}')
    if unknown := style.keys() - {"image", "slice", "region", "padding", "expand", "tint", "center"}:
        raise ValueError(f"未知样式字段 {sorted(unknown)}")
    return "\n".join(lines) + "\n"


def theme_resource(design, palette, profile):
    uses = {}
    buttons = {}

    def external(name, kind):
        if not re.fullmatch(r"(parts/)?[a-z][a-z0-9_]*", name):
            raise ValueError(f"无效的样式名 {name}")
        style = STYLE_DIR + name + ".tres"
        key = name.replace("/", "_")
        uses[key] = f'[ext_resource type="{kind}" path="res://{style}" id="{key}"]'
        return f'ExtResource("{key}")'

    def style_ref(name):
        # 同一主题中各字号、控件复用同一状态。底板、边框和角花仍指向可换图的原生资源。
        button = design.get("buttonStyles", {}).get(name)
        if button is None:
            return external(name, "StyleBox")
        if name not in buttons:
            identifier(name)
            uses["button_script"] = ('[ext_resource type="Script" '
                                     'path="res://scripts/client/ui/ButtonStyleBox.cs" id="button_script"]')
            x, y = map(number, button["padding"])
            buttons[name] = "\n".join([
                f'[sub_resource type="StyleBox" id="{name}"]',
                f'content_margin_left = {x}', f'content_margin_top = {y}',
                f'content_margin_right = {x}', f'content_margin_bottom = {y}',
                'script = ExtResource("button_script")',
                'Face = ' + external(button["face"], "StyleBox"),
                'Frame = ' + external(button["frame"], "StyleBox"),
                'Corners = ' + external(design["buttonCorners"], "StyleBox"),
                ""])
        return f'SubResource("{name}")'

    uid = profile["uid"]
    if not re.fullmatch(r"uid://[0-9a-z]+", uid):
        raise ValueError(f"主题 UID 错误 {uid}")
    body = ["[resource]", "default_font = " + external(design["font"], "SystemFont"),
            "default_font_size = " + number(design["sizes"][design["defaultSize"]])]
    # 同一控件的公共属性只维护一次。局部主题只列自己确实需要覆盖的项。
    controls = {name: dict(rules) for name, rules in design["common"].items()}
    for name, rules in profile["controls"].items():
        controls.setdefault(name, {}).update(rules)
    for name, rules in controls.items():
        identifier(name)
        for prop, value in rules.items():
            if prop == "base_type":
                raw = f'&"{identifier(value)}"'
            else:
                group, key = prop.split("/", 1)
                identifier(key)
                if group == "styles":
                    raw = style_ref(value)
                elif group == "fonts":
                    raw = external(value, "SystemFont")
                elif group == "colors":
                    raw = color(design, palette, value)
                elif group == "font_sizes":
                    raw = number(design["sizes"][value])
                elif group == "constants":
                    raw = number(value)
                else:
                    raise ValueError(f"未知主题设置 {name}/{prop}")
            body.append(f"{name}/{prop} = {raw}")
    return "\n".join([f'[gd_resource type="Theme" format=3 uid="{uid}"]', "",
                      *sorted(uses.values()), "", *buttons.values(), *body]) + "\n"


def theme_outputs(packed):
    design, palette = read_design(), read_json(PALETTE)
    if palette.keys() & design["tints"].keys():
        raise ValueError("配色与高亮倍率不能重名")
    if not all(type(value) is int and value > 0 for value in design["sizes"].values()):
        raise ValueError("字号必须是正整数")
    result = {}
    for key, style in design["styles"].items():
        name = STYLE_DIR + identifier(key) + ".tres"
        result[name] = style_resource(design, palette, packed, style)
    for key, profile in design["profiles"].items():
        name = THEME_DIR + identifier(key) + ".tres"
        result[name] = theme_resource(design, palette, profile)
    # 全图用 CanvasTexture，以便保留战场远山的平铺。只有确实要裁图时才用 AtlasTexture。
    for key, entry in read_json(UI)["sceneImages"].items():
        address = entry["texture"]
        region = entry.get("region")
        kind = "AtlasTexture" if region else "CanvasTexture"
        lines = [f'[gd_resource type="{kind}" format=3]', "",
                 f'[ext_resource type="Texture2D" path="{packed[address]}" id="Source"]',
                 "", "[resource]", f'resource_name = "{address}"']
        if region:
            if len(region) != 4:
                raise ValueError(f"{key} 裁切需要四个数")
            lines += ['atlas = ExtResource("Source")', "region = Rect2(" + ", ".join(map(number, region)) + ")"]
        else:
            lines.append('diffuse_texture = ExtResource("Source")')
        result[TEXTURE_DIR + identifier(key) + ".tres"] = "\n".join(lines) + "\n"
    return result
