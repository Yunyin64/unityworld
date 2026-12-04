using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using UnityWorld.Game.Data;

namespace Xianxia.Client.Templates;

internal static class TemplateCardStore
{
    /// <summary>保存新卡或按原定义迁移、更新已有卡，返回实际保存路径。</summary>
    internal static string Save(TemplateCatalog catalog, CardDefine definition, CardDefine? original = null)
    {
        if (string.IsNullOrWhiteSpace(definition.ID))
            throw new InvalidDataException("卡牌 ID 不能为空。");
        if (string.IsNullOrWhiteSpace(definition.DisplayName))
            throw new InvalidDataException("请填写卡牌名称。");
        if (original == null && string.IsNullOrWhiteSpace(definition.SizeShape))
            throw new InvalidDataException("请先拖入一个形状。");
        if (definition.Rarity is < 0 or > 3)
            throw new InvalidDataException("稀有度须为 0 至 3。");
        if (definition.ManaCost.Values.Any(amount => amount <= 0))
            throw new InvalidDataException("灵元需求须为正整数。");

        string destination = Path.Combine(catalog.DataRoot, "Data", "Card", "NewCard.json");
        string lockPath = OperatingSystem.IsWindows() ? destination.ToUpperInvariant() : destination;
        string lockKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lockPath)));
        using var mutex = new Mutex(false, "Xianxia.TemplateCard." + lockKey);
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(2)))
                throw new IOException("另一个编辑器正在保存卡牌，请稍后重试。");
        }
        catch (AbandonedMutexException)
        {
            // 上次写入可能中断。获得锁后仍完整重读目录和文件，再决定能否提交。
        }

        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string? sourceTemporary = null;
        string? backup = null;
        try
        {
            var current = TemplateCatalog.Load(catalog.DataRoot, catalog.Appearance);
            if (current.DataFingerprint != catalog.DataFingerprint)
                throw new InvalidDataException("玩法数据已变化，请刷新卡库后重试。");
            var currentCard = current.GetCard(definition.ID);
            var source = current.GetSource("Card", definition.ID);
            if (original == null && currentCard != null)
                throw new InvalidDataException("已有同 ID 卡牌：" + definition.ID);
            if (original != null && (source == null || currentCard == null ||
                JsonSerializer.Serialize(original, TemplateJson.Options) != JsonSerializer.Serialize(currentCard, TemplateJson.Options)))
                throw new InvalidDataException("这张卡的定义已变化，请刷新卡库并还原表单后重新编辑。");

            string? sourcePath = source == null ? null : Path.GetFullPath(source.File, catalog.DataRoot);
            bool migrate = sourcePath != null && !string.Equals(sourcePath, destination,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            bool existed = File.Exists(destination);
            using var existing = ReadCards(destination);
            using var sourceCards = migrate ? ReadCards(sourcePath!) : null;
            var records = sourceCards?.RootElement ?? existing.RootElement;
            int? sourceIndex = source?.Index - 1;
            var saved = sourceIndex is int index
                ? ApplyEdits(records[index], original!, definition)
                : JsonSerializer.SerializeToElement(definition, TemplateJson.Options);
            definition = saved.Deserialize<CardDefine>(TemplateJson.Options)!;
            string? error = CardLibraryQuery.UnavailableReason(definition, current);
            if (error != null) throw new InvalidDataException(error);

            WriteCards(temporary, existing.RootElement, migrate ? null : sourceIndex, saved);
            if (migrate)
            {
                sourceTemporary = sourcePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                WriteCards(sourceTemporary, records, sourceIndex, null);
            }
            current.AssertDiskUnchanged();
            if (migrate && existed) backup = temporary + ".bak";
            if (existed) File.Replace(temporary, destination, backup);
            else File.Move(temporary, destination);

            if (sourceTemporary != null)
            {
                try { File.Replace(sourceTemporary, sourcePath!, null); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // 先发布新位置，避免迁移中断时卡牌丢失。原卡表写入失败时撤回目标。
                    try
                    {
                        if (backup != null) File.Replace(backup, destination, null);
                        else File.Delete(destination);
                    }
                    catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException)
                    {
                        throw new IOException($"卡牌迁移回滚失败，请检查 {sourcePath} 与 {destination}。"
                            + (backup == null ? "" : $" 原制卡文件备份：{backup}"), rollback);
                    }
                    throw new IOException("无法从原卡表移出卡牌，迁移已撤回：" + sourcePath, exception);
                }
            }
            DeleteStagingFile(backup);
            return destination;
        }
        finally
        {
            DeleteStagingFile(temporary);
            DeleteStagingFile(sourceTemporary);
            mutex.ReleaseMutex();
        }
    }

    private static JsonDocument ReadCards(string path)
    {
        string json = File.Exists(path) ? File.ReadAllText(path) : "";
        // 空文件与玩法目录的读取规则一致，可作为空数组补写。
        var records = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "[]" : json,
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        if (records.RootElement.ValueKind == JsonValueKind.Array) return records;
        records.Dispose();
        throw new InvalidDataException($"{Path.GetFileName(path)} 的根节点必须是数组。");
    }

    private static JsonElement ApplyEdits(JsonElement source, CardDefine original, CardDefine edited)
    {
        var updated = JsonNode.Parse(source.GetRawText(),
            documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip })!.AsObject();
        var previous = JsonSerializer.SerializeToElement(original, TemplateJson.Options);
        var values = JsonSerializer.SerializeToElement(edited, TemplateJson.Options);
        // 只覆盖表单字段，保留形状、标签、战斗行为配置及 Mod 扩展数据。
        foreach (string field in new[] { "DisplayName", "desc", "rarity", "manaCost", "keywords" })
        {
            string json = values.GetProperty(field).GetRawText();
            if (json == previous.GetProperty(field).GetRawText()) continue;
            string key = updated.Select(property => property.Key)
                .LastOrDefault(key => key.Equals(field, StringComparison.OrdinalIgnoreCase)) ?? field;
            updated[key] = JsonNode.Parse(json);
        }
        return JsonSerializer.SerializeToElement(updated, TemplateJson.Options);
    }

    private static void WriteCards(string path, JsonElement records, int? index, JsonElement? updated)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = TemplateJson.Options.Encoder });
        writer.WriteStartArray();
        for (int i = 0; i < records.GetArrayLength(); i++)
        {
            if (i != index) records[i].WriteTo(writer);
            else updated?.WriteTo(writer);
        }
        if (index == null) updated?.WriteTo(writer);
        writer.WriteEndArray();
        writer.Flush();
        stream.Flush(true);
    }

    private static void DeleteStagingFile(string? path)
    {
        if (path == null) return;
        // 临时文件和备份不参与目录读取，清理失败不改变保存结果。
        try { File.Delete(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }
}
