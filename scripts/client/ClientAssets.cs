using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using Xianxia.Client.Exploration;
using FileAccess = Godot.FileAccess;

namespace Xianxia.Client;

/// <summary>把 Godot 随包资源与文件系统内容交给 Core，并共享客户端解码后的纹理。</summary>
internal sealed class ClientAssets
{
    private const string PackedSpine = "res://assets/art/battle/spine/";
    private Dictionary<string, string> packedArt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> importedArt = new(StringComparer.Ordinal);
    internal IReadOnlyList<NpcAppearanceCatalog.DataSource> EnabledMods => enabledMods;
    internal const string AuthorSource = "author-library";
    internal static string AuthorRoot => OS.GetCmdlineUserArgs().FirstOrDefault(arg =>
        arg.StartsWith("--art-author-package=", StringComparison.Ordinal)) is { } option
        ? Path.GetFullPath(option["--art-author-package=".Length..])
        : ProjectSettings.GlobalizePath("user://ArtLibrary");
    private const string ModArgument = "--asset-mod=";
    private readonly Dictionary<AssetMgr.Asset, Texture2D?> textures = new();
    private readonly Dictionary<(Texture2D Texture, Rect2 Region), AtlasTexture> crops = new();
    private readonly List<NpcAppearanceCatalog.DataSource> enabledMods = new();
    private readonly Dictionary<string, NpcAppearanceCatalog> wardrobes = new(StringComparer.OrdinalIgnoreCase);
    private string installationRoot = "";
    private TerrainArt? terrain;

    internal AssetMgr Catalog { get; } = new();
    internal int Generation { get; private set; }
    internal TerrainArt Terrain => terrain ??= new TerrainArt(this);

    // 管理器保留原始字节。Godot 在同一次挂载中只解码一次，每个裁切也共享一份。
    internal void Preload(string installRoot, IEnumerable<string> arguments)
    {
        installationRoot = installRoot;
        packedArt = JsonSerializer.Deserialize<Dictionary<string, string>>(FileAccess.GetFileAsString("res://assets/presentation/art_library.json")) ?? new();
        var sources = new List<AssetMgr.Source>
        {
            new("game", () => packedArt.Keys.Concat(PackedFiles(PackedSpine, "spine/").Where(path => path.EndsWith(".json", StringComparison.Ordinal))), ReadPacked),
            AssetMgr.FromDirectory("local", Path.Combine(installRoot, "src"))
        };
        enabledMods.Clear();
        if (Directory.Exists(AuthorRoot))
        {
            try
            {
                // 完成上次中断的提交后才让资源目录读取作者包。
                _ = new ArtLibrary.ArtPackageStore(AuthorRoot);
                sources.Add(AssetMgr.FromDirectory(AuthorSource, Path.Combine(AuthorRoot, "src")));
            }
            catch (IOException error) { GD.PushWarning(error.Message); }
            catch (UnauthorizedAccessException error) { GD.PushWarning(error.Message); }
        }

        foreach (string argument in arguments.Where(arg => arg.StartsWith(ModArgument, StringComparison.Ordinal)))
        {
            string value = argument[ModArgument.Length..];
            int split = value.IndexOf('=');
            if (split <= 0 || split == value.Length - 1)
            {
                GD.PushWarning($"资源包参数应为 {ModArgument}<ID>=<目录>：{argument}");
                continue;
            }
            string id = value[..split];
            if (id == AuthorSource || sources.Any(source => source.Id == id))
            {
                GD.PushWarning($"资源包 ID 重复：{id}");
                continue;
            }
            string root = Path.GetFullPath(value[(split + 1)..]);
            sources.Add(AssetMgr.FromDirectory(id, Path.Combine(root, "src")));
            enabledMods.Add(new(id, root));
        }

        Catalog.Preload(sources, [".png", ".webp", ".json"]);
        Generation++;
        textures.Clear();
        crops.Clear();
        wardrobes.Clear();
        terrain = null;
        foreach (string message in Catalog.Diagnostics)
            GD.Print($"[AssetMgr] {message}");
        // 正式美术全库可检索，选中或实际绘制时再创建完整纹理。
    }

    // 校验的是外观候选实际依赖的图片与本次启用包。卡图仍可单独替换。
    internal string AppearanceFingerprint(string dataRoot)
    {
        var wardrobe = Appearance(dataRoot);
        var images = wardrobe.Parts("male").Concat(wardrobe.Parts("female"))
            .SelectMany(part => part.Attachments).Select(part => AssetMgr.NormalizeAddress(part.Image))
            .Concat(Catalog.Assets.Where(asset => asset.Path.StartsWith("spine/parts/", StringComparison.Ordinal)).Select(asset => asset.Path)).ToHashSet(StringComparer.Ordinal);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(string value) => hash.AppendData(Encoding.UTF8.GetBytes(value + "\n"));
        void Read(string root, string folder, string extension, Func<string, bool>? include = null)
        {
            var disk = AssetMgr.FromDirectory(folder, Path.Combine(root, folder));
            foreach (string path in disk.List().OrderBy(p => p, StringComparer.Ordinal))
            {
                string? address = AssetMgr.NormalizeAddress(path);
                if (address == null || !address.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ||
                    include?.Invoke(address) == false) continue;
                Add(folder + "/" + address);
                hash.AppendData(SHA256.HashData(disk.Read(path)));
            }
        }
        Add("local");
        Read(dataRoot, "Data/Appearance", ".json");
        Read(installationRoot, "src", ".png", images.Contains);
        foreach (var mod in enabledMods)
        {
            Add(mod.Id);
            Read(mod.Root, "Data/Appearance", ".json");
            Read(mod.Root, "src", ".png", images.Contains);
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    internal NpcAppearanceCatalog Appearance(string dataRoot)
    {
        if (wardrobes.TryGetValue(dataRoot, out var wardrobe)) return wardrobe;
        wardrobe = NpcAppearanceCatalog.Load(Catalog, dataRoot, enabledMods, path => Texture(path) != null);
        foreach (string diagnostic in wardrobe.Diagnostics)
            GD.PushWarning($"[NpcAppearance] {diagnostic}");
        wardrobes.Add(dataRoot, wardrobe);
        return wardrobe;
    }

    internal Texture2D? Texture(string path, Rect2? region = null, Vector2? minimumSize = null)
    {
        // 若覆盖包的图片无法解码，继续查前一来源。
        foreach (var asset in Catalog.Find(path))
        {
            if (!textures.TryGetValue(asset, out var texture))
            {
                using var image = new Image();
                if (Decode(asset.Bytes.ToArray(), image) == Error.Ok)
                {
                    // Battle actors use a small on-screen scale, so downsample the painted linework cleanly.
                    if (asset.Path.StartsWith("spine/parts/", StringComparison.Ordinal)) image.GenerateMipmaps();
                    texture = ImageTexture.CreateFromImage(image);
                }
                else
                    GD.PushWarning($"[AssetMgr] [{asset.SourceId}] {asset.Path} 无法解码图片。");
                textures.Add(asset, texture);
            }
            if (texture == null) continue;
            if (minimumSize is { } required && (texture.GetWidth() < required.X || texture.GetHeight() < required.Y))
            {
                GD.PushWarning($"[AssetMgr] [{asset.SourceId}] {asset.Path} 图集尺寸不足，需要至少 {required}。");
                continue;
            }
            if (region is not { } rect) return texture;
            var key = (texture, rect);
            if (!crops.TryGetValue(key, out var crop))
                crops.Add(key, crop = new AtlasTexture { Atlas = texture, Region = rect });
            return crop;
        }
        return null;
    }

    // 随包导入纹理有时由宿主还原成 PNG，按实际字节识别编码。
    internal static Error Decode(byte[] bytes, Image image)
    {
        if (bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
            bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8))
            return image.LoadWebpFromBuffer(bytes);
        if (bytes.Length < 8 || bytes[0] != 137 || !bytes.AsSpan(1, 3).SequenceEqual("PNG"u8))
            return Error.FileUnrecognized;
        return image.LoadPngFromBuffer(bytes);
    }

    internal void End()
    {
        textures.Clear();
        crops.Clear();
        wardrobes.Clear();
        terrain = null;
        enabledMods.Clear();
        importedArt.Clear();
        Catalog.End();
    }

    private static IEnumerable<string> PackedFiles(string folder, string prefix) => DirAccess.GetFilesAt(folder)
        .Concat(ResourceLoader.ListDirectory(folder))
        .Where(file => !file.EndsWith("/", StringComparison.Ordinal))
        .Distinct(StringComparer.Ordinal).Select(file => prefix + file);

    private byte[] ReadPacked(string path)
    {
        int separator = path.IndexOf('/');
        string resource = packedArt.GetValueOrDefault(path) ?? PackedSpine + path[(separator + 1)..];
        if (FileAccess.FileExists(resource)) return FileAccess.GetFileAsBytes(resource);
        // 发布包中的导入纹理是只读的。刷新作者包时复用已还原的字节。
        if (importedArt.TryGetValue(resource, out var bytes)) return bytes;
        if ((resource.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || resource.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) &&
            ResourceLoader.Exists(resource) && GD.Load<Texture2D>(resource) is { } texture)
        {
            using var image = texture.GetImage();
            if (image != null && !image.IsEmpty()) return importedArt[resource] = image.SavePngToBuffer();
        }
        throw new FileNotFoundException("随包资源不可读。", resource);
    }
}
