"""前端美术的只读检查、交接及显式清空。只使用 Python 3.11+ 标准库。"""
from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import re
import shutil
import sys
from pathlib import Path
from zipfile import BadZipFile, ZipFile

from art_inventory import CURRENT, Audit, blank_current, file_hash, is_art, safe_path
from art_requirements import DEFINITIONS, NEEDS, ROOT, definition_needs, requirements


def brief(needs):
    # 交接不能读当前绑定、原图、提示词、尺寸、颜色、旧版报告或旧图文件名。
    definitions = definition_needs()
    lines = ["# 美术重建制作要求", "", f"{len(needs) - len(definitions)} 项功能，{len(definitions)} 个玩法定义。以本轮提供的参考和设计为准。", "",
             "同一实现可满足多个用途。每个用途也可拆分。按实际功能和操作验收。", ""]
    functions = {key: item for key, item in needs.items() if key not in definitions}
    for area in dict.fromkeys(item["area"] for item in functions.values()):
        lines += ["## " + area, ""]
        for key, item in functions.items():
            if item["area"] == area:
                lines.append(f"- [ ] {item['name']}（{key}）　{item['use']}")
        lines.append("")
    lines += ["## 玩法定义逐项核对", "", "覆盖每个定义的识别与反馈需求。清单数量不规定交付文件数量。", ""]
    for area in dict.fromkeys(item["area"] for item in definitions.values()):
        members = [(key, item) for key, item in definitions.items() if item["area"] == area]
        lines += [f"### {area}（{len(members)}）", "", members[0][1]["use"], ""]
        lines.extend(f"- [ ] {item['name']}（{key}）" for key, item in members)
        lines.append("")
    return "\n".join(lines)


def report(name, text):
    directory = safe_path(".local-verification/art")
    directory.mkdir(exist_ok=True, parents=True)
    target = safe_path(".local-verification/art/" + name)
    # 每份报告独立落盘，不能覆盖同目录下的使用者文件。
    with target.open("x", encoding="utf-8") as stream:
        stream.write(text)
    print(target)
    return target


def backup_dir():
    # 不进 Godot 的导入范围，也不把上代资产混进交给新美术的目录。
    project = hashlib.sha256(str(ROOT).casefold().encode()).hexdigest()[:12]
    folder = (Path.home() / ".unityworld-art" / project).resolve()
    if folder.is_relative_to(ROOT):
        raise ValueError("备份必须在工程目录外")
    return folder


def target_path(rel):
    path = safe_path(rel)
    original = rel.removesuffix(".import").removesuffix(".uid")
    if rel != CURRENT and not is_art(original):
        raise ValueError(f"不是可清空的美术资源 {rel}")
    return path


def plan(audit):
    # 只认磁盘盘点和本代绑定的交集。场景、脚本、数据、永久要求从不属于清空目标。
    if audit.links or audit.found != audit.recorded:
        raise ValueError("磁盘与本代登记不一致或存在链接。先运行 audit --report 核对差异。")
    if audit.incomplete:
        raise ValueError("清空前发现制作要求或游戏定义的覆盖不完整。先用 audit --report 定位。")
    files = []
    for rel in sorted(audit.found):
        file = target_path(rel)
        if not file.is_file():
            raise ValueError(f"无法读取 {rel}")
        files.append(rel)
        for suffix in (".import", ".uid"):
            if target_path(rel + suffix).is_file():
                files.append(rel + suffix)
    # 清单本身最后移走，下一代不需要继承原稿地址。
    files.append(CURRENT)
    return files


def snapshot(files, stamp):
    folder = backup_dir()
    folder.mkdir(parents=True, exist_ok=True)
    path = folder / (stamp + ".zip")
    hashes = {}
    with ZipFile(path, "x") as archive:
        for rel in files:
            source = target_path(rel)
            hashes[rel] = file_hash(source)
            archive.write(source, rel)
        archive.writestr("receipt.json", json.dumps(hashes, ensure_ascii=False))
    with ZipFile(path) as archive:
        check_archive(archive)
    return path, hashes


def check_archive(archive):
    hashes = json.loads(archive.read("receipt.json"))
    names = archive.namelist()
    if (not isinstance(hashes, dict) or CURRENT not in hashes or len(names) != len(hashes) + 1
            or set(names) != set(hashes) | {"receipt.json"} or len({n.casefold() for n in names}) != len(names)):
        raise ValueError("备份文件与目录不符")
    for rel, expected in hashes.items():
        target_path(rel)
        with archive.open(rel) as stream:
            if hashlib.file_digest(stream, "sha256").hexdigest() != expected:
                raise ValueError(f"备份内容校验失败 {rel}")
    return hashes


def restore(stamp, apply):
    if not re.fullmatch(r"\d{8}-\d{6}-\d{6}", stamp):
        raise ValueError("恢复参数应为清空时输出的备份编号")
    path = backup_dir() / (stamp + ".zip")
    if path.is_symlink() or not path.is_file():
        raise ValueError(f"找不到备份 {path}")
    with ZipFile(path) as archive:
        hashes = check_archive(archive)
        missing, conflicts = [], []
        for rel, expected in hashes.items():
            dest = target_path(rel)
            if not dest.exists():
                missing.append(rel)
            elif not dest.is_file() or file_hash(dest) != expected:
                conflicts.append(rel)
        if conflicts:
            raise ValueError("恢复会覆盖已经修改的文件，未写入任何内容。\n" + "\n".join(conflicts))
        print(f"可恢复 {len(missing)} 个文件，已有相同内容 {len(hashes) - len(missing)} 个。")
        if not apply:
            print("本次仅预览。追加 --apply 才会写入。")
            return
        for rel in missing:
            dest = target_path(rel)
            dest.parent.mkdir(parents=True, exist_ok=True)
            with archive.open(rel) as source, dest.open("xb") as output:
                shutil.copyfileobj(source, output)
            if file_hash(dest) != hashes[rel]:
                raise OSError(f"恢复内容与备份不符 {rel}")
        print("恢复完成。")


def clear(stamp, apply):
    audit = Audit().run()
    print(audit.summary())
    if not (ROOT / CURRENT).is_file():
        raise ValueError("没有本代清单，保留现状。使用 brief 查看待制作要求。")
    files = plan(audit)
    total = sum(target_path(rel).stat().st_size for rel in files)
    print(f"计划移走 {len(files)} 个文件（含对应导入记录和本代清单），共 {total / 1048576:.1f} MiB。")
    print(f"永久保留 {NEEDS}、{DEFINITIONS}。备份目录 {backup_dir()}")
    if not apply:
        print("本次仅预览。关闭编辑器后，明确追加 --apply 才会清空。")
        return
    report(f"brief-{stamp}.md", brief(audit.needs))
    path, hashes = snapshot(files, stamp)
    print(f"完整备份 {path}\n恢复命令 python tools/art.py restore {stamp} --apply", flush=True)
    # 快照以后编辑器或使用者可能改动文件，每次移走前再核对。中断可用上面的命令补齐缺项。
    removed = 0
    try:
        for rel in files:
            source = target_path(rel)
            if not source.is_file() or file_hash(source) != hashes[rel]:
                raise OSError(f"生成备份后素材已变化 {rel}")
            source.unlink()
            removed += 1
    except BaseException:
        print(f"清空中断，已移走 {removed} 项。可从 {stamp} 恢复。", file=sys.stderr)
        raise
    print("本代美术已移出。场景可能加载失败。下一步可用 brief 重新导出要求。")


def start():
    # 只有新一代主动开始重建时才建立空表。原版备份不参与生成。
    data = blank_current()
    data["bindings"] = {key: [] for key in requirements()}
    data["screens"] = {p.relative_to(ROOT).as_posix(): [] for p in sorted((ROOT / "scenes").rglob("*.tscn"))
                       if "tests" not in p.relative_to(ROOT).parts}
    with safe_path(CURRENT).open("x", encoding="utf-8") as stream:
        json.dump(data, stream, ensure_ascii=False, indent=4)
        stream.write("\n")
    print(f"已创建空白绑定表 {CURRENT}。")


def main():
    parser = argparse.ArgumentParser(description="盘点与重建 UnityWorld 客户端美术。默认操作不移动素材。")
    commands = parser.add_subparsers(dest="command", required=True)
    audit = commands.add_parser("audit", help="全量检查目录、场景、配置和程序绘制", allow_abbrev=False)
    audit.add_argument("--report", action="store_true", help="保存可定位到文件和行号的完整报告")
    handoff = commands.add_parser("brief", help="仅从永久要求生成新一代制作清单")
    handoff.add_argument("--report", action="store_true", help="写入独立 Markdown 清单")
    commands.add_parser("start", help="清空后为下一代建立全新的空白绑定表")
    remove = commands.add_parser("clear", help="预览本代清空范围", allow_abbrev=False)
    remove.add_argument("--apply", action="store_true", help="备份并移出工程内受管的当代美术")
    undo = commands.add_parser("restore", help="预览或恢复一次备份，绝不覆盖新文件", allow_abbrev=False)
    undo.add_argument("stamp", help="备份编号，不带扩展名")
    undo.add_argument("--apply", action="store_true", help="恢复缺失文件")
    args = parser.parse_args()
    stamp = dt.datetime.now().strftime("%Y%m%d-%H%M%S-%f")
    if args.command == "brief":
        text = brief(requirements())
        if args.report:
            report(f"brief-{stamp}.md", text)
        else:
            print(text)
    elif args.command == "audit":
        result = Audit().run()
        print(result.summary())
        for issue in result.errors:
            print("错误", issue)
        for issue in result.notes:
            print("提示", issue)
        if args.report:
            report(f"audit-{stamp}.md", result.markdown())
        return int(bool(result.errors))
    elif args.command == "clear":
        clear(stamp, args.apply)
    elif args.command == "restore":
        restore(args.stamp, args.apply)
    elif args.command == "start":
        start()
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (ValueError, OSError, KeyError, BadZipFile) as error:
        print(f"无法完成操作。{error}", file=sys.stderr)
        raise SystemExit(2)
