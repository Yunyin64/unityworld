using System;
using System.Collections.Generic;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Exploration;
using Hex = Xianxia.Client.Exploration.ExplorationHexProjection;

namespace Xianxia.Client.UI.SectWorld;

public partial class SectAtlas
{
    private ImageTexture relief = null!;
    private Rect2 worldBounds;
    private readonly record struct CloseTile(TerrainArt.Material? Ground, Color Water, int OutDirection);
    private readonly Dictionary<TileId, CloseTile> closeTiles = [];

    // 每格 16×10 像素，相邻列错开 12×5。上下各五行的半宽互补，拼接不重叠、不漏底。
    // 分别按 X、Y 的真实投影尺寸显示这张纹理，因此放大后格心与探索视图重合。
    private static readonly int[] HalfWidths = [4, 5, 6, 7, 8, 8, 7, 6, 5, 4];

    private void BakeTerrain()
    {
        closeTiles.Clear();
        var plane = data.Plane;
        var tiles = plane.Tiles;
        int minQ = int.MaxValue, minY = int.MaxValue, maxQ = int.MinValue, maxY = int.MinValue;
        foreach (var id in tiles.Keys)
        {
            int y = id.Q + 2 * id.R;
            minQ = Math.Min(minQ, id.Q);
            maxQ = Math.Max(maxQ, id.Q);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
        }
        int width = (maxQ - minQ) * 12 + 16;
        int height = (maxY - minY) * 5 + 10;
        worldBounds = new Rect2(minQ * 1.5f - 1, (minY - 1) * Hex.HalfHeight,
            width / 8f, height * Hex.HalfHeight / 5f);
        var pixels = new byte[width * height * 4];
        var swatches = new Dictionary<(string, string), byte[]>();
        var catalog = GameDataMgr.Instance.MapCatalog;

        foreach (var (id, tile) in tiles)
        {
            int x = (id.Q - minQ) * 12 + 8;
            int y = (id.Q + 2 * id.R - minY) * 5;
            string water = tile.Water.Kind;
            var key = (tile.TypeId, water);
            if (!swatches.TryGetValue(key, out var swatch))
                swatches[key] = swatch = TerrainSwatch(catalog.Tiles[tile.TypeId], water);

            // 以西北方为受光面，坡向取实际相邻格高差。水面保持平整，海拔只影响水色。
            double elevation = tile.Environment.Elevation;
            double light = water == "none"
                ? (HeightAt(0) + HeightAt(1) - HeightAt(3) - HeightAt(4)) * 1.25
                : (elevation - .12) * .42;
            int shade = (int)(256 * Math.Clamp(1 + light, .69, 1.28));
            double HeightAt(int side) => tiles.TryGetValue(id.Neighbor(side), out var other)
                ? other.Environment.Elevation : elevation;

            for (int dy = 0; dy < HalfWidths.Length; dy++)
            {
                int half = HalfWidths[dy];
                int offset = ((y + dy) * width + x - half) * 4;
                int row = Mirror(y + dy) * SwatchSize;
                for (int px = x - half; px < x + half; px++)
                {
                    int source = (row + Mirror(px)) * 4;
                    pixels[offset++] = (byte)Math.Min(255, swatch[source] * shade >> 8);
                    pixels[offset++] = (byte)Math.Min(255, swatch[source + 1] * shade >> 8);
                    pixels[offset++] = (byte)Math.Min(255, swatch[source + 2] * shade >> 8);
                    pixels[offset++] = 255;
                }
            }
        }
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        relief?.Dispose();
        relief = ImageTexture.CreateFromImage(image);
    }

    // 远景让同种地貌连续共用一幅画，防止四万个重复小图案淹没山岭和河道。
    private const int SwatchSize = 64;
    private static int Mirror(int n) => (n & SwatchSize) == 0 ? n % SwatchSize : SwatchSize - 1 - n % SwatchSize;

    private static byte[] TerrainSwatch(TileDefine tile, string water)
    {
        var art = GameBootstrap.Assets.Terrain;
        Color pigment = water switch
        {
            "river" => new Color("65bbc3"),
            "lake" => new Color("378ba0"),
            "ocean" => new Color("205373"),
            _ => Color.FromString(art.Legend(tile).Color, Colors.Gray)
        };
        using var sample = art.Resolve(tile.ID, tile.AssetRef)?.Texture.GetImage();
        if (sample != null)
        {
            sample.Resize(SwatchSize, SwatchSize, Image.Interpolation.Bilinear);
            sample.Convert(Image.Format.Rgba8);
        }
        var bytes = sample?.GetData() ?? new byte[SwatchSize * SwatchSize * 4];
        for (int i = 0; i < bytes.Length; i += 4)
        {
            float blend = bytes[i + 3] / 255f * (water == "none" ? .56f : .24f);
            bytes[i] = (byte)Mathf.Lerp(pigment.R * 255, bytes[i], blend);
            bytes[i + 1] = (byte)Mathf.Lerp(pigment.G * 255, bytes[i + 1], blend);
            bytes[i + 2] = (byte)Mathf.Lerp(pigment.B * 255, bytes[i + 2], blend);
        }
        return bytes;
    }

    private void PaintTerrain()
    {
        var origin = Origin;
        var area = new Rect2(origin + worldBounds.Position * edge, worldBounds.Size * edge);
        DrawTextureRect(relief, area, false);
        if (edge < DetailEdge)
        {
            PaintAura();
            return;
        }

        // 近景只遍历落在窗口内的列，以及这一列可见的行；选图规则沿用人物探索图。
        var plane = data.Plane;
        var tiles = plane.Tiles;
        var catalog = GameDataMgr.Instance.MapCatalog;
        float column = 1.5f * edge, row = Hex.RowSpacing * edge;
        int firstQ = Mathf.FloorToInt(-origin.X / column) - 1;
        int lastQ = Mathf.CeilToInt((Size.X - origin.X) / column) + 1;
        var grid = new List<Vector2>();
        var currents = new List<Vector2>();
        for (int q = firstQ; q <= lastQ; q++)
        {
            int firstR = Mathf.FloorToInt(-origin.Y / row - q * .5f) - 1;
            int lastR = Mathf.CeilToInt((Size.Y - origin.Y) / row - q * .5f) + 1;
            for (int r = firstR; r <= lastR; r++)
            {
                var id = new TileId(q, r);
                if (!tiles.TryGetValue(id, out var tile)) continue;
                var center = origin + Hex.Project(id, edge);
                var corners = Hex.Outline(center, edge);
                if (!closeTiles.TryGetValue(id, out var detail))
                {
                    var ground = GameBootstrap.Assets.Terrain.Resolve(tile.TypeId,
                        catalog.Tiles[tile.TypeId].AssetRef, id, WorldTime.RandomSeed, plane.Id.Value);
                    var water = tile.Water;
                    var tint = water.Kind != tile.TypeId && water.Kind is "river" or "lake" or "ocean"
                        ? new Color(UiPalette.Get("map." + water.Kind), .72f) : Colors.Transparent;
                    closeTiles[id] = detail = new CloseTile(ground, tint, water.OutDirection);
                }
                detail.Ground?.DrawHex(this, corners);
                for (int side = 0; side < 3; side++)
                {
                    grid.Add(corners[side]);
                    grid.Add(corners[side + 1]);
                }
                if (detail.Water.A > 0) DrawColoredPolygon(corners, detail.Water);
                if (detail.OutDirection >= 0)
                {
                    currents.Add(center);
                    currents.Add(center + Hex.Project(TileId.Directions[detail.OutDirection], edge));
                }
            }
        }
        PaintAura();
        if (currents.Count > 0) DrawMultiline(currents.ToArray(), new Color(JadeWhite, .63f), 1.7f, true);
        if (grid.Count > 0) DrawMultiline(grid.ToArray(), new Color(Ink, .43f), 1.1f, true);
    }
}
