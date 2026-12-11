using UnityWorld.Game.Domain.Tag;

namespace UnityWorld.Game.Data
{
    public partial class CultivationDefineMgr
    {
        // 定义全部加载后执行。每个抽取节点用通用 Tag 匹配器查询同一份全量卡牌定义。
        internal void MatchCardRewards(IEnumerable<CardDefine> cards)
        {
            var cardTags = cards.ToDictionary(card => card.ID, card => card.Tags ?? []);
            foreach (var method in GetAll())
            {
                var points = method.Points ?? [];
                for (int i = 0; i < points.Length; i++)
                {
                    var point = points[i];
                    if (point.Type != CultivationPointType.CardDraw) continue;
                    string location = $"功法 {method.ID} 第 {i + 1} 节点（{point.Threshold} 点）";
                    if (point.Threshold < 0 || point.Threshold > method.MaxPoint)
                        throw new InvalidDataException($"{location} 的 Threshold 超出修炼范围。");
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
