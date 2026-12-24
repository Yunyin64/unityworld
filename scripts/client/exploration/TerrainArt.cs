using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.UI;

namespace Xianxia.Client.Exploration;

/// <summary>探索地图、地点缩略图和区域编辑器共用的地形素材及绘制规则。</summary>
internal sealed class TerrainArt
{
    private static readonly Vector2[] HexUv =
    [
        new(1, 0.5f), new(0.75f, 1), new(0.25f, 1), new(0, 0.5f), new(0.25f, 0), new(0.75f, 0)
    ];

    internal readonly record struct Material(Texture2D Texture, Rect2 Region)
    {
        internal void DrawHex(Control canvas, Vector2[] points)
        {
            var uv = new Vector2[HexUv.Length];
            Vector2 textureSize = Texture.GetSize();
            for (int index = 0; index < uv.Length; index++)
                uv[index] = (Region.Position + Region.Size * HexUv[index]) / textureSize;
            canvas.DrawColoredPolygon(points, Colors.White, uv, Texture);
        }

        internal void DrawThumbnail(Control canvas, Rect2 area)
        {
            if (area.HasArea()) canvas.DrawTextureRectRegion(Texture, area, Cover(area.Size));
        }

        private Rect2 Cover(Vector2 size)
        {
            float scale = Mathf.Max(size.X / Region.Size.X, size.Y / Region.Size.Y);
            Vector2 cropSize = size / scale;
            return new Rect2(Region.GetCenter() - cropSize / 2, cropSize);
        }
    }

    private readonly ClientAssets assets;
    private readonly Dictionary<string, string[]> tiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Color, string Symbol)> legend = new(StringComparer.Ordinal);
    private readonly HashSet<string> warnings = new(StringComparer.Ordinal);

    internal TerrainArt(ClientAssets assets)
    {
        this.assets = assets;
        using var manifest = JsonDocument.Parse(FileAccess.GetFileAsString(ExplorationArt.Manifest));
        foreach (var item in manifest.RootElement.GetProperty("legend").EnumerateObject())
            legend.Add(item.Name, (item.Value.GetProperty("color").GetString()!, item.Value.GetProperty("symbol").GetString()!));
        foreach (var item in manifest.RootElement.GetProperty("terrain").EnumerateObject())
        {
            string primary = item.Value.GetProperty("texture").GetString()!;
            tiles[item.Name] = [primary, .. item.Value.GetProperty("variants").EnumerateArray().Select(path => path.GetString()!)];
        }
    }

    // 正式地图、缩略图、编辑器和 3D 视图共用图例。外部地块保留内容包提供的标识。
    internal (string Color, string Symbol) Legend(TileDefine? tile)
    {
        if (tile == null) return (UiPalette.Hex("region.unassigned"), "");
        return legend.GetValueOrDefault(tile.ID, (tile.Color, tile.Symbol));
    }

    internal Material? Resolve(string id, string assetRef, TileId? cell = null, int seed = 0, int plane = 0)
    {
        string address = assetRef.Trim();
        var builtIn = tiles.GetValueOrDefault(id);
        if (builtIn != null && address == builtIn[0])
            address = Pick(builtIn, cell, seed, plane);

        if (assets.Texture(address) is { } texture)
            return new Material(texture, new Rect2(Vector2.Zero, texture.GetSize()));

        if (address.Length > 0)
            Warn($"reference/{id}/{address}", $"地形 {id} 的 AssetRef 不可用：{address}。尝试同 ID 内置单图。");
        if (builtIn != null && assets.Texture(builtIn[0]) is { } fallback)
            return new Material(fallback, new Rect2(Vector2.Zero, fallback.GetSize()));
        // 已登记的通用图例本身可承担地形表现。已配置贴图却读不到仍需报告。
        if (builtIn != null || !legend.ContainsKey(id))
            Warn("missing/" + id, $"地形 {id} 缺少图片，使用地块颜色和字标。");
        return null;
    }

    private static string Pick(string[] variants, TileId? cell, int seed, int plane)
    {
        if (cell is not { } position) return variants[0];
        // 同一坐标在缩放、平移和重新打开时选到相同的裁切。
        uint hash = 2166136261;
        unchecked
        {
            hash = (hash ^ (uint)seed) * 16777619;
            hash = (hash ^ (uint)plane) * 16777619;
            hash = (hash ^ (uint)position.Q) * 16777619;
            hash = (hash ^ (uint)position.R) * 16777619;
        }
        return variants[hash % (uint)variants.Length];
    }

    private void Warn(string key, string message)
    {
        if (warnings.Add(key)) GD.PushWarning(message);
    }
}
