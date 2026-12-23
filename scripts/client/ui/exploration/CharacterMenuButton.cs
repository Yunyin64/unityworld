using Godot;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.Exploration;

/// <summary>人物菜单的单个圆形入口。图标取自探索资源表，点击沿用按钮的 Pressed 信号。</summary>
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
        GetNode<Label>("%Caption").Text = Caption;
        if (Engine.IsEditorHint())
        {
            string path = $"res://assets/art/exploration/character_cell/{ActionKey}.png";
            if (ResourceLoader.Exists(path)) GetNode<TextureRect>("%Icon").Texture = GD.Load<Texture2D>(path);
        }
        else if (GetParent() == GetTree().Root) Bind(new ExplorationArt());
    }

    internal void Bind(ExplorationArt art) =>
        GetNode<TextureRect>("%Icon").Texture = art.CharacterIcon(ActionKey);

    /// <summary>图标按圆形命中，下方文字也可点击。</summary>
    public override bool _HasPoint(Vector2 point)
    {
        if (!new Rect2(Vector2.Zero, Size).HasPoint(point)) return false;
        return point.Y >= 58f || point.DistanceSquaredTo(new Vector2(Size.X / 2f, 30f)) <= 900f;
    }

    /// <summary>以细铜边和墨色底衬反馈焦点、悬停和按下。</summary>
    public override void _Draw()
    {
        var center = new Vector2(Size.X / 2f, 30f);
        bool hot = IsHovered() || HasFocus();
        DrawCircle(center, 28f, new Color("17362c"));
        DrawArc(center, ButtonPressed ? 27f : 29f, 0, Mathf.Tau, 64,
            hot ? new Color("ffedaa") : new Color("ab8c50"), hot ? 3f : 1.25f, true);
    }
}
