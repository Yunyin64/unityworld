using System;
using System.Collections.Generic;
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
    /// <summary>保存新卡及功法数据，或按原定义迁移、更新已有卡，返回实际保存路径。</summary>
    internal static string Save(TemplateCatalog catalog, CardDefine definition, CardDefine? original = null,
        CultivationDefine? cultivation = null, CultivationDefine? originalCultivation = null, string? newCardLua = null)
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
        if (original == null && definition.Keywords.Contains("GongFa") && cultivation == null)
            throw new InvalidDataException("请填写功法数据。");
        if (cultivation != null && originalCultivation == null && !definition.Keywords.Contains("GongFa"))
            throw new InvalidDataException("新增功法数据需要 GongFa 关键词。");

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

        var writes = new List<(string Path, string Temporary, bool Exists)>();
        var committed = new List<(string Path, string? Backup)>();
        void Stage(string path, JsonElement rows, int? index, JsonElement? value)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            writes.Add((path, temporary, File.Exists(path)));
            WriteCards(temporary, rows, index, value);
        }
        try
        {
            var current = TemplateCatalog.Load(catalog.DataRoot, catalog.Appearance);
            if (current.DataFingerprint != catalog.DataFingerprint)
                throw new InvalidDataException("玩法数据已变化，请刷新卡库后重试。");
            var currentCard = current.GetCard(definition.ID);
            var source = current.GetSource("Card", definition.ID);
            if (original == null && currentCard != null)
                throw new InvalidDataException("已有同 ID 卡牌：" + definition.ID);
            if (newCardLua != null)
            {
                if (original != null || !definition.ID.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
                    throw new InvalidDataException("卡牌脚本只能随合法 ID 的新卡保存。");
                string folder = Path.Combine(catalog.DataRoot, "Data", "Card", "Lua");
                Directory.CreateDirectory(folder);
                string script = Path.Combine(folder, definition.ID + ".lua");
                if (File.Exists(script)) throw new InvalidDataException("已有同 ID 的卡牌脚本：" + definition.ID);
                string stagingScript = script + "." + Guid.NewGuid().ToString("N") + ".tmp";
                writes.Add((script, stagingScript, false));
                // 先落脚本，再提交引用它的卡牌 JSON，沿用卡牌保存的回滚机制。
                using var stream = new FileStream(stagingScript, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(Encoding.UTF8.GetBytes(newCardLua));
                stream.Flush(true);
            }
            if (original != null && (source == null || currentCard == null ||
                JsonSerializer.Serialize(original, TemplateJson.Options) != JsonSerializer.Serialize(currentCard, TemplateJson.Options)))
                throw new InvalidDataException("这张卡的定义已变化，请刷新卡库并还原表单后重新编辑。");

            string? sourcePath = source == null ? null : Path.GetFullPath(source.File, catalog.DataRoot);
            bool migrate = sourcePath != null && !string.Equals(sourcePath, destination,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            using var existing = ReadCards(destination);
            using var sourceCards = migrate ? ReadCards(sourcePath!) : null;
            var records = sourceCards?.RootElement ?? existing.RootElement;
            int? sourceIndex = source?.Index - 1;
            var saved = sourceIndex is int index
                ? ApplyEdits(records[index], original!, definition, "DisplayName", "desc", "rarity", "manaCost", "keywords")
                : SerializeNewCard(definition);
            definition = saved.Deserialize<CardDefine>(TemplateJson.Options)!;
            string? error = CardLibraryQuery.UnavailableReason(definition, current);
            if (error != null) throw new InvalidDataException(error);

            if (migrate || sourceIndex is not int oldCardRow || saved.GetRawText() != records[oldCardRow].GetRawText())
                Stage(destination, existing.RootElement, migrate ? null : sourceIndex, saved);
            if (migrate) Stage(sourcePath!, records, sourceIndex, null);
            if (cultivation != null)
            {
                var previous = current.GetCultivation(definition.ID);
                if (originalCultivation == null && previous != null)
                    throw new InvalidDataException("已有同 ID 功法：" + definition.ID);
                if (originalCultivation != null && (previous == null ||
                    JsonSerializer.Serialize(previous, TemplateJson.Options) != JsonSerializer.Serialize(originalCultivation, TemplateJson.Options)))
                    throw new InvalidDataException("这门功法已变化，请刷新卡库并还原表单后重新编辑。");
                var cultivationSource = current.GetSource("Practice/GongFa", definition.ID);
                string path = cultivationSource == null
                    ? Path.Combine(catalog.DataRoot, "Data", "Practice", "GongFa", "NewGongFa.json")
                    : Path.GetFullPath(cultivationSource.File, catalog.DataRoot);
                using var cultivationRecords = ReadCards(path);
                int? cultivationIndex = cultivationSource?.Index - 1;
                var savedCultivation = SaveCultivationDefinition(definition, cultivation, previous, current,
                    cultivationIndex is int row ? cultivationRecords.RootElement[row] : default);
                if (cultivationIndex is not int oldRow || savedCultivation.GetRawText() != cultivationRecords.RootElement[oldRow].GetRawText())
                    Stage(path, cultivationRecords.RootElement, cultivationIndex, savedCultivation);
            }
            current.AssertDiskUnchanged();
            foreach (var write in writes)
            {
                string? backup = write.Exists && writes.Count > 1 ? write.Temporary + ".bak" : null;
                try
                {
                    if (write.Exists) File.Replace(write.Temporary, write.Path, backup);
                    else File.Move(write.Temporary, write.Path);
                    committed.Add((write.Path, backup));
                }
                catch (Exception exception) when (committed.Count > 0 && (exception is IOException or UnauthorizedAccessException))
                {
                    // 后续文件提交失败时倒序恢复，卡表迁移和功法写入共用同一事务。
                    var recovery = new List<string>();
                    for (int i = committed.Count - 1; i >= 0; i--)
                    {
                        var prior = committed[i];
                        try
                        {
                            if (prior.Backup == null) File.Delete(prior.Path);
                            else File.Replace(prior.Backup, prior.Path, null);
                        }
                        catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException)
                        {
                            recovery.Add(prior.Backup ?? prior.Path);
                        }
                    }
                    if (recovery.Count > 0)
                        throw new IOException("卡牌保存回滚失败，请检查：" + string.Join("、", recovery), exception);
                    string failure = write.Path == sourcePath ? "无法从原卡表移出卡牌，迁移已撤回：" : "功法数据写入失败，卡牌保存已撤回：";
                    throw new IOException(failure + write.Path, exception);
                }
            }
            foreach (var write in committed) DeleteStagingFile(write.Backup);
            return destination;
        }
        finally
        {
            foreach (var write in writes) DeleteStagingFile(write.Temporary);
            mutex.ReleaseMutex();
        }
    }

    private static JsonElement SaveCultivationDefinition(CardDefine card, CultivationDefine edited,
        CultivationDefine? original, TemplateCatalog catalog, JsonElement record)
    {
        if ((edited.PathType != original?.PathType && edited.PathType is not (PracticePath.Ling or PracticePath.Wu or PracticePath.Hun)) ||
            edited.RealmLevel < 0 || edited.MaxPoint < 1 || !float.IsFinite(edited.Completeness) || edited.Completeness is < 0 or > 1)
            throw new InvalidDataException("请检查功法道途、境界、修炼上限与完整度。");
        foreach (var point in edited.Points ?? [])
        {
            if (point.Type != CultivationPointType.Card) continue; // 其他类型保留原有数据。
            bool existed = original?.Points?.Any(previous => previous.Type == point.Type &&
                previous.RefId == point.RefId && previous.Threshold == point.Threshold) == true;
            bool newlyOutOfReach = original != null && edited.MaxPoint < original.MaxPoint && point.Threshold <= original.MaxPoint;
            if ((point.Threshold < 0 || point.Threshold > edited.MaxPoint) && (!existed || newlyOutOfReach))
                throw new InvalidDataException($"卡牌奖励的解锁点数须在 0 到 {edited.MaxPoint} 之间。");
            if (!existed && point.RefId != card.ID &&
                (string.IsNullOrWhiteSpace(point.RefId) || catalog.GetCard(point.RefId) == null))
                throw new InvalidDataException("请为每个卡牌奖励选择有效卡牌。");
        }

        var layout = BuildCultivationLayout(card, edited, catalog, original);
        var saved = TemplateJson.Clone(edited);
        if (original == null)
        {
            saved.ID = card.ID;
            saved.DisplayName = card.DisplayName;
            saved.Desc = card.Desc;
            saved.BackpackLevels = [layout];
            return JsonSerializer.SerializeToElement(saved, TemplateJson.Options);
        }

        var originalLayout = original.GetBackpackDefinition(1);
        bool resized = layout.Width != originalLayout.Width || layout.Height != originalLayout.Height;
        if (!resized)
        {
            // 显式等级布局的宽高可能与顶层旧字段不同，表单读取一级的真实尺寸。
            saved.BackpackWidth = original.BackpackWidth;
            saved.BackpackHeight = original.BackpackHeight;
        }
        var updated = ApplyEdits(record, original, saved,
            "PathType", "RealmLevel", "MaxPoint", "Completeness", "BackpackWidth", "BackpackHeight");
        var originalPoints = original.Points ?? [];
        var savedPoints = saved.Points ?? [];
        bool rewardsChanged = JsonSerializer.Serialize(originalPoints, TemplateJson.Options) !=
            JsonSerializer.Serialize(savedPoints, TemplateJson.Options);
        bool resizeLevel = resized && original.BackpackLevels.Count > 0;
        if (!resizeLevel && !rewardsChanged) return updated;

        var json = ReadObject(updated);
        if (resizeLevel)
        {
            string levelsKey = FindProperty(json, "BackpackLevels");
            int levelIndex = original.BackpackLevels.FindIndex(level => level.Level == 1);
            var level = json[levelsKey]![levelIndex]!.AsObject();
            level[FindProperty(level, "Width")] = layout.Width;
            level[FindProperty(level, "Height")] = layout.Height;
            if (originalLayout.ValidCells.Count > 0)
                level[FindProperty(level, "ValidCells")] = new JsonArray();
        }
        if (rewardsChanged)
        {
            string pointsKey = FindProperty(json, "Points");
            var originalRows = json[pointsKey] as JsonArray;
            var used = new HashSet<int>();
            var rewards = new JsonArray();
            foreach (var point in savedPoints)
            {
                // 保留未变动的奖励节点原文，包括当前表单不识别的附加字段。
                int index = -1;
                for (int i = 0; i < originalPoints.Length; i++)
                {
                    var previous = originalPoints[i];
                    if (used.Contains(i) || previous.Type != point.Type || previous.Threshold != point.Threshold || previous.RefId != point.RefId)
                        continue;
                    index = i;
                    break;
                }
                rewards.Add(index >= 0 && originalRows != null
                    ? originalRows[index]?.DeepClone()
                    : JsonSerializer.SerializeToNode(point, TemplateJson.Options));
                if (index >= 0) used.Add(index);
            }
            json[pointsKey] = rewards;
        }
        return JsonSerializer.SerializeToElement(json, TemplateJson.Options);
    }

    /// <summary>把整个基础卡形放在一级矩形背包中央，固定格使用玩法内部坐标。</summary>
    internal static BackpackLevelDefine BuildCultivationLayout(CardDefine card, CultivationDefine cultivation,
        TemplateCatalog catalog, CultivationDefine? original = null)
    {
        var shape = card.GetShape(catalog.GetShape);
        int width = cultivation.BackpackWidth;
        int height = cultivation.BackpackHeight;
        int shapeWidth = shape.Max(cell => cell.X) + 1;
        int shapeHeight = shape.Max(cell => cell.Y) + 1;
        if (shapeWidth > width || shapeHeight > height)
            throw new InvalidDataException($"背包至少需要 {shapeWidth}×{shapeHeight} 格才能放下功法卡。");

        if (original != null)
        {
            var layout = original.GetBackpackDefinition(1);
            if (layout.Width == width && layout.Height == height) return layout;
            layout.Width = width;
            layout.Height = height;
            // 缩放整个矩形时，沿用现有主功法锚点与特殊格。
            layout.ValidCells.Clear();
            layout.GetValidCells();
            return layout;
        }

        int x = (width - shapeWidth) / 2;
        int y = (height - shapeHeight) / 2;
        return new BackpackLevelDefine
        {
            Width = width,
            Height = height,
            MainCardCells = shape.Select(cell => new BackpackCell(cell.X + x, cell.Y + y)).ToList()
        };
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

    private static JsonElement SerializeNewCard(CardDefine definition)
    {
        var json = JsonSerializer.SerializeToNode(definition, TemplateJson.Options)!.AsObject();
        var defaults = new CardDefine();
        // 新卡省略可由 CardDefine 补齐的机制默认值，保留有实际配置的数值。
        if (definition.AmountMax == defaults.AmountMax) json.Remove(nameof(CardDefine.AmountMax));
        if (definition.StackMax == defaults.StackMax) json.Remove(nameof(CardDefine.StackMax));
        return JsonSerializer.SerializeToElement(json, TemplateJson.Options);
    }

    private static JsonObject ReadObject(JsonElement source) => JsonNode.Parse(source.GetRawText(),
        documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip })!.AsObject();

    private static string FindProperty(JsonObject json, string name) => json.Select(property => property.Key)
        .LastOrDefault(key => key.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? name;

    private static JsonElement ApplyEdits<T>(JsonElement source, T original, T edited, params string[] fields)
    {
        JsonObject? updated = null;
        var previous = JsonSerializer.SerializeToElement(original, TemplateJson.Options);
        var values = JsonSerializer.SerializeToElement(edited, TemplateJson.Options);
        // 只覆盖表单字段，保留形状、标签、战斗行为配置及 Mod 扩展数据。
        foreach (string field in fields)
        {
            string json = values.GetProperty(field).GetRawText();
            if (json == previous.GetProperty(field).GetRawText()) continue;
            updated ??= ReadObject(source);
            updated[FindProperty(updated, field)] = JsonNode.Parse(json);
        }
        return updated == null ? source : JsonSerializer.SerializeToElement(updated, TemplateJson.Options);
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
