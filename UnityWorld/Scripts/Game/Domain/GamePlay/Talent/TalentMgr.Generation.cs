using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public sealed partial class TalentMgr
    {
        // 每代单独保存开榜分配量，招走一人只改变余下名册，不会修改开榜统计。
        private sealed record EraTalentPool(int Era, Dictionary<TraitDefine, int> Allocated,
            Dictionary<TraitDefine, int> BonusAllocated, List<TalentCandidate> Candidates);

        // 散修与各组织成员共抽一批，只用首榜预留后剩下的常规份额。正式出生后由实际持有者计数。
        internal string[][] DrawWorldTraits(int count, Rng rng)
        {
            var available = Stock.Where(item => item.Available > 0 && item.Trait.Cards.Count == 0)
                .ToDictionary(item => item.Trait, item => item.Available);
            var characters = personalities.Where(trait => trait.Cards.Count == 0).ToArray();
            return DrawRegular(count, TalentPoolDefineMgr.Instance.Get(PoolId), characters, available, rng)
                .Select(person => person.Select(trait => trait.ID).ToArray()).ToArray();
        }

        private static List<List<TraitDefine>> DrawRegular(int population, TalentPoolDefine settings,
            TraitDefine[] characters, Dictionary<TraitDefine, int> remaining, Rng rng)
        {
            var roster = new List<List<TraitDefine>>(population);
            var slots = new List<int>();
            for (int i = 0; i < population; i++)
            {
                roster.Add([characters[rng.Range(0, characters.Length)]]);
                int count = DrawCount(settings.CountWeights, rng);
                for (int j = 0; j < count; j++) slots.Add(i);
            }

            foreach (var trait in DrawEraPool(settings, slots.Count, remaining, rng))
            {
                // 先发稀有词条。从随机位置开始试配，实在无法安放的份额归还大池。
                int start = rng.Range(0, slots.Count);
                for (int offset = 0; offset < slots.Count; offset++)
                {
                    int index = (start + offset) % slots.Count;
                    var person = roster[slots[index]];
                    if (!person.All(other => Compatible(trait, other))) continue;
                    person.Add(trait);
                    slots[index] = slots[^1];
                    slots.RemoveAt(slots.Count - 1);
                    break;
                }
            }
            return roster;
        }

        private EraTalentPool Generate(int eraNumber, EraDefine era, TalentPoolDefine settings, Rng rng)
        {
            // 旧榜未招份额换代归还。历代加赠另计。
            var remaining = entries.ToDictionary(trait => trait,
                trait => trait.WorldCount - NpcMgr.Instance.TraitSystem.CountHeld(trait.ID, false));
            var roster = DrawRegular(settings.Population, settings, personalities, remaining, rng);
            var allocated = roster.SelectMany(person => person.Skip(1)).GroupBy(trait => trait)
                .ToDictionary(group => group.Key, group => group.Count());

            // 常规分配结束后才加赠。先固定人物种子，调整加赠份数不改变原来的名姓、命数或外貌。
            var seeds = roster.Select(_ => rng.Range(1, int.MaxValue)).ToArray();
            var regularCounts = roster.Select(person => person.Count).ToArray();
            var bonuses = AssignBonuses(era, roster, rng);
            var people = roster.Select((traits, index) =>
                new TalentCandidate(eraNumber, index + 1, seeds[index], traits.ToArray(), traits.Count - regularCounts[index])).ToList();
            return new EraTalentPool(eraNumber, allocated, bonuses, people);
        }

        private static Dictionary<TraitDefine, int> AssignBonuses(EraDefine era, List<List<TraitDefine>> roster, Rng rng)
        {
            var allocated = new Dictionary<TraitDefine, int>();
            foreach (var (id, requested) in era.BonusTraits.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                var trait = TraitDefineMgr.Instance.Get(id);
                // 在所有可接收的人中无放回抽取。包含先前加赠的冲突也照常检查，不挤走已分配的词条。
                var choices = roster.Where(person => person.All(other => Compatible(trait, other))).ToList();
                int assigned = Math.Min(requested, choices.Count);
                for (int i = 0; i < assigned; i++)
                {
                    int index = rng.Range(0, choices.Count);
                    choices[index].Add(trait);
                    choices[index] = choices[^1];
                    choices.RemoveAt(choices.Count - 1);
                }
                allocated[trait] = assigned;
                if (assigned < requested)
                    LogMgr.Instance.Warn("时代 {0} 的 {1} 仅能加赠给 {2} 人，余下 {3} 份作废。", era.DisplayName, id, assigned, requested - assigned);
            }
            return allocated;
        }

        private static List<TraitDefine> DrawEraPool(TalentPoolDefine settings, int count,
            Dictionary<TraitDefine, int> remaining, Rng rng)
        {
            var bias = remaining.Keys.ToDictionary(trait => trait, settings.WeightMultiplier);
            var colors = remaining.Keys.ToLookup(trait => (int)trait.Numbers["Rarity"]);
            int[] quotas = CalculateQuotas(settings, count, rng);
            var drawn = new List<TraitDefine>(count);
            for (int color = quotas.Length - 1; color > 0; color--)
            {
                for (int i = 0; i < quotas[color]; i++)
                {
                    // 缺货时逐级向下补足。全部耗尽则允许少拿一条。
                    for (int rank = color; rank > 0; rank--)
                    {
                        var chosen = DrawTrait(colors[rank], remaining, bias, rng);
                        if (chosen == null) continue;
                        drawn.Add(chosen);
                        remaining[chosen]--;
                        break;
                    }
                }
            }

            return drawn;
        }

        private static int DrawCount(int[] weights, Rng rng)
        {
            int roll = rng.Range(0, weights.Sum());
            for (int i = 0; i < weights.Length; i++)
            {
                roll -= weights[i];
                if (roll < 0) return i;
            }
            throw new InvalidDataException("词条数量分布无效。");
        }

        private static int[] CalculateQuotas(TalentPoolDefine settings, int count, Rng rng)
        {
            // 下标与颜色等级相同。用累计比例取整，保证各色数量恰好覆盖所有位置。
            int[] quotas = new int[6];
            quotas[5] = Math.Min(count, settings.RedCounts[rng.Range(0, settings.RedCounts.Length)]);
            int percent = 0;
            int assigned = 0;
            for (int rank = 1; rank <= settings.ColorShares.Length; rank++)
            {
                percent += settings.ColorShares[rank - 1];
                int limit = (int)((long)(count - quotas[5]) * percent / 100);
                quotas[rank] = limit - assigned;
                assigned = limit;
            }
            return quotas;
        }

        private static TraitDefine? DrawTrait(IEnumerable<TraitDefine> pool, Dictionary<TraitDefine, int> remaining,
            Dictionary<TraitDefine, double> bias, Rng rng)
        {
            double total = pool.Sum(trait => remaining[trait] * bias[trait]);
            if (total == 0) return null;
            if (!double.IsFinite(total)) throw new InvalidDataException("小池抽取总权重超出数值范围。");
            // 使用项目随机流的整数采样构造 [0,1)，保留 1.5 等小数倍率。
            double roll = rng.Range(0, int.MaxValue) / (double)int.MaxValue * total;
            double cumulative = 0;
            foreach (var trait in pool)
            {
                cumulative += remaining[trait] * bias[trait];
                if (roll < cumulative) return trait;
            }
            throw new InvalidOperationException("词条库存与抽取权重不符。");
        }

        private static bool Compatible(TraitDefine left, TraitDefine right)
        {
            if (left == right || TraitMgr.Conflicts(left, right)) return false;
            if (left.Cards.Any(id => right.Cards.Contains(id, StringComparer.OrdinalIgnoreCase))) return false;
            // 保留同向叠加，过滤同一属性一正一负、文字上互相打架的组合。
            return !left.StatModifiers.Any(a => right.StatModifiers.Any(b => a.StatId == b.StatId && a.Value * b.Value < 0));
        }
    }
}
