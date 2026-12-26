using UnityWorld.Game.Domain.Tag;

namespace UnityWorld.Game.Data
{
    public partial class CultivationDefineMgr
    {
        // 等属性定义齐备后检查整组，避免只发出部分属性。
        internal static string? ModifierIssue(CultivationPointDefine point)
        {
            if (!string.IsNullOrEmpty(point.RefId)) return $"请移除 RefId「{point.RefId}」，直接填写 StatModifiers。";
            if (point.StatModifiers is not { Length: > 0 }) return "StatModifiers 至少需要一条属性修正。";
            for (int i = 0; i < point.StatModifiers.Length; i++)
            {
                var item = point.StatModifiers[i];
                if (string.IsNullOrWhiteSpace(item.StatId) || StatDefineMgr.Instance.Get(item.StatId)?.Type != "Npc")
                    return $"StatModifiers 第 {i + 1} 项「{item.StatId}」不是有效的修士属性。";
                if (!Enum.IsDefined(item.Type) || !float.IsFinite(item.Value))
                    return $"StatModifiers 第 {i + 1} 项「{item.StatId}」的类型或数值无效。";
            }
            return null;
        }

        // 抽取节点用通用 Tag 匹配器查询同一份全量卡牌定义。
        internal void MatchCardRewards(IEnumerable<CardDefine> cards)
        {
            var cardTags = cards.ToDictionary(card => card.ID, card => card.Tags ?? []);
            foreach (var method in GetAll())
            {
                var points = method.Points ?? [];
                for (int i = 0; i < points.Length; i++)
                {
                    var point = points[i];
                    if (point.Type is not (CultivationPointType.CardDraw or CultivationPointType.Modifier)) continue;
                    string location = $"功法 {method.ID} 第 {i + 1} 节点（{point.Threshold} 点）";
                    if (point.Threshold < 0 || point.Threshold > method.MaxPoint)
                        throw new InvalidDataException($"{location} 的 Threshold 超出修炼范围。");
                    if (point.Type == CultivationPointType.Modifier)
                    {
                        if (ModifierIssue(point) is { } issue)
                            throw new InvalidDataException($"{location} 的 Modifier 配置有误。{issue}");
                        continue;
                    }
                    if (point.RequiredTags == null || point.RequiredTags.Count == 0 || point.RequiredTags.Any(string.IsNullOrWhiteSpace))
                        throw new InvalidDataException($"{location} 的 RequiredTags 必须包含有效标签。");

                    var matches = TagMgr.MatchTags(point.RequiredTags, cardTags, TagMatchType.Strict, 0);
                    if (matches.Count == 0)
                        throw new InvalidDataException($"{location} 匹配不到 RequiredTags [{string.Join(", ", point.RequiredTags)}]。");
                    point.MatchingCardIds = matches.Keys.Order(StringComparer.Ordinal).ToArray();
                }
            }
        }
    }
}
