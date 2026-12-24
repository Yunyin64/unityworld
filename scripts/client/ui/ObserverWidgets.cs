using Godot;

namespace Xianxia.Client.UI;

/// <summary>统一设计画布上的基础控件，不访问战斗数据。</summary>
internal static class ObserverWidgets
{
    public static readonly Color Ink = UiPalette.Get("text.onSurface");
    public static readonly Color Muted = UiPalette.Get("text.secondary");

    public static Label Text(Control parent, string text, Rect2 rect, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label { Text = text, Position = rect.Position, Size = rect.Size, HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center, ClipText = true, MouseFilter = Control.MouseFilterEnum.Pass };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
        return label;
    }

    public static Panel Panel(Control parent, Rect2 rect, StyleBox style)
    {
        var panel = new Panel { Position = rect.Position, Size = rect.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", style);
        parent.AddChild(panel);
        return panel;
    }

    public static TextureRect Image(Control parent, Texture2D? texture, Rect2 rect, bool keepAspect = false)
    {
        var image = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Texture = texture,
            Position = rect.Position, Size = rect.Size,
            StretchMode = keepAspect ? TextureRect.StretchModeEnum.KeepAspectCentered : TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore };
        parent.AddChild(image);
        return image;
    }
}
