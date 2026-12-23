using System;
using Godot;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.Exploration;

/// <summary>人物格中的修士。只有命中立绘才展开菜单，菜单点击交给探索界面。</summary>
[Tool]
public partial class Character : Control
{
    internal event Action<string>? Requested;
    private CharacterMenu menu = null!;
    private Bitmap? silhouette;
    private ExplorationArt? boundArt;

    /// <summary>单独编辑时显示盘坐姿势，不依赖首页或世界会话。</summary>
    public override void _Ready()
    {
        if (Engine.IsEditorHint())
        {
            GetNode<TextureRect>("%Figure").Texture = GD.Load<Texture2D>(
                "res://assets/art/exploration/character_cell/meditating_cultivator.png");
            return;
        }
        menu = GetNode<CharacterMenu>("%CharacterMenu");
        menu.Requested += ForwardRequest;
        MouseEntered += ShowMenu;
        if (GetParent() == GetTree().Root) Bind("", new ExplorationArt());
    }

    internal void Bind(string actorName, ExplorationArt art)
    {
        TooltipText = actorName;
        if (ReferenceEquals(boundArt, art)) return;
        boundArt = art;
        menu.Bind(art);
        var texture = art.SeatedActor;
        GetNode<TextureRect>("%Figure").Texture = texture;
        // 每次更换立绘时建立一次透明度掩码，平移、缩放与悬停都不再回读图片。
        silhouette?.Dispose();
        silhouette = null;
        using var image = texture?.GetImage();
        if (image == null || image.IsEmpty()) return;
        silhouette = new Bitmap();
        silhouette.CreateFromImageAlpha(image, 0.15f);
    }

    /// <summary>按 Figure 的等比居中显示区域计算命中，排除四周透明留白。</summary>
    public override bool _HasPoint(Vector2 point)
    {
        if (!new Rect2(Vector2.Zero, Size).HasPoint(point)) return false;
        if (silhouette == null) return true;
        var pixels = silhouette.GetSize();
        float scale = Mathf.Min(Size.X / pixels.X, Size.Y / pixels.Y);
        Vector2 source = (point - Size * 0.5f) / scale + (Vector2)pixels * 0.5f;
        return source.X >= 0 && source.Y >= 0 && source.X < pixels.X && source.Y < pixels.Y &&
            silhouette.GetBit((int)source.X, (int)source.Y);
    }

    internal void SetInteractive(bool enabled)
    {
        MouseBehaviorRecursive = enabled ? MouseBehaviorRecursiveEnum.Inherited : MouseBehaviorRecursiveEnum.Disabled;
        if (!enabled && menu.Visible) menu.Dismiss();
    }

    private void ShowMenu() => menu.Reveal(this);

    private void ForwardRequest(string key)
    {
        menu.Dismiss();
        Requested?.Invoke(key);
    }

    /// <summary>释放立绘命中数据和本次场景的事件连接。</summary>
    public override void _ExitTree()
    {
        if (Engine.IsEditorHint()) return;
        MouseEntered -= ShowMenu;
        menu.Requested -= ForwardRequest;
        silhouette?.Dispose();
        silhouette = null;
        boundArt = null;
    }
}
