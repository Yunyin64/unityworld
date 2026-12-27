using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Tag;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Save;

// 只用于存档，不改变配置加载、日志和客户端使用的 JSON 规则。
internal static class SaveJson
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { Configure } },
        Converters =
        {
            new TextConverter(),
            new NumberConverter<int>(),
            new NumberConverter<long>(),
            new NumberConverter<float>(),
            new NumberConverter<double>(),
            new KeyConverter<TileId>(id => Pair(id.Q, id.R), text =>
            {
                var (q, r) = ParsePair(text);
                return new TileId(q, r);
            }),
            new KeyConverter<(int X, int Y)>(cell => Pair(cell.X, cell.Y), ParsePair),
            new KeyConverter<PlaneId>(id => id.Value.ToString(CultureInfo.InvariantCulture), text => new(ParseInt(text))),
            new KeyConverter<TraitId>(id => id.Value, text => new(text)),
            new KeyConverter<TagId>(id => id.Value, text => new(text)),
            new KeyConverter<ElementType>(element => $"{element.Kind},{element.ExtraTypeId}", ParseElement)
        }
    };

    private static void Configure(JsonTypeInfo type)
    {
        if (IsRuntimeReference(type.Type))
            throw new NotSupportedException($"需要以编号或数据记录代替 {type.Type.Name}。");
        if (type.Kind != JsonTypeInfoKind.Object) return;
        if (type.Type == typeof(SoulData))
            type.CreateObject = () => new SoulData(WorldTime.NewRandom());
        if (type.Type == typeof(Tile))
            type.CreateObject = () => new Tile(default);
        if (type.Type == typeof(Trait))
            type.CreateObject = () => new Trait(default, 0);
        for (int index = type.Properties.Count - 1; index >= 0; index--)
        {
            var item = type.Properties[index];
            var property = item.AttributeProvider as PropertyInfo;
            if (type.Type == typeof(Tile) && item.Name == nameof(Tile.LandMarkIds))
            {
                item.IsRequired = true;
                item.Set = (target, ids) =>
                {
                    if (ids == null) throw new JsonException("缺少有序地标编号。");
                    foreach (int id in (IReadOnlyList<int>)ids) ((Tile)target).AddLandMark(id);
                };
                continue;
            }
            // 只读列表也可能是投影。恢复时重建持卡对象和占格，不能触碰它们的 getter。
            if (item.Get == null || IsRuntimeReference(item.PropertyType) ||
                property is { SetMethod: null } || item.AttributeProvider is FieldInfo { IsInitOnly: true } ||
                (type.Type == typeof(Tile) && item.Name == nameof(Tile.RegionId)) ||
                (type.Type == typeof(NpcBackpackEntry) && item.Name == nameof(NpcBackpackEntry.OccupiedCells)))
            {
                type.Properties.RemoveAt(index);
                continue;
            }
            if (item.Set == null && property?.SetMethod != null)
                item.Set = property.SetValue;
            // 普通新增字段保留构造时的初值。缺失持卡或摆位整表会把已有进度误读成空背包。
            if ((type.Type == typeof(NpcCardData) && item.Name == nameof(NpcCardData.AllCardIds)) ||
                (type.Type == typeof(NpcBackpackData) && item.Name == nameof(NpcBackpackData.PlacedCards)))
                item.IsRequired = true;
        }

        if (type.Type == typeof(Trait))
        {
            var bonus = type.CreateJsonPropertyInfo(typeof(bool), nameof(Trait.IsEraBonus));
            bonus.Get = owner => ((Trait)owner).IsEraBonus;
            bonus.Set = (owner, value) => ((Trait)owner).IsEraBonus = (bool)value!;
            type.Properties.Add(bonus);
        }
        if (type.Type == typeof(NpcTraitData))
        {
            var grants = type.CreateJsonPropertyInfo(typeof(Dictionary<TraitId, List<int>>), nameof(NpcTraitData.GrantedCards));
            grants.Get = owner => ((NpcTraitData)owner).GrantedCards;
            grants.Set = (owner, value) => ((NpcTraitData)owner).GrantedCards =
                (Dictionary<TraitId, List<int>>?)value ?? throw new JsonException("缺少特质附带卡关系。");
            type.Properties.Add(grants);
        }
        if (type.Type == typeof(GongFaRewardData))
        {
            // 这些字典只有内部 getter。填入新 Data 自带的集合，不放开业务侧的写权限。
            RewardMap(type, nameof(GongFaRewardData.Candidates), data => data.Candidates);
            RewardMap(type, nameof(GongFaRewardData.Modifiers), data => data.Modifiers);
            RewardMap(type, nameof(GongFaRewardData.Selected), data => data.Selected);
            RewardMap(type, nameof(GongFaRewardData.GrantedCardIds), data => data.GrantedCardIds);
        }
        if (type.Properties.Count == 0 && typeof(IDomainDataBase).IsAssignableFrom(type.Type))
            throw new NotSupportedException($"{type.Type.Name} 没有可直接保存的成员，请由管理器显式处理。");
    }

    private static void RewardMap<T>(JsonTypeInfo type, string name, Func<GongFaRewardData, Dictionary<int, T>> get)
    {
        var member = type.CreateJsonPropertyInfo(typeof(Dictionary<int, T>), name);
        member.Get = value => get((GongFaRewardData)value);
        member.IsRequired = true;
        member.Set = (value, rows) =>
        {
            if (rows == null) throw new JsonException($"功法奖励表 {name} 不能为 null。");
            var target = get((GongFaRewardData)value);
            foreach (var (node, entry) in (Dictionary<int, T>)rows) target.Add(node, entry);
        };
        type.Properties.Add(member);
    }

    private static bool IsRuntimeReference(Type type) =>
        typeof(GameEntityBase).IsAssignableFrom(type) || typeof(DefineBase).IsAssignableFrom(type) ||
        typeof(Delegate).IsAssignableFrom(type) || type == typeof(StatBlock) || type == typeof(Rng) ||
        (type.IsArray && IsRuntimeReference(type.GetElementType()!)) ||
        (type.IsGenericType && type.GetGenericArguments().Any(IsRuntimeReference));

    // 保持原始数字文本，避免长编号先经 double 丢位数。数组和对象不能冒充一个标量。
    private static string ScalarText(ref Utf8JsonReader reader) => reader.TokenType switch
    {
        JsonTokenType.String or JsonTokenType.PropertyName => reader.GetString()!,
        JsonTokenType.Number => reader.HasValueSequence
            ? Encoding.UTF8.GetString(reader.ValueSequence.ToArray())
            : Encoding.UTF8.GetString(reader.ValueSpan),
        JsonTokenType.True => "true",
        JsonTokenType.False => "false",
        _ => throw new JsonException($"不能把 {reader.TokenType} 转成文本。")
    };

    private sealed class TextConverter : JsonConverter<string>
    {
        /// <inheritdoc/>
        public override string Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            ScalarText(ref reader);

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value);

        /// <inheritdoc/>
        public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            reader.GetString()!;

        /// <inheritdoc/>
        public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
            writer.WritePropertyName(value);
    }

    // 直接按目标类型解析。整数允许 12、"12"、12.0 和 1.2e1，不截断小数。浮点数不能溢出为无穷。
    private sealed class NumberConverter<T> : JsonConverter<T> where T : struct, INumberBase<T>
    {
        private static readonly JsonConverter<T> standard = (JsonConverter<T>)JsonSerializerOptions.Default.GetConverter(typeof(T));

        /// <inheritdoc/>
        public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            // 世界地图里有大量普通数字，直接读 UTF-8，避免逐项分配字符串。
            T value;
            bool parsed = reader.TokenType == JsonTokenType.Number && !reader.HasValueSequence
                ? T.TryParse(reader.ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                : T.TryParse(ScalarText(ref reader), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            if (parsed && T.IsFinite(value)) return value;
            throw new JsonException($"「{ScalarText(ref reader)}」不能读取为 {typeof(T).Name}。");
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            standard.Write(writer, value, options);

        /// <inheritdoc/>
        public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            standard.ReadAsPropertyName(ref reader, type, options);

        /// <inheritdoc/>
        public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            standard.WriteAsPropertyName(writer, value, options);
    }

    private static int ParseInt(string text) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value)
            ? value : throw new JsonException($"无法读取整数「{text}」。");

    private static string Pair(int x, int y) => FormattableString.Invariant($"{x},{y}");

    private static (int, int) ParsePair(string text)
    {
        int split = text.IndexOf(',');
        if (split < 0) throw new JsonException($"无法读取坐标「{text}」。");
        return (ParseInt(text[..split]), ParseInt(text[(split + 1)..]));
    }

    private static ElementType ParseElement(string text)
    {
        int split = text.IndexOf(',');
        if (split < 0 || !Enum.TryParse<BaseElementType>(text[..split], out var kind) || !Enum.IsDefined(kind))
            throw new JsonException($"无法读取元素「{text}」。");
        return new ElementType(kind, text[(split + 1)..]);
    }

    // 同一个值无论位于列表、属性还是字典键，均走同一对转换。
    private sealed class KeyConverter<T>(Func<T, string> format, Func<string, T> parse) : JsonConverter<T> where T : struct
    {
        /// <inheritdoc/>
        public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
            => parse(ScalarText(ref reader));
        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
            => writer.WriteStringValue(format(value));
        /// <inheritdoc/>
        public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
            => parse(reader.GetString()!);
        /// <inheritdoc/>
        public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
            => writer.WritePropertyName(format(value));
    }
}
