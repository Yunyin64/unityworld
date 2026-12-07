using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Xianxia.Client.ArtLibrary;

/// <summary>一个可搬运作者包。借助进程间文件锁与可恢复日志提交源图、结果图及描述。</summary>
internal sealed class ArtPackageStore
{
    internal readonly string Root;
    private readonly bool readOnly;
    internal string Name => Path.GetFileName(Root);

    internal ArtPackageStore(string root, bool readOnly = false)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        this.readOnly = readOnly;
        if (readOnly) return;
        Directory.CreateDirectory(Root);
        using var handle = Lock();
        Recover();
    }

    internal static void CheckId(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 100 || !char.IsAsciiLetterOrDigit(id[0]) ||
            id.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')) || id.EndsWith('.'))
            throw new InvalidDataException("素材或模板 ID 无效。");
    }

    internal static void CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > 16384 || height > 16384 || (long)width * height > 32_000_000)
            throw new InvalidDataException("图片尺寸无效或超过编辑画布容量。");
    }

    internal string Resolve(string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(':'))
            throw new InvalidDataException("图片引用应为包内相对路径。");
        string result = Path.GetFullPath(Path.Combine(Root, relative));
        if (!result.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("图片引用超出了素材包。");
        return result;
    }

    private FileStream Lock() => new(Resolve(".art-library.lock"), FileMode.OpenOrCreate, System.IO.FileAccess.ReadWrite, FileShare.None);

    internal static string Revision(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal (ArtDraft Draft, byte[] Source, string Revision) Open(string id)
    {
        CheckId(id);
        using var handle = readOnly ? null : Lock();
        if (!readOnly) Recover();
        var bytes = File.ReadAllBytes(Resolve($"authoring/{id}.json"));
        var draft = JsonSerializer.Deserialize<ArtDraft>(bytes, ArtDraft.Json) ?? throw new InvalidDataException("编辑记录为空。");
        draft.Validate();
        if (draft.Id != id || draft.SourceImage != $"sources/{id}.png" || draft.Image != $"src/art/{id}.png")
            throw new InvalidDataException("编辑记录与素材 ID 不一致。");
        return (draft, File.ReadAllBytes(Resolve(draft.SourceImage)), Revision(bytes));
    }

    internal string Save(ArtDraft draft, byte[] sourcePng, byte[] resultPng, string? expectedRevision)
    {
        draft.Validate();
        draft.SetPaths();
        using var handle = Lock();
        Recover();
        string record = $"authoring/{draft.Id}.json";
        string? actual = File.Exists(Resolve(record)) ? Revision(File.ReadAllBytes(Resolve(record))) : null;
        if (actual != expectedRevision) throw new IOException("该素材已被其他操作修改。请另存副本或重新打开。");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(draft, ArtDraft.Json);
        Commit(new() { [draft.SourceImage] = sourcePng, [draft.Image] = resultPng, [record] = bytes });
        return Revision(bytes);
    }

    internal void SaveTemplate(ArtTemplate template)
    {
        template.Validate();
        using var handle = Lock();
        Recover();
        string file = $"templates/{template.Id}.json";
        if (File.Exists(Resolve(file))) throw new IOException("模板标识已存在。");
        Commit(new() { [file] = JsonSerializer.SerializeToUtf8Bytes(template, ArtDraft.Json) });
    }

    internal string Export(ArtDraft draft, ArtTemplate template, byte[] png, string revision)
    {
        using var handle = Lock();
        Recover();
        if (Revision(File.ReadAllBytes(Resolve($"authoring/{draft.Id}.json"))) != revision)
            throw new IOException("源素材已更新，请重新打开后导出。");
        // 图片按内容命名，读取旧描述的其他工具仍能取得同一版本的图。
        string image = "part-" + Revision(png)[..16].ToLowerInvariant() + ".png";
        string folder = $"standard/{draft.Id}/";
        var keys = LimbArtGeometry.Joints(template.Part);
        var description = new { draft.Id, draft.Part, draft.Side, templateId = template.Id, image, size = template.Size,
            anchors = new Dictionary<string, float[]> { [keys.Start] = template.Start, [keys.End] = template.End } };
        Commit(new() { [folder + image] = png, [folder + "part.json"] = JsonSerializer.SerializeToUtf8Bytes(description, ArtDraft.Json) });
        return Resolve(folder + "part.json");
    }

    // 提交前备份各目标，最后原子移除日志标志。有日志即回滚，重复恢复也安全。
    private void Commit(Dictionary<string, byte[]> output)
    {
        string working = Resolve(".art-transaction");
        Directory.CreateDirectory(working);
        var paths = output.Keys.ToArray();
        for (int i = 0; i < paths.Length; i++)
        {
            string dest = Resolve(paths[i]);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            if (File.Exists(dest)) File.Copy(dest, Path.Combine(working, i + ".old"));
            File.WriteAllBytes(Path.Combine(working, i + ".new"), output[paths[i]]);
        }
        string manifest = Path.Combine(working, "pending.json");
        File.WriteAllBytes(manifest + ".tmp", JsonSerializer.SerializeToUtf8Bytes(paths));
        File.Move(manifest + ".tmp", manifest);
        try
        {
            for (int i = 0; i < paths.Length; i++)
                File.Move(Path.Combine(working, i + ".new"), Resolve(paths[i]), true);
            File.Delete(manifest);
        }
        finally { Recover(); }
    }

    private void Recover()
    {
        string working = Resolve(".art-transaction");
        if (!Directory.Exists(working)) return;
        string manifest = Path.Combine(working, "pending.json");
        if (File.Exists(manifest))
        {
            var paths = JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(manifest)) ?? throw new IOException("提交日志损坏。");
            for (int i = 0; i < paths.Length; i++)
            {
                // 暂存文件仍在，表示这一步尚未替换目标。
                if (File.Exists(Path.Combine(working, i + ".new"))) continue;
                string dest = Resolve(paths[i]);
                string backup = Path.Combine(working, i + ".old");
                if (File.Exists(backup)) File.Copy(backup, dest, true);
                else if (File.Exists(dest)) File.Delete(dest);
            }
            File.Delete(manifest);
        }
        Directory.Delete(working, true);
    }

    internal static byte[] RenderCanvas(ArtDraft draft, Image source)
    {
        draft.Validate();
        var crop = new Rect2I(draft.Canvas[0], draft.Canvas[1], draft.Canvas[2], draft.Canvas[3]);
        using var result = Image.CreateEmpty(crop.Size.X, crop.Size.Y, false, Image.Format.Rgba8);
        var overlap = crop.Intersection(new Rect2I(Vector2I.Zero, source.GetSize()));
        if (overlap.HasArea()) result.BlitRect(source, overlap, overlap.Position - crop.Position);
        return result.SavePngToBuffer();
    }
}
