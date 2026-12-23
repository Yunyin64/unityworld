using System;
using Godot;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.Exploration;

/// <summary>人物与菜单共用一个连续的悬停区，所有入口随场景实例化一次。</summary>
[Tool]
public partial class CharacterMenu : VBoxContainer
{
    internal event Action<string>? Requested;
    private Control? anchorActor;

    /// <summary>按场景中的子按钮绑定功能，显隐时不再连接信号。</summary>
    public override void _Ready()
    {
        SetProcess(false);
        if (Engine.IsEditorHint()) return;
        foreach (var child in GetChildren())
            if (child is CharacterMenuButton button)
                button.Pressed += () => Requested?.Invoke(button.ActionKey);
        if (GetParent() == GetTree().Root) Bind(new ExplorationArt());
        else Hide();
    }

    internal void Bind(ExplorationArt art)
    {
        foreach (var child in GetChildren())
            if (child is CharacterMenuButton button) button.Bind(art);
    }

    internal void Reveal(Control actor)
    {
        anchorActor = actor;
        Show();
        SetProcess(true);
    }

    internal void Dismiss()
    {
        SetProcess(false);
        Hide();
        anchorActor = null;
    }

    /// <summary>菜单展开后，允许指针经过立绘透明区域和按钮间隙。</summary>
    public override void _Process(double delta)
    {
        if (anchorActor == null || !IsVisibleInTree() ||
            !anchorActor.GetGlobalRect().Merge(GetGlobalRect()).Grow(4f).HasPoint(GetGlobalMousePosition()))
            Dismiss();
    }
}
