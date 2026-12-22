using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.Templates;

internal static partial class TcaCardAutofill
{
    private static readonly Regex SpecifiedName = new(
        """^(?:《(?<name>[^》]+)》|「(?<name>[^」]+)」|“(?<name>[^”]+)”|"(?<name>[^"]+)")$|(?:起名[叫为]|命名为|卡名[叫为是]|名叫)\s*(?:《(?<name>[^》]+)》|「(?<name>[^」]+)」|“(?<name>[^”]+)”|"(?<name>[^"]+)"|(?<name>[^，,。！？!?；;]+))""",
        RegexOptions.CultureInvariant);

    internal static (CardDefine Card, CultivationDefine? Cultivation) Prepare(string reply, string intent,
        TcaTemplate effects, CardDefine draft, CultivationDefine? cultivation, TemplateCatalog catalog,
        bool draftChanged = false, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (draftChanged) throw new InvalidDataException("草稿已变化，请对当前组合重新发送。");
        try
        {
            using var document = JsonDocument.Parse(reply);
            return Prepare(document.RootElement, intent, effects, draft, cultivation, catalog);
        }
        catch (JsonException)
        {
            throw new InvalidDataException("AI 回复的填表内容无法解析为 JSON。");
        }
    }

    private static (CardDefine Card, CultivationDefine? Cultivation) Prepare(JsonElement reply, string intent,
        TcaTemplate effects, CardDefine draft, CultivationDefine? cultivation, TemplateCatalog catalog)
    {
        if (reply.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("AI 回复需要一个填表对象。");

        // 模型只填写属性白名单。ID、效果正文及其它卡牌数据沿用当前草稿。
        var card = TemplateJson.Clone(draft);
        string suggestedName = ReadField(reply, nameof(card.DisplayName), JsonValueKind.String).GetString()!.Trim();
        if (string.IsNullOrWhiteSpace(suggestedName))
            throw new InvalidDataException("AI 回复缺少卡名 DisplayName。");
        string writtenName = SpecifiedName.Match(intent).Groups["name"].Value.Trim();
        // 模型可能把功法名末尾的「决」改作「诀」。整句仅差这个字时以用户输入为准。
        if (writtenName.Length == 0 && intent.Replace('诀', '决') == suggestedName.Replace('诀', '决'))
            writtenName = intent;
        card.DisplayName = writtenName.Length > 0 ? writtenName : suggestedName;
        if (card.DisplayName.IndexOfAny(['\r', '\n']) >= 0)
            throw new InvalidDataException("卡名 DisplayName 需要填在一行内。");
        card.SizeShape = ReadField(reply, nameof(card.SizeShape), JsonValueKind.String).GetString()!;
        card.Rarity = ReadInt(reply, nameof(card.Rarity), 0, 3);
        card.ManaCost = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var cost in ReadField(reply, nameof(card.ManaCost), JsonValueKind.Object).EnumerateObject())
        {
            if (!ElementType.IsKnownCostKey(cost.Name, catalog.HasExtraElement))
                throw new InvalidDataException("AI 回复的 ManaCost 使用了未注册的灵元。");
            if (cost.Value.ValueKind != JsonValueKind.Number || !cost.Value.TryGetInt32(out int count) || count <= 0)
                throw new InvalidDataException("AI 回复的 ManaCost 数量须为正整数。");
            if (!card.ManaCost.TryAdd(cost.Name, count))
                throw new InvalidDataException("AI 回复的 ManaCost 含重复灵元。");
        }
        card.Keywords = [];
        foreach (var value in ReadField(reply, nameof(card.Keywords), JsonValueKind.Array).EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } id ||
                catalog.GetKeyword(id) == null)
                throw new InvalidDataException("AI 回复的 Keywords 使用了未注册的关键词。");
            if (!card.Keywords.Contains(id)) card.Keywords.Add(id);
        }

        TcaCardProperties.Prepare(card, effects, catalog);

        var data = ReadField(reply, "Cultivation");
        if (!card.Keywords.Contains("GongFa"))
        {
            if (data.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("普通卡的 Cultivation 字段应为 null。");
            return (card, null);
        }
        if (data.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("功法卡需要填写 Cultivation 配套数据。");

        // 保留手动填写的奖励节点。布局由现有制卡逻辑根据新卡形生成。
        var method = cultivation == null ? new CultivationDefine() : TemplateJson.Clone(cultivation);
        method.PathType = ReadField(data, nameof(method.PathType), JsonValueKind.String).GetString() switch
        {
            nameof(PracticePath.Ling) => PracticePath.Ling,
            nameof(PracticePath.Wu) => PracticePath.Wu,
            nameof(PracticePath.Hun) => PracticePath.Hun,
            _ => throw new InvalidDataException("功法道途 PathType 需要填写 Ling、Wu 或 Hun。")
        };
        method.RealmLevel = ReadInt(data, nameof(method.RealmLevel), 0, int.MaxValue);
        method.MaxPoint = ReadInt(data, nameof(method.MaxPoint), 1, int.MaxValue);
        if (!ReadField(data, nameof(method.Completeness), JsonValueKind.Number).TryGetDouble(out double completeness) ||
            !double.IsFinite(completeness) || completeness is < 0 or > 1)
            throw new InvalidDataException("功法完整度 Completeness 必须在 0 到 1 之间。");
        method.Completeness = (float)completeness;
        method.BackpackWidth = ReadInt(data, nameof(method.BackpackWidth), 1, 100);
        method.BackpackHeight = ReadInt(data, nameof(method.BackpackHeight), 1, 100);
        var mode = ReadField(data, "ScanMode", JsonValueKind.String).GetString();
        if (!Enum.TryParse<BackpackScanMode>(mode, out var scan) || Enum.GetName(scan) != mode)
            throw new InvalidDataException("功法 ScanMode 需要填写 TopDown、LeftToRight 或 Outward。");
        method.ScanMode = scan;
        var center = ReadField(data, "ScanCenter");
        if (center.ValueKind != JsonValueKind.Null && (scan != BackpackScanMode.Outward || center.ValueKind != JsonValueKind.Object))
            throw new InvalidDataException("ScanCenter 仅在扩圈时填写一个本体格，其余扫法请填 null。");
        // 只接收一级圆心。其余等级、本体与奖励不允许由回包覆盖。
        var level = method.BackpackLevels.FirstOrDefault(l => l.Level == 1);
        if (level == null) method.BackpackLevels.Add(level = new BackpackLevelDefine());
        level.ScanCenter = center.ValueKind == JsonValueKind.Null ? null : new BackpackCell(
            ReadInt(center, "X", 0, method.BackpackWidth - 1), ReadInt(center, "Y", 0, method.BackpackHeight - 1));
        return (card, TemplateCardStore.PrepareNewCultivation(card, method, catalog));
    }

    private static JsonElement ReadField(JsonElement data, string name, JsonValueKind? kind = null)
    {
        if (data.TryGetProperty(name, out var field) && (kind == null || field.ValueKind == kind) &&
            data.EnumerateObject().Count(property => property.NameEquals(name)) == 1) return field;
        throw new InvalidDataException($"AI 回复的 {name} 缺失、重复或类型不正确。");
    }

    private static int ReadInt(JsonElement data, string name, int min, int max)
    {
        if (ReadField(data, name, JsonValueKind.Number).TryGetInt32(out int value) && value >= min && value <= max)
            return value;
        throw new InvalidDataException($"AI 回复的 {name} 需要填 {min} 到 {max} 之间的整数。");
    }
}
