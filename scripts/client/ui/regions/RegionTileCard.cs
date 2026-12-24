using Godot;
using Godot.Collections;
using UnityWorld.Game.Data;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.Regions;

/// <summary>Tile 库的可拖动卡片，与画布共用地形颜色和符号。</summary>
public partial class RegionTileCard : Button
{
    internal TileDefine Tile { get; set; } = null!;
    internal bool ShowTerrainArt { get; set; }

    internal static Color TileColor(TileDefine tile) => Color.FromString(GameBootstrap.Assets.Terrain.Legend(tile).Color, UiPalette.Get("region.unassigned"));

    /// <summary>创建带 Tile ID 的拖放负载和光标预览。</summary>
    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (Tile == null) return default;
        var preview = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(112, 38)
        };
        // 预览轮廓来自共用图片，只在拖动时按实际地块染色。
        var skin = (StyleBoxTexture)GameBootstrap.Assets.UiStyle("drag_preview").Duplicate();
        skin.ModulateColor = UiPalette.Get("region.dragEdge").Lerp(TileColor(Tile), .35f);
        preview.AddThemeStyleboxOverride("panel", skin);
        var content = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        preview.AddChild(content);
        if (ShowTerrainArt && GameBootstrap.Assets.Terrain.Resolve(Tile.ID, Tile.AssetRef) is { } material)
        {
            content.AddChild(new TextureRect
            {
                Texture = new AtlasTexture { Atlas = material.Texture, Region = material.Region, FilterClip = true },
                CustomMinimumSize = new Vector2(104, 40),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = MouseFilterEnum.Ignore
            });
        }
        var title = new Label { Text = Tile.DisplayName, HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeColorOverride("font_color", RegionEditorView.OnDark);
        content.AddChild(title);
        SetDragPreview(preview);
        return new Dictionary { ["region_tile_id"] = Tile.ID };
    }

    /// <summary>画出独立的地形色样和配置符号，缺图时仍可辨认。</summary>
    public override void _Draw()
    {
        if (Tile == null) return;
        var area = new Rect2(6, 6, Size.X - 12, 43);
        Color terrain = TileColor(Tile);
        DrawRect(area, terrain.Darkened(0.25f));
        if (ShowTerrainArt && GameBootstrap.Assets.Terrain.Resolve(Tile.ID, Tile.AssetRef) is { } material)
            material.DrawThumbnail(this, area);
        else
        {
            var points = ExplorationHexProjection.Outline(area.GetCenter(), 18);
            DrawColoredPolygon(points, terrain);
            DrawPolyline([.. points, points[0]], terrain.Lightened(0.34f), 1, true);
            var font = GetThemeDefaultFont();
            string symbol = GameBootstrap.Assets.Terrain.Legend(Tile).Symbol;
            float width = font.GetStringSize(symbol, fontSize: UiPalette.FontSize("body")).X;
            DrawString(font, area.GetCenter() + new Vector2(-width / 2, 6), symbol, fontSize: UiPalette.FontSize("body"),
                modulate: terrain.Luminance > 0.4f ? UiPalette.Get("surface.ink") : UiPalette.Get("text.onSurface"));
        }
    }
}
