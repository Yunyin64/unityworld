using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Templates;

/// <summary>确认时存下完整效果和当前评分，建议分可以单独更改。</summary>
internal sealed record TcaCardSample(Guid Id, DateTimeOffset Created, CardDefine Card, TcaDraft Effects,
    double CurrentScore, double? SuggestedScore, string Lua);

/// <summary>将每条确认记录单独持久化，回看时复制为可编辑草稿。</summary>
internal sealed class TcaSampleStore(string directory)
{
    internal IReadOnlyList<TcaCardSample> Load()
    {
        if (!Directory.Exists(directory)) return [];
        var records = new List<TcaCardSample>();
        foreach (string path in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                var sample = JsonSerializer.Deserialize<TcaCardSample>(File.ReadAllText(path), TemplateJson.Options)
                    ?? throw new InvalidDataException("缺少样本内容。");
                records.Add(sample);
            }
            catch (JsonException error)
            {
                throw new InvalidDataException($"读不到样本 {Path.GetFileName(path)}：{error.Message}", error);
            }
        }
        return records.OrderByDescending(sample => sample.Created).ThenBy(sample => sample.Id).ToArray();
    }

    internal void Save(TcaCardSample sample, bool replace = false)
    {
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, $"{sample.Id:N}.json");
        string staged = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, sample, TemplateJson.Options);
                stream.Flush(true);
            }
            File.Move(staged, target, replace);
        }
        finally
        {
            if (File.Exists(staged)) File.Delete(staged);
        }
    }
}
