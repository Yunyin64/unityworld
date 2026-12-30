using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    public partial class StageNpc
    {
        /// <summary>按元素叠加指定轮数的亲和增减</summary>
        internal void ChangeStageAffinity(string element, int delta, int rounds)
        {
            if (element is not ("Jin" or "Mu" or "Shui" or "Huo" or "Tu") || delta == 0 || rounds < 0) return;
            var sign = delta > 0 ? "Up" : "Down";
            AddRoundModifier($"Affinity_{element}_{sign}", (int)Math.Min(int.MaxValue, Math.Abs((long)delta)), rounds);
        }

        internal const string ManaExhaustionWoundId = "card_wound_mana_exhaustion";

        /// <summary>开场及本方每轮开始时进行基础补灵。</summary>
        public void DoManaDraw(bool noCheck = false)
        {
            if (!IsActive) return;
            Scene.TriggerEvent("OnBaseManaDraw", new APIContext { Caster = this, Scene = Scene });
            // 轮首回复可能已经跨过光环阈值。确定计划量后，本次支付不再改写它。
            Scene.RefreshAuras();
            DrawMana((int)GetStat("ManaDrawCost"), true);
        }

        /// <summary>只按实际落入空格的数量支付 MP；每个灵元是一个有位置的实体。</summary>
        public void DrawMana(int planned) => DrawMana(planned, false);

        // 仅基础补灵产生耗尽伤口，以抽取前的空格和余额计算本次缺口。
        private void DrawMana(int planned, bool basicDraw)
        {
            if (!IsActive) return;
            var empty = Backpack.EmptyCells();
            int due = Math.Min(Math.Max(0, planned), empty.Count);
            int available = Math.Max(0, Mp);
            int actual = Math.Min(due, available);
            bool exhausted = basicDraw && due > available;
            int emptyCount = empty.Count;
            if (actual > 0)
            {
                actual = PlaceManaInEmptyCells(empty, actual, ElementType.None);
                ChangeMP(-actual);
                if (actual > 0) Scene.RecordManaDraw(this, actual);
            }
            if (exhausted) AddWound(ManaExhaustionWoundId);
            Log($"补灵 计划={planned} 空格={emptyCount} 应补={due} 支付前MP={available} 实际={actual} MP成本={actual} 剩余MP={Mp} 耗尽伤口={exhausted}");
            if (actual > 0) Scene.TriggerEvent("OnManaDraw", new APIContext { Caster = this, Scene = Scene });
        }

        /// <summary>直接生成灵元，None 按自身亲和逐枚取色。按接收者派发一次成功生成事件，返回实际落格数。</summary>
        public int GenerateMana(ElementType element, int amount, StageCard? sourceCard = null)
        {
            if (!IsActive || Scene == null || amount <= 0 || (!element.IsBasic && !element.Equals(ElementType.None)))
                return 0;

            return GenerateMana(Backpack.EmptyCells(), element, amount, sourceCard);
        }

        // 每个接收者在落格前选一次颜色。枚举五行而非已有灵元，缺色才能以 0 枚参与比较。
        internal int GenerateManaByCount(bool least, int amount, StageCard? sourceCard)
        {
            var empty = Backpack.EmptyCells();
            if (empty.Count == 0) return 0;
            var groups = ElementType.GeneratingCycle.GroupBy(GetManaCount).OrderBy(group => group.Key);
            var tied = (least ? groups.First() : groups.Last()).ToArray();
            var element = tied.Length == 1 ? tied[0] : tied[Scene.Soul.Random(0, tied.Length)];
            return GenerateMana(empty, element, amount, sourceCard);
        }

        private int GenerateMana(List<BackpackCell> empty, ElementType element, int amount, StageCard? sourceCard)
        {
            int actual = Math.Min(amount, empty.Count);
            var placements = new List<string>(actual);
            if (actual > 0) actual = PlaceManaInEmptyCells(empty, actual, element, placements);
            Log($"生成灵元 请求={amount} 实际={actual} 格={string.Join(",", placements)}");
            if (actual > 0)
            {
                long total = Flags.AddLong(GeneratedManaCountFlag, actual);
                // 主语是实际收到灵元的修士。累计数也随事件留存，同一发动链内等量的两批生成仍能分别响应。
                var generated = new APIContext { Caster = this, SourceCard = sourceCard, Scene = Scene };
                generated.Set("GeneratedCount", actual);
                generated.Set("GeneratedTotal", total);
                Scene.TriggerEvent("OnManaGenerated", generated);
            }
            return actual;
        }

        // 抽灵和直接生成共用落格规则。每枚先选格再取色，保持原抽灵的随机调用顺序。
        private int PlaceManaInEmptyCells(List<BackpackCell> empty, int count, ElementType element, List<string>? placements = null)
        {
            bool random = element.Kind == BaseElementType.None;
            var affinity = random ? GetAffinity() : default;
            (ElementType Element, int Weight)[] weights = random ?
            [
                (ElementType.Jin, Math.Max(0, affinity.Jin)),
                (ElementType.Mu, Math.Max(0, affinity.Mu)),
                (ElementType.Shui, Math.Max(0, affinity.Shui)),
                (ElementType.Huo, Math.Max(0, affinity.Huo)),
                (ElementType.Tu, Math.Max(0, affinity.Tu))
            ] : [];
            var total = weights.Sum(w => w.Weight);
            int placed = 0;
            for (int i = 0; i < count; i++)
            {
                var index = Scene.Soul.Random(0, empty.Count);
                var cell = empty[index];
                empty.RemoveAt(index);
                var chosen = element;
                if (total > 0)
                {
                    var roll = Scene.Soul.Random(0, total);
                    foreach (var item in weights)
                    {
                        roll -= item.Weight;
                        if (roll < 0) { chosen = item.Element; break; }
                    }
                }
                else if (random) chosen = weights[Scene.Soul.Random(0, weights.Length)].Element;
                if (!Backpack.PlaceMana(cell, chosen)) continue;
                placed++;
                placements?.Add($"({cell.X + 1},{cell.Y + 1}):{chosen}");
            }
            return placed;
        }

        // 字典支付签名保留并拒绝；Convert/ReduceMana API直接操作背包格实体。
        /// <summary>统计盘面上尚未分配的指定元素灵元</summary>
        public int GetManaCount(ElementType element) => Backpack?.Mana.Values.Count(e => e.Equals(element)) ?? 0;
        /// <summary>列出盘面上未分配的灵元元素种类</summary>
        public IEnumerable<ElementType> GetUnassignedElements() => Backpack.Mana.Values.Distinct().ToArray();

        /// <summary>直接回复 MP，结算回复量修正后返回实际回复点数。</summary>
        public int RecoverMP(int amount)
        {
            if (amount > 0 && Mp < GetMpMax())
            {
                var ctx = new APIContext { Caster = this, Scene = Scene, NpcTargets = [this] };
                amount = ModifyAmount("MpRecovery", amount, ctx);
            }

            return RestoreMP(amount);
        }

        /// <summary>按给定点数增加 MP，受缺失量限制。灵元回收通过此入口按固定比例结算。</summary>
        internal int RestoreMP(int amount)
        {
            int final = Math.Min(Math.Max(0, amount), Math.Max(0, GetMpMax() - Mp));
            Log($"回复{final}MP ");
            if (final > 0) ChangeMP(final);
            return final;
        }
        /// <summary>从当前蓝条扣除至多指定量并返回实扣值</summary>
        public int ReduceMP(int amount)
        {
            int final = Math.Min(Math.Max(0, amount), Math.Max(0, Mp));
            Log($"消耗{final}MP ");
            if (final > 0) ChangeMP(-final);
            return final;
        }
        /// <summary>调整蓝条并派发蓝条变化事件</summary>
        private void ChangeMP(int amount)
        {
            SetMP(Mp + amount);
            if (amount != 0) Scene?.MarkPresentationEffect();
            var ctx = new APIContext { Caster = this, Scene = Scene };
            ctx.Set("Before", Mp - amount);
            ctx.Set("After", Mp);
            ctx.Set("Delta", amount);
            Scene.TriggerEvent("OnMPChanged", ctx);
        }

        /// <summary>随机选取一种基础五行增益或减益编号</summary>
        public string RandomBaseElementBuff(bool isDebuff = false)
        {
            return ElementType.RandomBaseElementBuff(Scene.Soul,isDebuff);
        }
}
}
