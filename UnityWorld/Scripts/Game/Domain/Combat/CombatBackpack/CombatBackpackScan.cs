using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain.Combat
{
    /// <summary>一批的有序有效格。Number 为从 0 起的实际行号、列号或圈号，扩圈的 0 表示功法本体。</summary>
    public readonly record struct BackpackScanBatch(BackpackScanMode Mode, int Number, IReadOnlyList<BackpackCell> Cells);

    public sealed partial class CombatBackpack
    {
        /// <summary>预览与进战共用。只按合成盘排格，order 为从 0 起的整轮格序，不受场上卡牌变化影响。</summary>
        public static IReadOnlyList<BackpackScanBatch> BuildScanBatches(NpcBackpackData layout,
            CultivationDefine main, int level, out IReadOnlyDictionary<BackpackCell, int> order)
        {
            var mode = main.ScanMode;
            var origin = layout.MainOrigin;
            var center = mode == BackpackScanMode.Outward ? layout.ToLevelDefinition(level, main).ScanCenter.Value : default;
            var batches = new List<BackpackScanBatch>();
            var indices = new Dictionary<BackpackCell, int>(layout.Cells.Count);

            int BatchNumber(BackpackCell cell)
            {
                if (mode == BackpackScanMode.TopDown) return cell.Y;
                if (mode == BackpackScanMode.LeftToRight) return cell.X;
                return cell.IsMainCard ? 0 : BackpackCoordinates.Distance(center, cell, origin);
            }

            // 从左上角沿六条边顺时针编号。只给现有格排序，空洞和整圈缺失都不占时间。
            int RingIndex(BackpackCell cell, int radius)
            {
                var (q, r) = BackpackCoordinates.ToAxial(cell, origin);
                var (cq, cr) = BackpackCoordinates.ToAxial(center, origin);
                q -= cq;
                r -= cr;
                if (r == -radius) return q;
                if (r == radius) return 3 * radius - q;
                return q > 0 ? 2 * radius + r : 5 * radius - r;
            }

            foreach (var group in layout.Cells.Values.GroupBy(BatchNumber).OrderBy(g => g.Key))
            {
                BackpackCell[] cells;
                if (mode == BackpackScanMode.Outward && group.Key > 0)
                {
                    int first = RingIndex(group.MinBy(c => (c.X + c.Y, c.X)), group.Key);
                    int perimeter = 6 * group.Key;
                    cells = group.OrderBy(c => (RingIndex(c, group.Key) - first + perimeter) % perimeter).ToArray();
                }
                else cells = group.OrderBy(c => c.X + c.Y).ThenBy(c => c.X).ToArray();
                foreach (var cell in cells) indices.Add(cell, indices.Count);
                batches.Add(new(mode, group.Key, Array.AsReadOnly(cells)));
            }
            order = indices.AsReadOnly();
            return batches.AsReadOnly();
        }

        // 扫描时钟与轮次推进；保留原有加减速和充能规则。
        /// <summary>加速按真实 Tick 延时，不叠加倍率。</summary>
        public void AddHaste(int ticks)
        {
            if (ticks > 0) { HasteTicks = checked(HasteTicks + ticks); Owner?.Scene?.MarkPresentationEffect(); }
        }

        /// <summary>减速按真实 Tick 延时，不抵消加速时长。</summary>
        public void AddSlow(int ticks)
        {
            if (ticks > 0) { SlowTicks = checked(SlowTicks + ticks); Owner?.Scene?.MarkPresentationEffect(); }
        }

        /// <summary>使背包停止自然推进，重复眩晕取较长的剩余时长。</summary>
        public void AddStun(int ticks)
        {
            if (ticks <= StunTicks) return;
            StunTicks = ticks;
            Owner?.Scene?.MarkPresentationEffect();
        }

        /// <summary>充能增加正常速度折算的进度，不应用速度倍率或消耗持续时间。</summary>
        public void Charge(double baselineTicks)
        {
            if (!double.IsFinite(baselineTicks)) throw new ArgumentOutOfRangeException(nameof(baselineTicks));
            if (baselineTicks > 0) { _scanProgress += (decimal)baselineTicks; Owner?.Scene?.MarkPresentationEffect(); }
        }

        /// <summary>真实 Tick 开始时调用一次；随后新加的速度效果从下个自然 Tick 生效。</summary>
        public void AdvanceNaturalTick()
        {
            if (StunTicks > 0) StunTicks--;
            else _scanProgress += (HasteTicks > 0 ? 2m : 1m) * (SlowTicks > 0 ? 0.5m : 1m);
            if (HasteTicks > 0) HasteTicks--;
            if (SlowTicks > 0) SlowTicks--;
        }

        /// <summary>消费一批进度，保留充能和自然推进的所有余量。</summary>
        public bool TryTakeRow(int ticksPerRow = 10)
        {
            if (ticksPerRow < 1) throw new ArgumentOutOfRangeException(nameof(ticksPerRow));
            if (_scanProgress < ticksPerRow) return false;
            _scanProgress -= ticksPerRow;
            return true;
        }

        /// <summary>单步推进并尝试消费一批。实际场景独立推进时钟，再逐批消费。</summary>
        public bool AdvanceTick(int ticksPerRow = 10)
        {
            if (ticksPerRow < 1) throw new ArgumentOutOfRangeException(nameof(ticksPerRow));
            AdvanceNaturalTick();
            return TryTakeRow(ticksPerRow);
        }

        /// <summary>完成一批后调用，返回是否完成了本方一轮。</summary>
        public bool FinishRow()
        {
            if (++BatchIndex < BatchCount) return false;
            BatchIndex = 0;
            Round++;
            ScannedIndex = -1;
            return true;
        }
    }
}
