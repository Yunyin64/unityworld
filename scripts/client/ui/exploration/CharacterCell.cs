using System;
using Godot;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.Exploration;

/// <summary>呈现本人脚下的地块与盘坐修士，背景与人物可在独立场景中调整。</summary>
[Tool]
public partial class CharacterCell : Control
{
    internal event Action<float>? ZoomRequested;
    internal event Action<string>? CharacterRequested;
    private Character character = null!;

    /// <summary>独立预览默认展示草原。运行中的探索页按真实地块绑定。</summary>
    public override void _Ready()
    {
        character = GetNode<Character>("%Character");
        if (Engine.IsEditorHint())
        {
            GetNode<TextureRect>("%Landscape").Texture = GD.Load<Texture2D>(
                "res://assets/art/exploration/character_cell/grassland.png");
            return;
        }
        character.Requested += ForwardRequest;
        if (GetParent() == GetTree().Root)
        {
            GetNode<TextureRect>("%Landscape").Texture = GameBootstrap.Assets.Texture("art/exploration/character_cell/grassland.png");
            character.Bind("", new ExplorationArt());
        }
    }

    private void ForwardRequest(string key) => CharacterRequested?.Invoke(key);

    internal void SetInteractive(bool enabled) => character.SetInteractive(enabled);

    /// <summary>解绑人物转发，避免重新开局时重复接收点击。</summary>
    public override void _ExitTree()
    {
        if (!Engine.IsEditorHint()) character.Requested -= ForwardRequest;
    }

    internal void Present(ExplorationSnapshot state, ExplorationArt art)
    {
        var terrain = GetNode<ColorRect>("%TerrainColor");
        var landscape = GetNode<TextureRect>("%Landscape");
        var title = GetNode<Label>("%PlaceName");
        // 选中邻格只用于地图详情，绝不能拿它替代人物真实位置。
        if (!state.CanDrawActor || !state.Tiles.TryGetValue(state.Position, out var tile))
        {
            character.Hide();
            terrain.Color = new Color("43544D");
            landscape.Texture = null;
            title.Text = "当前位置不可用";
            return;
        }
        terrain.Color = Color.FromString(tile.Color, Colors.Gray);
        landscape.Texture = art.CellBackground(tile, state.Seed, state.PlaneId);
        title.Text = tile.Name;
        character.Bind(state.Name, art);
        character.Show();
    }

    /// <summary>人物格接管鼠标，滚轮请求走同一套地图缩放，点击不会落到下层地块。</summary>
    public override void _GuiInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true } mouse) return;
        if (mouse.ButtonIndex == MouseButton.WheelDown) ZoomRequested?.Invoke(-0.25f);
        else if (mouse.ButtonIndex == MouseButton.WheelUp) ZoomRequested?.Invoke(0.25f);
        else return;
        AcceptEvent();
    }
}
