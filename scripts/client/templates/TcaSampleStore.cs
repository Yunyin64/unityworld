using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Templates;

/// <summary>确认时存下完整效果和当前评分，建议分可以单独更改。</summary>
internal sealed record TcaCardSample(Guid Id, DateTimeOffset Created, CardDefine Card, TcaTemplate Effects,
    double CurrentScore, double? SuggestedScore)
{
    /// <summary>确认时各段结尾的原文，供列表加粗显示。</summary>
    public string[] OutcomeTexts { get; init; } = [];

    /// <summary>功法牌的属性、布局和奖励节点随样本保存。</summary>
    public CultivationDefine? Cultivation { get; init; }
}

/// <summary>将每条确认记录单独持久化，回看时复制为可编辑草稿。</summary>
internal sealed class TcaSampleStore(string directory)
{
    internal IReadOnlyList<TcaCardSample> Load(out List<string> errors)
    {
        errors = [];
        if (!Directory.Exists(directory)) return [];
        var records = new List<TcaCardSample>();
        foreach (string path in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                var sample = JsonSerializer.Deserialize<TcaCardSample>(File.ReadAllText(path), TemplateJson.Options)
                    ?? throw new InvalidDataException("缺少样本内容。");
                if (sample.Id == Guid.Empty || sample.Card == null || sample.Effects?.Effects is not { Count: 1 or 2 } ||
                    sample.Effects.Effects.Any(effect => effect?.Slots == null || effect.Slots.Any(slot => slot?.Parameters == null)))
                    throw new InvalidDataException("样本缺少卡牌、效果段或槽位参数。");
                records.Add(sample);
            }
            catch (Exception error) when (error is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                errors.Add($"读不到样本 {Path.GetFileName(path)}：{error.Message}");
            }
        }
        return records.OrderByDescending(sample => sample.Created).ThenBy(sample => sample.Id).ToArray();
    }

    internal int Clear(out List<string> errors)
    {
        errors = [];
        if (!Directory.Exists(directory)) return 0;
        int deleted = 0;
        foreach (string path in Directory.GetFiles(directory, "*.json"))
        {
            try
            {
                File.Delete(path);
                deleted++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                errors.Add($"无法删除样本 {Path.GetFileName(path)}：{error.Message}");
            }
        }
        return deleted;
    }

    internal void Save(TcaCardSample sample, bool replace = false)
    {
        string target = Path.Combine(directory, $"{sample.Id:N}.json");
        string staged = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, sample, TemplateJson.Options);
                stream.Flush(true);
            }
            // 建议分只能修改已有样本，避免其他窗口把已清空的样本写回来。
            if (replace) File.Replace(staged, target, null);
            else File.Move(staged, target);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new InvalidDataException($"样本「{sample.Card.DisplayName}」保存失败（{Path.GetFileName(target)}）：{error.Message}", error);
        }
        finally
        {
            if (File.Exists(staged)) File.Delete(staged);
        }
    }

    /// <summary>将样本的卡牌与功法定义一并写入数据表。已存在相同定义时返回 false。</summary>
    internal static bool Adopt(TemplateCatalog catalog, TcaCardSample sample, IReadOnlyCollection<int>? totals = null, bool equal = false)
    {
        var current = TemplateCatalog.Load(catalog.DataRoot, catalog.Appearance);
        if (sample.Card.Keywords.Contains("GongFa"))
        {
            if (sample.Cultivation == null) throw new InvalidDataException("功法样本缺少配套数据。");
            foreach (var level in sample.Cultivation.BackpackLevels.Select(l => l.Level).Prepend(1))
                TemplateCardStore.BuildCultivationLayout(sample.Card, sample.Cultivation, current, level);
        }
        var saved = current.GetCard(sample.Card.ID);
        if (saved == null)
        {
            // 已保存样本可用于校准，包括超支的案例。只有新写入正式定义时复核最新价格和牌效。
            var manager = new TcaEffectMgr(current.DataRoot);
            var budget = manager.CalculateBudget(sample.Card, totals, equal);
            var checkedEffects = manager.Evaluate(sample.Effects);
            if (checkedEffects.Score is not double score) throw new InvalidDataException("样本效果缺失或已不相容。");
            if (score > budget.Total) throw new InvalidDataException($"样本超出当前预算 {score - budget.Total:0.##} 分。");
            TcaCardProperties.Prepare(sample.Card, sample.Effects, current);
            TemplateCardStore.Save(current, sample.Card, cultivation: sample.Cultivation);
            return true;
        }
        string folder = Path.Combine(current.DataRoot, "Data", "Card");
        var source = current.GetSource("Card", saved.ID);
        if (source == null || !string.Equals(Path.GetFullPath(source.File, current.DataRoot), Path.Combine(folder, "NewCard.json"),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            !JsonNode.DeepEquals(JsonSerializer.SerializeToNode(saved, TemplateJson.Options), JsonSerializer.SerializeToNode(sample.Card, TemplateJson.Options)))
            throw new InvalidDataException($"同 ID 的卡牌定义已存在，内容或来源与所选样本不同：{saved.ID}");
        if (sample.Card.Keywords.Contains("GongFa"))
        {
            var cultivation = sample.Cultivation ?? throw new InvalidDataException("请填写功法数据。");
            var expected = TemplateCardStore.PrepareNewCultivation(sample.Card, cultivation, current);
            var existing = current.GetCultivation(saved.ID);
            if (!JsonNode.DeepEquals(JsonSerializer.SerializeToNode(existing, TemplateJson.Options),
                    JsonSerializer.SerializeToNode(expected, TemplateJson.Options)))
                throw new InvalidDataException($"同 ID 的功法数据缺失或与所选样本不同：{saved.ID}");
        }
        return false;
    }
}
