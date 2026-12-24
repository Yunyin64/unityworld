using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityWorld.Core;

namespace Xianxia.Client.ArtLibrary;

/// <summary>浏览条目沿用资源目录的地址与覆盖顺序，编辑信息来自所在包。</summary>
internal sealed class ArtCatalog
{
    internal sealed record Entry(string Address, string Name, string Category, string? AuthorId, string? Part, string? Side,
        string? Root, IReadOnlyList<AssetMgr.Asset> Sources, string Usage = "");

    internal static readonly string[] Categories = ["全部", "角色", "卡牌", "地标", "地形", "背景", "图标", "界面", "特效", "未分类"];
    private readonly Dictionary<Entry, AssetMgr.Asset?> resolved = new();
    private readonly Dictionary<AssetMgr.Asset, ImageTexture> thumbnails = new();

    internal Entry[] Entries { get; }

    internal ArtCatalog(ClientAssets assets, ArtPackageStore? writer)
    {
        var meta = new Dictionary<(string, string), (ArtDraft Draft, string Root)>();
        var packages = assets.EnabledMods.Select(mod => (mod.Id, mod.Root)).ToList();
        if (writer != null) packages.Add((ClientAssets.AuthorSource, writer.Root));
        foreach (var (id, root) in packages)
        {
            string folder = Path.Combine(root, "authoring");
            if (!Directory.Exists(folder)) continue;
            foreach (string file in Directory.EnumerateFiles(folder, "*.json"))
            {
                try
                {
                    var draft = JsonSerializer.Deserialize<ArtDraft>(File.ReadAllBytes(file), ArtDraft.Json);
                    if (draft == null) continue;
                    draft.Validate();
                    if (draft.Id == Path.GetFileNameWithoutExtension(file) && draft.Image == $"src/art/{draft.Id}.png")
                        meta[(id, AssetMgr.NormalizeAddress(draft.Image))] = (draft, root);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
                { GD.PushWarning($"{file}：{error.Message}"); }
            }
        }

        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        string land = Path.Combine(GameBootstrap.ResolveDataRoot(), "Data", "LandMarkDefines");
        if (Directory.Exists(land))
        foreach (string file in Directory.EnumerateFiles(land, "*.json"))
        {
            try
            {
                using var json = JsonDocument.Parse(File.ReadAllBytes(file));
                foreach (var row in json.RootElement.EnumerateArray())
                {
                    if (row.TryGetProperty("ImagePath", out var image) && row.TryGetProperty("DisplayName", out var name) &&
                        AssetMgr.NormalizeAddress(image.GetString()) is { } address)
                        names.TryAdd(address, name.GetString() ?? address);
                }
            }
            catch (Exception error) when (error is IOException or JsonException or InvalidOperationException)
            { GD.PushWarning($"{file}：{error.Message}"); }
        }

        // 搜索按功能名也能命中一图多用的条目，作者的原始名称和地址保留。
        var uses = JsonSerializer.Deserialize<Dictionary<string, string[]>>(
            Godot.FileAccess.GetFileAsString("res://assets/presentation/art_usage.json")) ?? new();
        Entries = assets.Catalog.Assets
            .Where(item => Path.GetExtension(item.Path) is ".png" or ".webp")
            .Select(asset =>
            {
                var sources = assets.Catalog.Find(asset.Path);
                string usage = uses.TryGetValue(asset.Path, out var roles) ? string.Join("、", roles) : "";
                if (meta.TryGetValue((asset.SourceId, asset.Path), out var info))
                    return new Entry(asset.Path, info.Draft.Name, info.Draft.Part != null ? "角色" : info.Draft.Category,
                        info.Draft.Id, info.Draft.Part, info.Draft.Side, info.Root, sources, usage);
                return new Entry(asset.Path, names.GetValueOrDefault(asset.Path) ?? Path.GetFileNameWithoutExtension(asset.Path),
                    assets.IsInterfaceArt(asset.Path) ? "界面" : Category(asset.Path), null, null, null, null, sources, usage);
            }).OrderBy(e => e.Name, StringComparer.CurrentCulture).ThenBy(e => e.Address, StringComparer.Ordinal).ToArray();
    }

    private static string Category(string path)
    {
        if (path.StartsWith("cards/") || path.StartsWith("art/cards/")) return "卡牌";
        if (path.StartsWith("landmarks/")) return "地标";
        if (path.StartsWith("terrain/") || path.StartsWith("art/exploration/terrain")) return "地形";
        if (path.Contains("/backgrounds/")) return "背景";
        if (path.StartsWith("art/icons/") || path.StartsWith("buffs/")) return "图标";
        if (path == "art/battle/feedback.png") return "特效";
        if (path == "art/exploration/character_cell/meditating_cultivator.png" || path.StartsWith("animation/")) return "角色";
        if (path.StartsWith("art/exploration/character_cell/") || path.StartsWith("art/battle/moon_gate_")) return "背景";
        if (path.StartsWith("art/ui/") || path.StartsWith("scenes/")) return "界面";
        if (path.StartsWith("spine/") || path.StartsWith("art/characters/") || path.StartsWith("art/battle/poses/")) return "角色";
        return "未分类";
    }

    internal AssetMgr.Asset? Read(Entry entry, Image image)
    {
        if (resolved.TryGetValue(entry, out var prior) && prior == null) return null;
        foreach (var asset in entry.Sources)
        {
            if (prior != null && prior != asset) continue;
            if (ClientAssets.Decode(asset.Bytes.ToArray(), image) != Error.Ok) continue;
            return resolved[entry] = asset;
        }
        return resolved[entry] = null;
    }

    internal Texture2D? Thumbnail(Entry entry)
    {
        if (resolved.TryGetValue(entry, out var prior) && prior != null && thumbnails.TryGetValue(prior, out var cached))
            return cached;
        using var image = new Image();
        var asset = Read(entry, image);
        if (asset == null) return null;
        var size = image.GetSize();
        float scale = Math.Min(1f, 112f / Math.Max(size.X, size.Y));
        if (scale < 1) image.Resize(Math.Max(1, (int)(size.X * scale)), Math.Max(1, (int)(size.Y * scale)), Image.Interpolation.Lanczos);
        return thumbnails[asset] = ImageTexture.CreateFromImage(image);
    }

    internal string EffectiveSource(Entry entry)
    {
        if (!resolved.ContainsKey(entry))
        {
            using var image = new Image();
            Read(entry, image);
        }
        return resolved[entry]?.SourceId ?? "";
    }
}
