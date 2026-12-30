"""只读盘点。清单来自人工确认的用途，磁盘扫描只能揭示差异，不能新增要求。"""
from __future__ import annotations

import hashlib
import json
import math
import os
import re
import struct
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict
from pathlib import Path, PurePosixPath

from art_requirements import DEFINITIONS, ROOT, SOURCES, definition_needs, read_json, requirements
from art_theme import DESIGN, PALETTE, STYLE_DIR, TEXTURE_DIR, THEME_DIR, UI, read_design, theme_outputs
from build_art_manifest import packed_entries, shared_entries, usage_entries

CURRENT = "tools/art/current.json"
INDEX = "assets/presentation/art_library.json"
USAGE = "assets/presentation/art_usage.json"
SHARED = "assets/presentation/art_shared.json"
IMAGES = {".png", ".webp", ".svg", ".jpg", ".jpeg", ".bmp", ".tga", ".dds", ".ktx", ".ktx2", ".exr", ".hdr"}
ART = IMAGES | {".gdshader", ".gdshaderinc", ".material", ".glb", ".gltf", ".fbx", ".ttf", ".otf", ".woff", ".woff2"}
# 非美术数据、来源说明和授权文件不能随画面清空。
PROTECTED = {"assets/presentation/keyword_labels.json", "assets/art/exploration/terrain3d/tideborn/shared-ink-resources.json"}
AREAS = ("assets/art", "assets/presentation", "scenes", "src")
RESOURCE = re.compile(r'res://([^"\r\n{}$?]+\.(?:png|svg|webp|jpg|jpeg|tres|tscn|gdshader(?:inc)?|glb|fbx|otf|ttf|json))(?=["\s])')
DRAW = re.compile(r'\b(Draw(?:Rect|Circle|Arc|Ellipse|Polygon|ColoredPolygon|Polyline(?:Colors)?|Multi(?:line|Line)'
                  r'(?:Colors)?|Line|DashedLine|Primitive)|CanvasItemAdd(?:Rect|Circle|Polygon|Line|Polyline))\s*\('
                  r'|\bnew\s+(Polygon2D|Line2D|ArrayMesh|MultiMesh)\b')
METHOD = re.compile(r'^\s*(?:public|private|protected|internal)\s+[^=;{}()]*?\s+(\w+)\s*\(')
COLOR_KEY = re.compile(r'\bUiPalette\.(?:Get|Hex)\("([^"]+)"')
LITERAL_COLOR = re.compile(r'"#[\da-fA-F]{6}(?:[\da-fA-F]{2})?"|\b(?:new(?:\s+Color)?|Color\.FromString)\s*\(\s*"'
                           r'[\da-fA-F]{6}(?:[\da-fA-F]{2})?"|(?:new\s+Color|Color\.Color8|\bColor\s+\w+\s*=\s*new)'
                           r'\s*\(\s*[\d.]+f?\s*,\s*[\d.]+f?\s*,\s*[\d.]+f?')
FIXED_STYLE = re.compile(r'\bnew\s+(?:StyleBoxFlat|StyleBoxTexture|Gradient(?:Texture[12]D)?|Shader|BoxMesh|CylinderMesh|'
                         r'SphereMesh|PlaneMesh|QuadMesh|PrismMesh|CapsuleMesh|TorusMesh)\b|\bshader_type\s+(?:canvas_item|spatial)'
                         r'|AddThemeFontSizeOverride\("[^"]+",\s*\d+|\bfontSize:\s*\d+')
LOCAL_STYLE = re.compile(r'^\[sub_resource type="(?:StyleBox\w+|SystemFont|Theme|LabelSettings|AtlasTexture|Gradient\w*|'
                         r'\w*Material\w*|Shader|\w*Mesh|Sky|Environment)"|^\[ext_resource .*?path="[^"]+\.(?:png|webp|svg|jpg|jpeg|ttf|otf)"'
                         r'|^(?:theme_override_(?:fonts|font_sizes|colors)/|theme_override_constants/(?:outline_size|shadow_offset_[xy])'
                         r'|region\s*=\s*Rect2\()|=\s*(?:Color|PackedColorArray)\(')


def is_art(rel):
    """独立于绑定表的白名单。绑定错误绝不能令工具选中源代码、业务配置或外部包。"""
    if rel == "icon.svg":
        return True
    if rel in PROTECTED or not rel.startswith(tuple(d + "/" for d in AREAS)):
        return False
    ext = PurePosixPath(rel).suffix.lower()
    if ext in ART:
        return True
    if ext == ".tres":
        return rel.startswith(("assets/art/", "assets/presentation/", "scenes/"))
    return ext == ".json" and rel.startswith(("assets/presentation/", "assets/art/battle/spine/", "src/animation/duel/"))


def is_link(path):
    return path.is_symlink() or (hasattr(path, "is_junction") and path.is_junction())


def safe_path(rel):
    # PurePosixPath 会折叠点和斜线，先检查原字符串。拒绝 Windows 盘符、流名和链接目录。
    if not rel or any(c in rel for c in ("\\", ":", "\0")) or any(
        part in ("", ".", "..") or part.endswith((" ", ".")) for part in rel.split("/")
    ):
        raise ValueError(f"不安全的相对路径 {rel!r}")
    path = ROOT
    for part in rel.split("/"):
        path = path / part
        if is_link(path) or path.is_reserved():
            raise ValueError(f"不访问链接或保留路径 {rel}")
    if not path.resolve().is_relative_to(ROOT):
        raise ValueError(f"越出工程目录 {rel}")
    return path


def image_size(path):
    """只读文件头和 SVG 画布，检查切片的坐标系，不解码或修改图片。"""
    if path.suffix.lower() == ".svg":
        root = ET.parse(path).getroot()
        if root.tag.split("}")[-1] != "svg":
            raise ValueError("SVG 根节点错误")
        if "width" in root.attrib and "height" in root.attrib:
            values = [root.attrib[k].removesuffix("px") for k in ("width", "height")]
            if all(v.replace(".", "", 1).isdigit() for v in values):
                return tuple(int(float(v)) for v in values)
        if "viewBox" in root.attrib:
            return tuple(int(float(v)) for v in root.attrib["viewBox"].replace(",", " ").split()[-2:])
        return None
    with path.open("rb") as stream:
        head = stream.read(32)
    if path.suffix.lower() == ".png":
        if head[:8] != b"\x89PNG\r\n\x1a\n" or head[12:16] != b"IHDR":
            raise ValueError("PNG 文件头错误")
        return struct.unpack(">II", head[16:24])
    if path.suffix.lower() == ".webp":
        if head[:4] != b"RIFF" or head[8:12] != b"WEBP":
            raise ValueError("WebP 文件头错误")
        if head[12:16] == b"VP8X":
            return tuple(int.from_bytes(head[i:i + 3], "little") + 1 for i in (24, 27))
        if head[12:16] == b"VP8L":
            bits = int.from_bytes(head[21:25], "little")
            return (bits & 16383) + 1, ((bits >> 14) & 16383) + 1
        if head[12:16] == b"VP8 ":
            return tuple(n & 16383 for n in struct.unpack("<HH", head[26:30]))
    return None


def inventory():
    found, links = set(), []
    for folder in AREAS:
        if is_link(ROOT / folder):
            links.append(folder)
            continue
        for base, dirs, files in os.walk(ROOT / folder, onerror=raise_walk_error):
            for name in list(dirs):
                path = Path(base) / name
                if is_link(path):
                    dirs.remove(name)
                    links.append(path.relative_to(ROOT).as_posix())
            for name in files:
                path = Path(base) / name
                rel = path.relative_to(ROOT).as_posix()
                if is_link(path):
                    links.append(rel)
                elif is_art(rel):
                    found.add(rel)
    if is_link(ROOT / "icon.svg"):
        links.append("icon.svg")
    elif (ROOT / "icon.svg").is_file():
        found.add("icon.svg")
    return found, links


def raise_walk_error(error):
    raise error


def file_hash(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def model_nodes(path):
    """读取 GLB 目录和数据边界，不加载 Godot，也不创建临时模型。"""
    with path.open("rb") as stream:
        magic, version, size, length, chunk = struct.unpack("<4s4I", stream.read(20))
        if (magic != b"glTF" or version != 2 or size != path.stat().st_size
                or length > size - 20 or chunk != 0x4e4f534a):
            raise ValueError("GLB 文件头、版本或总长度不符")
        model = json.loads(stream.read(length))
        binary, kind = struct.unpack("<II", stream.read(8))
        if kind != 0x004e4942 or binary != size - stream.tell() or model["buffers"][0]["byteLength"] > binary:
            raise ValueError("GLB 数据段不完整")
    for view in model["bufferViews"]:
        start = view.get("byteOffset", 0)
        if view["buffer"] != 0 or start < 0 or view["byteLength"] <= 0 or start + view["byteLength"] > binary:
            raise ValueError("GLB 数据越界")
    result = []
    for node in model["nodes"]:
        if "mesh" not in node:
            continue
        if not 0 <= node["mesh"] < len(model["meshes"]):
            raise ValueError("GLB 网格编号越界")
        mesh = model["meshes"][node["mesh"]]
        if not mesh["primitives"] or any("POSITION" not in part["attributes"] for part in mesh["primitives"]):
            raise ValueError("GLB 网格缺少顶点")
        result.append(node.get("name", ""))
    if not result:
        raise ValueError("GLB 没有可显示的网格")
    return result


def blank_current():
    return {group: {} for group in ("bindings", "screens", "unassigned", "dynamic", "shared", "omitted", "addresses")}


def read_current():
    if not (ROOT / CURRENT).is_file():
        return blank_current()
    value = read_json(CURRENT)
    if not isinstance(value, dict) or value.keys() != blank_current().keys():
        raise ValueError(f"{CURRENT} 的结构不完整")
    for group, records in value.items():
        if not isinstance(records, dict):
            raise ValueError(f"{CURRENT} 的 {group} 应为对象")
        for key, items in records.items():
            if group == "dynamic":
                if (not isinstance(items, dict) or not isinstance(items.get("methods"), dict)
                        or not items["methods"] or not all(method and isinstance(calls, dict) and calls
                            and all(name and type(n) is int and n > 0 for name, n in calls.items())
                            for method, calls in items["methods"].items())
                        or not isinstance(items.get("reason"), str) or not items["reason"].strip()):
                    raise ValueError(f"{key} 需要列出动态绘制方法及理由")
            elif group in ("unassigned", "omitted", "addresses"):
                if not isinstance(items, str) or not items.strip():
                    raise ValueError(f"{group} 中 {key} 需要有效内容")
            elif not isinstance(items, list) or not all(isinstance(v, str) and v.strip() for v in items):
                raise ValueError(f"{key} 的内容应为字符串列表")
    return value


class Audit:
    """一次读取全部目录。错误是确定的缺口，观察项留给重建时判断。"""

    def __init__(self):
        self.needs = requirements()
        self.current = read_current()
        self.definitions = definition_needs()
        self.shared = {}
        self.definition_counts = defaultdict(Counter)
        self.found, self.links = inventory()
        self.errors = []
        self.notes = []
        self.review = []
        self.embedded = []
        self.code = {}
        self.colors = defaultdict(list)
        self.font_sizes = defaultdict(list)
        self.sizes = {}
        self.models = {}
        self.variations = {}
        self.pose_sets = {}
        self.scene_count = 0
        self.refs = defaultdict(set)
        self.roles = defaultdict(set)
        self.addresses = {}
        self.screens = {p.relative_to(ROOT).as_posix() for p in (ROOT / "scenes").rglob("*.tscn")
                        if "tests" not in p.relative_to(ROOT).parts}
        for key, files in self.current["bindings"].items():
            for file in files:
                self.roles[file].add(key)
        self.recorded = set(self.roles) | set(self.current["unassigned"]) | {INDEX, USAGE, SHARED}

    def error(self, kind, item, message):
        self.errors.append(f"{kind} · {item}  {message}")

    def run(self):
        self.compare()
        self.incomplete = bool(self.errors)
        self.images()
        self.indexes()
        self.references()
        self.native_resources()
        self.theme()
        self.mappings()
        before = len(self.errors)
        self.game_definitions()
        self.incomplete |= len(self.errors) > before
        self.errors = sorted(set(self.errors))
        self.notes = sorted(set(self.notes))
        return self

    def compare(self):
        for link in self.links:
            self.error("链接", link, "不能作为受管文件")
        # 只有显式列出的定义可以共用。新加一张牌，即使游戏有通用回退，也必须重新审核。
        bindings = self.current["bindings"]
        omitted = self.current["omitted"]
        for target, members in self.current["shared"].items():
            if not members or not bindings.get(target) or target not in self.needs:
                self.error("缺共用实现", target, CURRENT)
            for key in members:
                if key in self.shared or key in bindings or key in omitted or key not in self.definitions:
                    self.error("共用登记冲突", key, target)
                self.shared[key] = target
        for key in omitted:
            if key not in self.definitions or key in bindings:
                self.error("无须表现登记冲突", key, CURRENT)
        for key in self.needs:
            if not bindings.get(key) and key not in self.shared and key not in omitted:
                self.error("待制作", key, self.needs[key]["name"])
        for key, files in self.current["bindings"].items():
            if key not in self.needs:
                self.error("用途未登记", key, CURRENT)
            if len(files) != len(set(files)):
                self.error("重复登记", key, CURRENT)
        for file in self.recorded - self.found:
            self.error("缺文件" if is_art(file) else "越界登记", file, "、".join(sorted(self.roles.get(file, ()))))
        for file in self.found - self.recorded:
            self.error("素材未登记", file, "请关联功能或说明保留原因")
        for file in self.found:
            if file.startswith("scenes/"):
                self.error("素材混入场景目录", file, "原件与本代实现请归入 assets 或 src")
        # 错放的图片也要报告，不能扩大清空工具的删除范围。
        for base in ("assets", "scripts/client"):
            for file in (ROOT / base).rglob("*"):
                rel = file.relative_to(ROOT).as_posix()
                if file.suffix.lower() in IMAGES and not is_art(rel):
                    self.error("图片在美术目录外", rel, "请核对用途及所在目录")
        for file in ROOT.iterdir():
            if file.is_file() and file.suffix.lower() in IMAGES and file.name != "icon.svg":
                self.error("图片在游戏根目录", file.name, "请核对用途及所在目录")
        for file, reason in self.current["unassigned"].items():
            if file in self.roles:
                self.error("重复归类", file, "已经分配了用途")
            self.notes.append(f"待确认 · {file}  {reason}")
        bindings = self.current["screens"]
        for path in self.screens | set(bindings):
            if path not in self.screens:
                self.error("场景已失效", path, CURRENT)
            if not bindings.get(path):
                self.error("场景未登记", path, "补充界面用途")
            for role in bindings.get(path, []):
                if role not in self.needs:
                    self.error("场景用途未知", path, role)

    def images(self):
        digests = defaultdict(list)
        for file in sorted(self.found):
            if file.endswith(".glb"):
                try:
                    self.models[file] = model_nodes(safe_path(file))
                except (OSError, ValueError, struct.error, KeyError, TypeError, IndexError, AttributeError) as exc:
                    self.error("模型不可读", file, str(exc))
                continue
            if PurePosixPath(file).suffix.lower() not in IMAGES:
                continue
            try:
                path = safe_path(file)
                digests[file_hash(path)].append(file)
                size = image_size(path)
                if size is not None and (len(size) != 2 or min(size) <= 0):
                    raise ValueError("尺寸无效")
                self.sizes[file] = size
            except (OSError, ValueError, struct.error, ET.ParseError) as exc:
                self.error("图片不可读", file, str(exc))
        for files in digests.values():
            if len(files) > 1:
                self.notes.append("内容相同 · " + " ↔ ".join(files))

    def indexes(self):
        if self.links:
            return
        try:
            packed = packed_entries()
            for key, resource in packed.items():
                self.addresses[key] = resource.removeprefix("res://")
            for file in sorted(self.found):
                if file.startswith("src/"):
                    if file[4:] in self.addresses:
                        self.notes.append(f"本地覆盖 · {file}  覆盖随包文件 {self.addresses[file[4:]]}")
                    self.addresses[file[4:]] = file
            for name, expected in ((INDEX, packed), (USAGE, usage_entries(packed, self.needs, self.current)),
                                   (SHARED, shared_entries(self.current))):
                if name not in self.found:
                    continue
                actual = read_json(name)
                if not isinstance(actual, dict):
                    raise ValueError(f"{name} 必须是对象")
                for address in actual.keys() | expected.keys():
                    if actual.get(address) != expected.get(address):
                        self.error("索引不一致", name, address)
        except (OSError, ValueError, KeyError, TypeError) as exc:
            self.error("索引无法生成", INDEX, str(exc))

    def reference(self, name, site, region=None):
        if not isinstance(name, str) or not name:
            self.error("引用为空", site, str(name))
            return None
        if name.startswith("res://"):
            target = name[6:]
        else:
            target = self.addresses.get(name.removeprefix("src/"), name)
        self.refs[target].add(site)
        if target not in self.found:
            self.error("引用缺失", site, name)
        if region is not None:
            size = self.sizes.get(target)
            if not isinstance(region, (list, tuple)) or len(region) != 4 or not all(
                    type(v) in (int, float) and math.isfinite(v) for v in region):
                self.error("区域无效", site, str(region))
            else:
                x, y, w, h = region
                if min(x, y) < 0 or min(w, h) <= 0 or (size and (x + w > size[0] or y + h > size[1])):
                    self.error("区域越界", site, f"{target}  区域 {region}  尺寸 {size}")
        return target

    def references(self):
        # 测试场景也不能嵌入另一套样式。校验夹具的取图引用，保留其用于断言的样本值。
        sources = [ROOT / "project.godot"]
        for folder, pattern in (("scenes", "*.tscn"), ("scripts/client", "*.cs")):
            sources.extend((ROOT / folder).rglob(pattern))
        sources.extend(ROOT / p for p in self.found if p.endswith((".tres", ".gdshader", ".gdshaderinc")))
        for path in sorted(sources):
            name = path.relative_to(ROOT).as_posix()
            try:
                text = safe_path(name).read_text(encoding="utf-8-sig")
            except (OSError, ValueError) as exc:
                self.error("无法读取", name, str(exc))
                continue
            is_cs = name.endswith(".cs")
            lines = text.splitlines()
            production = is_cs and not any(token in path.stem for token in ("Fixture", "Check", "Verification"))
            if production:
                self.code[name] = text
                # 即使常量后面拼了文件名，也要核对真实资源，而不能只认整段字面量。
                for key, prefix in re.findall(r'const string (\w+) = "res://([^"]+/)";', text):
                    for suffix in re.findall(r'\b' + re.escape(key) + r'\s*\+\s*"([^"]+\.\w+)"', text):
                        if is_art(prefix + suffix):
                            self.reference("res://" + prefix + suffix, f"{name} / {key}")
            method = ""
            hits = defaultdict(list)
            calls = defaultdict(Counter)
            inline = []
            justified = self.current["dynamic"].get(name, {})
            for line_no, line in enumerate(lines, 1):
                if line.lstrip().startswith(("//", ";", "/*")):
                    continue
                site = f"{name}:{line_no}"
                if name.endswith(".tscn") and (role := re.fullmatch(r'ColorRole = "([^"]+)"', line)):
                    self.colors[role[1]].append(site)
                for match in RESOURCE.finditer(line):
                    target = match.group(1)
                    if is_art(target):
                        self.reference("res://" + target, site)
                        if production and target.startswith("assets/art/ui/"):
                            self.error("绕过界面资源表", site, target)
                    elif target.endswith(".tscn") and not safe_path(target).is_file():
                        self.error("子场景缺失", site, target)
                if production:
                    match = METHOD.match(line)
                    if match:
                        method = match[1]
                    for draw in DRAW.finditer(line):
                        hits[method].append(line_no)
                        calls[method][draw[1] or draw[2]] += 1
                    for role in COLOR_KEY.findall(line):
                        self.colors[role].append(site)
                    for size in re.findall(r'UiPalette\.FontSize\("([^"]+)"\)', line):
                        self.font_sizes[size].append(site)
                    if LITERAL_COLOR.search(line):
                        self.error("代码内固定颜色", site, "请移到本代主题或配色表")
                    if FIXED_STYLE.search(line):
                        self.error("代码自带静态外观", site, "改用控件主题、模型或可替换的本代资源")
                if name.endswith(".tscn") and LOCAL_STYLE.search(line.strip()):
                    self.error("场景自带样式", site, "共用静态外观请放在当代主题或独立资源中")
                    inline.append(line_no)
                if is_cs:
                    for arg in re.findall(r'\.UiStyle\(([^)]+)\)', line):
                        if arg.isidentifier():
                            setting = re.search(r'\b(?:var|string)\s+' + re.escape(arg) + r'\s*=\s*([^;]+);', text)
                            if setting:
                                arg = setting[1]
                        for style in re.findall(r'"(\w+)"', arg):
                            self.reference("res://" + STYLE_DIR + style + ".tres", site)
            for key, points in hits.items():
                where = f"{name} / {key}  第 {', '.join(map(str, points))} 行"
                if key not in justified.get("methods", ()):
                    self.error("新增绘制待复核", where, "静态图形移到美术包，数据绘制记录理由")
                elif calls[key] != justified["methods"][key]:
                    self.error("绘制调用已变化", where, f"登记 {justified['methods'][key]}，当前 {dict(calls[key])}")
                else:
                    self.review.append(f"{where}  {justified['reason']}")
            for key in set(justified.get("methods", ())) - hits.keys():
                self.error("动态绘制登记已失效", name, key)
            if inline:
                self.embedded.append(f"{name}  第 {', '.join(map(str, inline))} 行")
            if name.endswith((".tscn", ".tres")):
                self.scene(text, name)
        for name in set(self.current["dynamic"]) - self.code.keys():
            self.error("动态绘制文件已失效", name, CURRENT)

    def scene(self, text, site):
        # 保证移出样式或改过节点后，资源 ID 和图集仍指向当前文件。
        for short, kind in (("ext", "ExtResource"), ("sub", "SubResource")):
            declared = re.findall(r'^\[' + short + r'_resource [^\n]*? id="([^"]+)"', text, re.M)
            if len(declared) != len(set(declared)):
                self.error("资源 ID 重复", site, short)
            for key in set(re.findall(kind + r'\("([^"]+)"\)', text)) - set(declared):
                self.error("场景引用未定义", site, f"{kind} {key}")
        if site.endswith(".tscn"):
            self.scene_count += 1
            profiles = re.findall(r'path="res://' + re.escape(THEME_DIR) + r'(\w+)\.tres"', text)
            variants = re.findall(r'^theme_type_variation = &?"(\w+)"', text, re.M)
            self.variations[site] = (profiles, variants)
            for script in re.findall(r'^\[ext_resource type="Script" .*?path="res://([^"]+)"', text, re.M):
                if not safe_path(script).is_file():
                    self.error("场景脚本缺失", site, script)
        if site.startswith("assets/presentation/actors/") and 'type="SpriteFrames"' in text:
            self.pose_sets[site] = text
        if site.startswith("assets/presentation/ui/") and 'type="StyleBoxTexture"' in text:
            name = re.search(r'^resource_name = "([^"]+)"', text, re.M)
            ext = re.search(r'\[ext_resource type="Texture2D" [^\n]*?path="([^"]+)"', text)
            if not name or not ext or self.reference(name[1], site) != ext[1].removeprefix("res://"):
                self.error("编辑器和游戏用图不一致", site, "检查 resource_name 与纹理地址")
        sources = dict((key, path) for path, key in re.findall(
            r'^\[ext_resource type="Texture2D" [^\n]*?path="([^"]+)" id="([^"]+)"', text, re.M))
        for atlas in re.findall(r'^\[sub_resource type="AtlasTexture".*?\]\n([^\[]*)', text, re.M):
            image = re.search(r'atlas = ExtResource\("([^"]+)"\)', atlas)
            region = re.search(r'region = Rect2\(([^)]*)\)', atlas)
            if image and image[1] in sources and region:
                try:
                    self.reference(sources[image[1]], site, [float(v) for v in region[1].split(",")])
                except ValueError:
                    self.error("无法读取裁切", site, region[1])

    def native_resources(self):
        # 分件按目录装配，静态引用表无法从一个固定字符串还原出所有路径。
        spine = "scripts/client/ui/DuelSpineActor.cs"
        if 'StartsWith("spine/parts/"' in self.code.get(spine, ""):
            for address, path in self.addresses.items():
                if address.startswith("spine/parts/") and address.endswith(".png"):
                    self.refs[path].add(spine + " / LoadAssets 按目录收集")
        # 动作库按客户端实际取用的名字检查，换图不能丢动作、串动作或留下空帧。
        actor = self.code.get("scripts/client/ui/ObserverDuelActor.cs", "")
        actions = set(re.findall(r'\bFrame\((?:nameof\(|")(\w+)', actor))
        for file, text in self.pose_sets.items():
            names = re.findall(r'"name":\s*&?"([^"]+)"', text)
            for key in actions - set(names):
                self.error("动作缺失", file, key)
            for frames, name in re.findall(r'"frames":\s*\[(.*?)\].*?"name":\s*&?"([^"]+)"', text, re.S):
                if not re.search(r'"texture":\s*ExtResource\(', frames):
                    self.error("动作缺图", file, name)
            if len(names) != len(set(names)) or len(names) != text.count('"frames":'):
                self.error("动作条目不完整或重复", file, "检查 SpriteFrames")
        # 场景中引用的模型按读取方式校验。材质名称从 GLB 网格节点取得，不锁定屋顶、柱子等造型。
        terrain = self.code.get("scripts/client/exploration/terrain3d/ExplorationTerrainProps.cs", "")
        for site, code in self.code.items():
            models = re.findall(r'"res://([^"]+\.glb)"', code)
            for model in models:
                if model not in self.models:
                    continue
                nodes = self.models[model]
                if "LoadMeshes()" in code:
                    for key in set(re.findall(r'meshes\["([^"]+)"\]', terrain)) - set(nodes):
                        self.error("地表模型缺少部件", model, key)
                for directory in re.findall(r'"res://([^"]+/)\{part\.Name\}\.tres"', code):
                    for key in nodes:
                        self.reference("res://" + directory + key + ".tres", model + " / " + key)
                if len(nodes) != len(set(nodes)) or "" in nodes:
                    self.error("模型节点缺名或重名", model, site)
        # Godot 运行时允许没有导入记录的新原件。已有记录要与磁盘源文件及 UID 一致。
        uids = {}
        for original in sorted(self.found):
            sidecar = ROOT / (original + ".import")
            if not sidecar.is_file() or is_link(sidecar):
                continue
            text = sidecar.read_text(encoding="utf-8-sig")
            source = re.search(r'^source_file="res://(.+)"', text, re.M)
            if not source or source[1] != original:
                self.error("导入来源不符", original, original + ".import")
            uid = re.search(r'^uid="(uid://[^"]+)"', text, re.M)
            if uid and uid[1] in uids:
                self.error("导入 UID 重复", original, uids[uid[1]])
            if uid:
                uids[uid[1]] = original

    def theme(self):
        """同一份控件配置供 Godot 编辑器和动态控件使用。检查本代的派生文件，绝不自动修复。"""
        if self.links or DESIGN not in self.found or PALETTE not in self.found:
            return
        try:
            design = read_design()
            for file, (profiles, variants) in self.variations.items():
                available = set(design["common"])
                for profile in profiles or design["profiles"]:
                    available.update(design["profiles"][profile]["controls"])
                for name in set(variants) - available:
                    self.error("主题变体未定义", file, name)
            for kind in ("Button", "PrimaryButton", "OptionButton"):
                rules = design["common"][kind]
                for state in ("normal", "hover", "pressed", "hover_pressed", "disabled", "focus"):
                    if "styles/" + state not in rules:
                        self.error("控件缺少状态", DESIGN, f"{kind} / {state}")
            for key in self.code.values():
                for prop in re.findall(r'GetThemeConstant\("(\w+)", "TextureButton"\)', key):
                    if "constants/" + prop not in design["common"]["TextureButton"]:
                        self.error("菜单参数未定义", DESIGN, prop)
            for name, style in design["styles"].items():
                region = style.get("region")
                texture = self.reference(style["image"], f"{DESIGN} / {name}", region)
                margins = style.get("slice", 0)
                if type(margins) in (int, float):
                    margins = [margins] * 4
                if len(margins) == 2:
                    margins = margins * 2
                size = region[2:] if region else self.sizes.get(texture)
                if len(margins) != 4 or min(margins) < 0 or (size and (
                        sum(margins[::2]) > size[0] or sum(margins[1::2]) > size[1])):
                    self.error("九宫格边距越界", DESIGN, f"{name}  {margins}  {size}")
            for size in self.font_sizes.keys() - design["sizes"].keys():
                self.error("字号未定义", self.font_sizes[size][0], size)
            tables = [design["common"], *(p["controls"] for p in design["profiles"].values())]
            for rules in tables:
                for name, attrs in rules.items():
                    for prop, role in attrs.items():
                        if prop.startswith("colors/") and role not in design["tints"]:
                            self.colors[role].append(f"{DESIGN} / {name}/{prop}")
            for name, attrs in design["styles"].items():
                if (role := attrs.get("tint")) and role not in design["tints"]:
                    self.colors[role].append(f"{DESIGN} / {name}")
            outputs = theme_outputs(packed_entries())
            for file, expected in outputs.items():
                if file not in self.found or safe_path(file).read_text(encoding="utf-8-sig") != expected:
                    self.error("主题未同步", file, "从 ui_theme.json 和 ui_colors.json 刷新本代资源")
            for folder in (STYLE_DIR, THEME_DIR, TEXTURE_DIR):
                for path in (ROOT / folder).glob("*.tres"):
                    file = path.relative_to(ROOT).as_posix()
                    if file not in outputs:
                        self.error("主题没有来源", file, DESIGN)
        except (OSError, KeyError, TypeError, AttributeError, ValueError) as exc:
            self.error("主题配置无效", DESIGN, str(exc))

    def mappings(self):
        # 视觉映射和定义中的地址也要核对，不能等游戏在某一页加载失败才知道。
        for file in sorted(self.found):
            if not file.endswith(".json") or file in (INDEX, USAGE, SHARED):
                continue
            try:
                data = read_json(file)
                if file.startswith("assets/art/battle/spine/duel_"):
                    for skin in data["skins"]:
                        for slot, entries in skin["attachments"].items():
                            for key, item in entries.items():
                                if item.get("type", "region") not in ("region", "mesh"):
                                    continue
                                path = item.get("path", item.get("name", key))
                                self.reference("spine/parts/" + path + ".png", f"{file} / {skin['name']} / {slot}")
                elif file.startswith("src/animation/duel/"):
                    for row in data if isinstance(data, list) else [data]:
                        if "image" in row:
                            self.reference("animation/duel/" + row["image"], file)
                elif file == UI:
                    self.ui_config(data)
                elif file == PALETTE:
                    for key in self.colors.keys() - data.keys():
                        self.error("配色未定义", self.colors[key][0], key)
                    for key, value in data.items():
                        if not isinstance(value, str) or not re.fullmatch(r"#?[0-9a-fA-F]{6}(?:[0-9a-fA-F]{2})?", value):
                            self.error("配色无效", file, key)
                        if key not in self.colors:
                            self.notes.append(f"未发现配色使用者 · {key}")
                else:
                    self.walk_mapping(data, file)
            except (OSError, TypeError, ValueError, KeyError, AttributeError) as exc:
                self.error("映射读取失败", file, str(exc))

    def game_definitions(self):
        """以游戏数据为准，检测漏提需求、改名、过期登记和被通用表现掩盖的失效映射。"""
        live = {}
        for group, source in SOURCES.items():
            root = safe_path("UnityWorld/Data/" + source)
            files = [root] if root.is_file() else sorted(root.rglob("*.json"))
            if not files:
                self.error("定义来源为空", source, "检查 GameDataMgr 对应目录")
            for path in files:
                file = path.relative_to(ROOT).as_posix()
                try:
                    rows = read_json(file)
                    if not isinstance(rows, list):
                        raise ValueError("需要定义数组")
                    for row in rows:
                        if not isinstance(row, dict) or not isinstance(row.get("ID"), str) or not row["ID"].strip():
                            self.error("定义标识缺失", file, group)
                            continue
                        key = group + "." + row["ID"]
                        if key in live:
                            self.error("定义重复", file, f"{key} 已出现在 {live[key][0]}")
                        live[key] = (file, row)
                        item = self.definitions.get(key)
                        if not item:
                            self.error("定义无制作要求", file, f"{key} {row.get('DisplayName', '')}  请登记到 {DEFINITIONS}")
                        elif item["name"] != row.get("DisplayName"):
                            self.error("定义名称已变化", file, f"{key}  {item['name']} → {row.get('DisplayName')}")
                except (TypeError, ValueError, OSError) as exc:
                    self.error("定义读取失败", file, str(exc))
        for key in self.definitions.keys() - live.keys():
            self.error("制作要求找不到定义", key, DEFINITIONS)

        cards = self.definition_mapping("assets/presentation/card_visuals.json", "cards")
        terrain = self.definition_mapping("assets/presentation/exploration_visuals.json", "terrain")
        legend = self.definition_mapping("assets/presentation/exploration_visuals.json", "legend")
        for key, item in legend.items():
            if ("terrain." + key not in live or not isinstance(item.get("symbol"), str) or not item["symbol"].strip()
                    or not re.fullmatch(r"#[\da-fA-F]{6}", str(item.get("color", "")))):
                self.error("地块图例与定义不符", key, "检查地形名称、图例和对应定义")
        for key in live:
            if key.startswith("terrain.") and key[8:] not in legend:
                self.error("缺地形图例", key, "在探索表现表中登记")
        default_buff = self.reference("buffs/default.png", "buff.default")
        if default_buff not in self.current["bindings"].get("buff.default", []):
            self.error("通用状态图未对齐", "buff.default", "buffs/default.png")
        for prefix, entries in (("card", cards), ("terrain", terrain)):
            for key in entries:
                if prefix + "." + key not in live:
                    self.error("表现指向未知定义", prefix, key)

        for key, (file, row) in live.items():
            group, raw = key.split(".", 1)
            fallback = {"card": "cards.mapping", "buff": "buff.default", "landmark": "world.landmark",
                        "terrain": "world.terrain", "behavior": "world.behavior"}.get(group)
            paths = []
            if group == "card" and raw in cards:
                if cards[raw].get("texture"):
                    paths.append(cards[raw]["texture"])
            elif group == "buff":
                address = f"buffs/{raw}.png"
                if address in self.addresses:
                    paths.append(address)
            elif group == "landmark" and row.get("ImagePath"):
                paths.append(row["ImagePath"])
            elif group == "terrain":
                ref = row.get("AssetRef")
                if ref:
                    paths.append(ref)
                if raw in terrain:
                    tile = terrain[raw]
                    if not ref or ref == tile.get("texture"):
                        paths.append(tile.get("texture"))
                        if ref:
                            paths.extend(tile.get("variants", []))
            actual = {self.reference(address, f"{file} / {key}") for address in paths}
            declared = {p for p in self.current["bindings"].get(key, ()) if Path(p).suffix.lower() in IMAGES}
            if key in self.shared:
                state = "共用"
                if self.shared[key] != fallback or actual:
                    self.error("共用与实际表现不符", key, f"{self.shared[key]}  请核对 {file}")
            elif key in self.current["omitted"]:
                state = "无须单独表现"
                if actual or fallback:
                    self.error("仍有表现入口", key, "存在实际取图或界面入口，需登记用途")
            elif self.current["bindings"].get(key):
                state = "独立"
                if group in ("card", "buff", "landmark", "terrain") and (not actual or actual != declared):
                    self.error("专用图与实际映射不符", key, f"核对 {file} 与 {CURRENT}")
            else:
                state = "待决定"
            self.definition_counts[group][state] += 1

    def definition_mapping(self, file, field):
        if file not in self.found:
            return {}
        try:
            entries = read_json(file)[field]
            if not isinstance(entries, dict) or not all(isinstance(row, dict) for row in entries.values()):
                raise ValueError("需要按 ID 分组的对象")
            if field == "terrain" and not all(isinstance(row.get("variants"), list) for row in entries.values()):
                raise ValueError("地形 variants 应为数组")
            return entries
        except (TypeError, ValueError, OSError, KeyError) as exc:
            self.error("定义映射读取失败", file, str(exc))
            return {}

    def walk_mapping(self, item, site):
        if isinstance(item, dict):
            for k, v in item.items():
                if k == "texture" and isinstance(v, str):
                    self.reference(v, site + " / " + k, item.get("region"))
                elif k == "portraitRegion" and item.get("texture"):
                    self.reference(item["texture"], site + " / " + k, v)
                else:
                    self.walk_mapping(v, site + " / " + k)
        elif isinstance(item, list):
            for index, value in enumerate(item):
                self.walk_mapping(value, f"{site}[{index}]")
        elif isinstance(item, str) and item.lower().endswith((".png", ".webp", ".svg", ".tres", ".gdshader")):
            self.reference(item, site)

    def ui_config(self, config):
        layout = config["layout"]
        for name, item in config["sceneImages"].items():
            linked = self.reference(item["texture"], UI + " / " + name, item.get("region"))
            if name.startswith("menu_"):
                role = "menu." + name[5:]
                if linked not in self.current["bindings"].get(role, []):
                    self.error("菜单用途与图片不符", name, role)
        if ("methodAnchorY" in layout and not 0 < layout["methodAnchorY"] < 1) or any(
            key in layout and layout[key] <= 0 for key in ("methodSize", "creatureHeight")
        ):
            self.error("界面参数无效", UI, "检查丹田位置、标记或角色尺寸")
        keys = set(config["sceneImages"])
        for name, item in config["images"].items():
            regions = item.get("regions", {name: None})
            for key, region in regions.items():
                if key in keys:
                    self.error("重复界面用途", UI, key)
                keys.add(key)
                self.reference(item["texture"], UI + " / " + key, region)
        # 程序可通过常量、月相枚举或招式键选择同一个图集中的不同区域。
        menu = safe_path("scenes/exploration/CharacterMenu.tscn")
        expected = {"menu_" + key for key in re.findall(r'^ActionKey = "([^"]+)"', menu.read_text(encoding="utf-8-sig"), re.M)}
        for key in expected:
            self.reference("res://" + TEXTURE_DIR + key + ".tres", "人物菜单 / " + key)
        for name, text in self.code.items():
            expected.update(re.findall(r'\.UiImage\("([\w.-]+)"\)', text))
            expected.update(re.findall(r'=> "(?P<key>(?:creature|effect)\.[\w.-]+)"', text))
            expected.update(re.findall(r'"((?:creature|reward)\.[\w.-]+)"', "\n".join(
                line for line in text.splitlines() if "UiPalette" not in line)))
            for key in re.findall(r'\.UiLayout\("([^"]+)"\)', text):
                if key not in layout:
                    self.error("布局参数未定义", name, key)
            if '.UiImage("cost." +' in text:
                expected.update("cost." + element + "." + state for state in ("full", "empty")
                                for element in ("Jin", "Mu", "Shui", "Huo", "Tu", "None"))
            if '.UiImage($"calendar.' in text:
                expected.update("calendar." + key[5:] for key in self.needs if key.startswith("moon."))
            if '.UiImage("contest." +' in text:
                expected.update(key for key in self.needs if key.startswith("contest."))
        for key in expected - keys:
            self.error("缺界面区域", UI, key)

    def summary(self):
        return (f"{len(self.needs)} 项制作要求（含 {len(self.definitions)} 项定义），"
                f"{self.scene_count} 个场景（含 {len(self.screens)} 个非测试场景），"
                f"{len(self.sizes)} 张图片，{len(self.found)} 份受管文件。"
                f"{len(self.errors)} 个问题，{len(self.notes)} 个提示，{len(self.review)} 处已登记的动态绘制。")

    def markdown(self):
        lines = ["# 客户端美术全量盘点", "", self.summary(), ""]
        for title, issues in (("确定的问题", self.errors), ("素材复用与待核对项", self.notes),
                              ("程序绘制复核位置", self.review), ("重建时核对的场景内参数", self.embedded)):
            lines.extend(["## " + title, ""])
            if issues is self.review:
                lines.extend(["核对是否有新写死的静态装饰。动态占格、数值和演出允许由程序控制。", ""])
            if issues is self.embedded:
                lines.extend(["清空保留场景结构。下面列出仍在场景中的颜色、字号和裁切位置，重建时按新设计重新核对。", ""])
            lines.extend(["- " + s for s in issues] or ["无。"])
            lines.append("")
        lines.extend(["## 有用途登记、未发现静态引用的原件", "",
                      "以下原件可能供素材库选取或按运行时数据装配。此处不推断它们已经用于正式画面。", ""])
        uncertain = sorted(image for image in self.sizes if image in self.roles and not self.refs.get(image))
        lines.extend(["- " + image for image in uncertain] or ["无。"])
        lines.extend(["", "## 按玩法定义核对", "", "| 类型 | 独立 | 共用 | 无须单独表现 | 待决定 |",
                      "|---|---:|---:|---:|---:|"])
        for group in SOURCES:
            counts = self.definition_counts[group]
            values = [counts[k] for k in ("独立", "共用", "无须单独表现", "待决定")]
            lines.append(f"| {group} | " + " | ".join(map(str, values)) + " |")
        lines.extend(["", "共用包括使用名称、通用标记或同类控件。独立按定义核对映射，允许多项复用同一原件。", ""])
        for target, members in self.current["shared"].items():
            lines.extend([f"### {target}（{len(members)}）", ""])
            lines.extend(f"- {key}　{self.needs.get(key, {}).get('name', '')}" for key in members)
            lines.append("")
        lines.extend(["### 无须单独表现", ""])
        for key, reason in self.current["omitted"].items():
            lines.append(f"- {key}　{reason}")
        lines.append("")
        lines.extend(["## 文件和使用关系", "",
                      "登记用途按功能归类，引用位置根据场景、资源、配置和源码字面量取得。动态拼接和运行时来源仍要人工检查。", ""])
        for file in sorted(self.found | self.recorded):
            roles = [self.needs.get(k, {}).get("name", k) for k in sorted(self.roles.get(file, ()))]
            references = sorted(self.refs.get(file, ()))
            suffix = "　" + "、".join(roles) if roles else ""
            lines.append(f"- {file}{suffix}")
            if references:
                lines.append("  - " + "，".join(references))
        return "\n".join(lines) + "\n"
