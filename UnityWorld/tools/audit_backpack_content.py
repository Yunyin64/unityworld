"""只读检查源表。形状、扫法、功法固定格和模板规则由同一套 C# 预检负责。"""
from pathlib import Path
import subprocess
import sys


def main():
    root = Path(__file__).resolve().parents[2]
    project = root / "tools" / "template-editor" / "TemplateEditor.Checks.csproj"
    # 构建信息走标准错误，标准输出只交付审计 JSON。
    build = subprocess.run(["dotnet", "build", str(project), "--nologo", "-v:q", "-clp:ErrorsOnly"],
                           cwd=root, stdout=sys.stderr)
    if build.returncode:
        return build.returncode
    return subprocess.run(["dotnet", "run", "--no-build", "--project", str(project),
                           "--no-launch-profile", "--", str(root), "--audit-backpack-content"], cwd=root).returncode


if __name__ == "__main__":
    sys.exit(main())
