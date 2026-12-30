using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Xianxia.Client.UI;

/// <summary>程序只选择状态。地图编辑预览也会读取配色，不依赖运行中的世界或游戏宿主。</summary>
internal static class UiPalette
{
    private static readonly Dictionary<string, string> values = JsonSerializer.Deserialize<Dictionary<string, string>>(
        FileAccess.GetFileAsString("res://assets/presentation/ui_colors.json")) ?? new();
    private static readonly Dictionary<string, Color> colors =
        values.ToDictionary(item => item.Key, item => new Color(item.Value), StringComparer.Ordinal);
    private static readonly Dictionary<string, int> sizes = ReadSizes();

    // 动态创建的标签和场景主题从同一份字号表取值，避免按页面复制数值。
    private static Dictionary<string, int> ReadSizes()
    {
        using var design = JsonDocument.Parse(FileAccess.GetFileAsString("res://assets/presentation/ui_theme.json"));
        return design.RootElement.GetProperty("sizes").EnumerateObject().ToDictionary(
            item => item.Name, item => item.Value.GetInt32(), StringComparer.Ordinal);
    }

    internal static int FontSize(string role) => sizes[role];

    // 窗口贴近屏幕时，给实际绘制在控件矩形以外的羽化边留出空间。
    internal static Rect2 FloatingArea(Control panel, Rect2 bounds)
    {
        var frame = (StyleBoxTexture)panel.GetThemeStylebox("panel");
        return bounds.GrowIndividual(-frame.ExpandMarginLeft, -frame.ExpandMarginTop,
            -frame.ExpandMarginRight, -frame.ExpandMarginBottom);
    }

    internal static Color Get(string role) => colors[role];

    // 已有的稀有度和元素名称表使用字符串，保留相同接口。
    internal static string Hex(string role) => values[role];
}
