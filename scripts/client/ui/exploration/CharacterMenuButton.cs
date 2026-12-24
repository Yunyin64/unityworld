using Godot;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.Exploration;

/// <summary>人物菜单使用场景图片表的完整入口图片，点击沿用按钮的 Pressed 信号。</summary>
[Tool]
public partial class CharacterMenuButton : TextureButton
{
    /// <summary>功能标识，同时作为人物格图标表的键。</summary>
    [Export] public string ActionKey { get; set; } = "info";

    /// <summary>按钮下方显示的功能名。</summary>
    [Export] public string Caption { get; set; } = "信息";

    /// <summary>编辑器可单独预览按钮，游戏内由所属菜单提供资源。</summary>
    public override void _Ready()
    {
        var label = GetNode<Label>("%Caption");
        var icon = GetNode<TextureRect>("%Icon");
        label.Text = Caption;
        // 菜单的布局和反馈由这代主题定义。按实际图像计算命中，不假定轮廓形状。
        CustomMinimumSize = new Vector2(GetThemeConstant("menu_width", "TextureButton"),
            GetThemeConstant("menu_height", "TextureButton"));
        float iconSize = GetThemeConstant("menu_icon_size", "TextureButton");
        icon.OffsetLeft = -iconSize / 2;
        icon.OffsetRight = iconSize / 2;
        icon.OffsetTop = GetThemeConstant("menu_icon_top", "TextureButton");
        icon.OffsetBottom = icon.OffsetTop + iconSize;
        label.OffsetTop = GetThemeConstant("menu_caption_top", "TextureButton");
        label.OffsetBottom = CustomMinimumSize.Y;
        if (Engine.IsEditorHint())
        {
            string path = $"res://assets/presentation/textures/menu_{ActionKey}.tres";
            if (ResourceLoader.Exists(path)) GetNode<TextureRect>("%Icon").Texture = GD.Load<Texture2D>(path);
        }
        else if (GetParent() == GetTree().Root) Bind(new ExplorationArt());
    }

    private Bitmap? hitMask;

    internal void Bind(ExplorationArt art)
    {
        var icon = GetNode<TextureRect>("%Icon");
        icon.Texture = art.CharacterIcon(ActionKey);
        hitMask?.Dispose();
        hitMask = null;
        using var pixels = icon.Texture?.GetImage();
        if (pixels == null || pixels.IsEmpty()) return;
        hitMask = new Bitmap();
        hitMask.CreateFromImageAlpha(pixels, .1f);
    }

    /// <summary>释放本次绑定的命中数据。</summary>
    public override void _ExitTree()
    {
        hitMask?.Dispose();
        hitMask = null;
    }

    /// <summary>图案按原图透明度命中，文字独立可点。反馈缩放不改变命中区。</summary>
    public override bool _HasPoint(Vector2 point)
    {
        if (!new Rect2(Vector2.Zero, Size).HasPoint(point)) return false;
        if (GetNode<Label>("%Caption").GetRect().HasPoint(point)) return true;
        var icon = GetNode<TextureRect>("%Icon");
        if (hitMask == null) return icon.GetRect().HasPoint(point);
        Vector2 pixels = (Vector2)hitMask.GetSize();
        var size = pixels * Mathf.Min(icon.Size.X / pixels.X, icon.Size.Y / pixels.Y);
        var rect = new Rect2(icon.Position + (icon.Size - size) / 2, size);
        if (!rect.HasPoint(point)) return false;
        var pixel = (point - rect.Position) / size * pixels;
        return pixel.X >= 0 && pixel.Y >= 0 && pixel.X < pixels.X && pixel.Y < pixels.Y &&
            hitMask.GetBit((int)pixel.X, (int)pixel.Y);
    }

    /// <summary>仅切换现有整图的反馈，底色、外形和边缘完全随图片替换。</summary>
    public override void _Draw()
    {
        var icon = GetNode<TextureRect>("%Icon");
        bool down = GetDrawMode() is DrawMode.Pressed or DrawMode.HoverPressed;
        bool hot = IsHovered() || HasFocus();
        icon.PivotOffset = icon.Size / 2;
        icon.Scale = Vector2.One * (Disabled || (!down && !hot) ? 1f :
            GetThemeConstant(down ? "pressed_percent" : "hot_percent", "TextureButton") / 100f);
        icon.SelfModulate = Disabled ? GetThemeColor("icon_disabled", "TextureButton") :
            down ? GetThemeColor("icon_pressed", "TextureButton") :
            hot ? GetThemeColor("icon_hot", "TextureButton") : Colors.White;
    }
}
