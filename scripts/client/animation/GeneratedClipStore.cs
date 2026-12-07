using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Xianxia.Client.MotionEditing;

/// <summary>独立目录里的动作快照及列表元数据。</summary>
internal sealed class GeneratedClipStore(string root)
{
    internal sealed record Entry(string Id, string Name, string Track, float Rate, double[] Times);

    internal string[] List() => Directory.EnumerateDirectories(root)
        .Where(folder => !Path.GetFileName(folder).StartsWith(".", StringComparison.Ordinal))
        .OrderByDescending(Directory.GetCreationTimeUtc).ToArray();

    internal static Entry Read(string folder)
    {
        string path = Path.Combine(folder, "clip.json");
        var entry = JsonSerializer.Deserialize<Entry>(File.ReadAllText(path));
        if (entry is not { Id.Length: > 0, Name.Length: > 0, Track.Length: > 0, Rate: > 0, Times.Length: > 0 } ||
            entry.Times[0] != 0 || entry.Times.Any(t => !double.IsFinite(t)) ||
            entry.Times.Zip(entry.Times.Skip(1)).Any(pair => pair.First >= pair.Second))
            throw new InvalidDataException($"成品列表记录无效：{path}");
        return entry;
    }

    internal Entry Save(string name, float rate, double[] times, MotionCharacter character, PartPose[][] frames)
    {
        string id = Guid.NewGuid().ToString("N");
        var entry = new Entry(id, name, SpineClipWriter.Track, rate, times);
        string staging = Path.Combine(root, "." + id);
        Directory.CreateDirectory(staging);
        try
        {
            SpineClipWriter.Write(staging, character, times, frames);
            File.WriteAllBytes(Path.Combine(staging, "clip.json"), JsonSerializer.SerializeToUtf8Bytes(entry));
            _ = SpineClipWriter.Open(staging, entry.Track);
            Directory.Move(staging, Path.Combine(root, id));
            return entry;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }
}
