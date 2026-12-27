using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests
{
    /// <summary>真实时间、保留余量、充能多行与调度边界的确定性回归。</summary>
    public static class BackpackTimingTests
    {
        private static int _assertions;
        private static void Check(bool value, string message)
        {
            _assertions++;
            if (!value) throw new InvalidOperationException("背包时间断言失败：" + message);
        }

        private static Npc NewNpc(BackpackScanMode mode = BackpackScanMode.TopDown, int width = 6, int height = 5,
            BackpackCell mainCell = default)
        {
            var npc = BackpackModelTests.CreateNpc(width, height, mode: mode, mainCell: mainCell);
            npc.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "timing-test"));
            return npc;
        }

        private static CombatStage Scene(Npc a, Npc b)
        {
            var scene = new CombatStage();
            scene.Init(6001, [(a, CombatTeam.TeamA), (b, CombatTeam.TeamB)], 1000);
            scene.PreStart(); scene.Start();
            return scene;
        }

        private static void Light(StageNpc npc, StageCard card)
        {
            foreach (var cost in card.GetManaCost())
            for (int i = 0; i < cost.Value; i++)
            {
                // 时钟用例只需预充卡牌，源格专供后续真实扫描。
                Check(card.TryChargeMana(cost.Key.Equals(ElementType.None) ? ElementType.Jin : cost.Key), "点亮布置成功");
            }
        }

        /// <summary>覆盖设计矩阵 T1-T4 及多行压力场景。</summary>
        public static void Run()
        {
            _assertions = 0;
            ScanFixtures();
            LastCellAndMovement();
            IndependentBatches();
            ExactClock();
            StageSequence();
            DustRevisit();
            MultipleRows();
            EffectBoundary();
            SimultaneousRoundEnd();
            EquippedForms();
            DefeatStopsCharge();
            Console.WriteLine($"BACKPACK_TIMING_TESTS_OK assertions={_assertions}");
        }

        // 手写格序独立于核心算法，逐批对照预览和战斗共用的结果。
        private static void ScanFixtures()
        {
            ShapeDefineMgr.Instance.AddDefine(new() { Type = ShapeType.Card, ID = "scan-single", Cells = [new(0, 0)] }, nameof(BackpackTimingTests));
            ShapeDefineMgr.Instance.AddDefine(new() { Type = ShapeType.Card, ID = "scan-bar", Cells = [new(-1, 0), new(0, 0), new(1, 0)] }, nameof(BackpackTimingTests));
            ShapeDefineMgr.Instance.AddDefine(new()
            {
                Type = ShapeType.Card, ID = "scan-seven",
                Cells = [new(0, -1), new(1, -1), new(-1, 0), new(0, 0), new(1, 0), new(-1, 1), new(0, 1)]
            }, nameof(BackpackTimingTests));

            // 本体相对形状、主包固定格、期望扫描格序分别给出，均不读取正式功法或 NPC 模板。
            static (NpcBackpackData Layout, CultivationDefine Main) Board(string shape, BackpackPosition anchor,
                BackpackLevelDefine level, bool expandUp = false)
            {
                var gongFa = BackpackModelTests.RegisterGongFa(expandUp ? PracticePath.Hun : PracticePath.None, shape, level);
                gongFa.ScanMode = BackpackScanMode.Outward;
                var main = gongFa.GetBackpackDefinition(1);
                var layout = new NpcBackpackData { Path = gongFa.PathType };
                Check(BackpackCoordinates.GetCells(anchor, CardDefineMgr.Instance.Get(gongFa.ID).GetShape())
                    .ToHashSet().SetEquals(main.MainCardCells), $"{shape} 与固定格一致");
                if (expandUp)
                {
                    var item = NpcSystemBackpack.JoinVitalItem(main, default, new(3, 0), [new(0, 0)], [new(1, 0)])
                        ?? throw new InvalidOperationException("向上扩包样本未接入原主包");
                    NpcSystemBackpack.ComposeSpace(layout, main, [item]);
                    Check(layout.ToLevelDefinition(main: gongFa).ScanCenter == new BackpackCell(2, 3), "上扩后圆心随原点平移");
                }
                else NpcSystemBackpack.ComposeSpace(layout, main, []);
                return (layout, gongFa);
            }

            static void CheckBatches((NpcBackpackData Layout, CultivationDefine Main) board, BackpackScanMode mode,
                string name, BackpackCell[][] batches)
            {
                var (layout, main) = board;
                main.ScanMode = mode;
                var actual = StageBackpack.BuildScanBatches(layout, main, 1, out var order);
                var cells = actual.SelectMany(batch => batch.Cells).ToArray();
                Check(actual.Count == batches.Length && cells.Length == layout.Cells.Count &&
                    layout.ValidCells.ToHashSet().SetEquals(cells) && cells.Select(c => order[c]).SequenceEqual(Enumerable.Range(0, cells.Length)),
                    $"{name} 批数正确，有效格唯一且序位可反查");
                for (int i = 0; i < batches.Length; i++)
                {
                    var batch = actual[i];
                    Check(batch.Mode == mode && batch.Cells[0] == batches[i][0] &&
                        batch.Cells.SequenceEqual(batches[i]), $"{name} 第 {i + 1} 批顺序 {string.Join(" ", batch.Cells)}");
                }
            }

            // scan-modes.svg，每行数组对应一批，坐标从 (0,0) 起。
            var square = new BackpackLevelDefine { Width = 5, Height = 5, MainCardCells = [new(2, 2)] };
            var single = Board("scan-single", new(3, 3), square);
            CheckBatches(single, BackpackScanMode.TopDown, "逐行", [
                [new(0, 0), new(1, 0), new(2, 0), new(3, 0), new(4, 0)],
                [new(0, 1), new(1, 1), new(2, 1), new(3, 1), new(4, 1)],
                [new(0, 2), new(1, 2), new(2, 2), new(3, 2), new(4, 2)],
                [new(0, 3), new(1, 3), new(2, 3), new(3, 3), new(4, 3)],
                [new(0, 4), new(1, 4), new(2, 4), new(3, 4), new(4, 4)]]);
            CheckBatches(single, BackpackScanMode.LeftToRight, "逐列", [
                [new(0, 0), new(0, 1), new(0, 2), new(0, 3), new(0, 4)],
                [new(1, 0), new(1, 1), new(1, 2), new(1, 3), new(1, 4)],
                [new(2, 0), new(2, 1), new(2, 2), new(2, 3), new(2, 4)],
                [new(3, 0), new(3, 1), new(3, 2), new(3, 3), new(3, 4)],
                [new(4, 0), new(4, 1), new(4, 2), new(4, 3), new(4, 4)]]);

            // 三张主功法的圆心均为 (2,2)，第二、三圈完全相同。
            BackpackCell[] second = [new(0, 1), new(1, 0), new(2, 0), new(3, 0), new(3, 1), new(4, 2),
                new(3, 3), new(3, 4), new(2, 4), new(1, 4), new(0, 3), new(0, 2)];
            BackpackCell[] third = [new(0, 0), new(4, 0), new(4, 1), new(4, 3), new(4, 4), new(0, 4)];
            CheckBatches(single, BackpackScanMode.Outward, "单格扩圈", [[new(2, 2)],
                [new(1, 1), new(2, 1), new(3, 2), new(2, 3), new(1, 3), new(1, 2)], second, third]);
            var bar = Board("scan-bar", new(3, 3), new() { Width = 5, Height = 5,
                MainCardCells = [new(1, 2), new(2, 2), new(3, 2)], ScanCenter = new(2, 2) });
            CheckBatches(bar, BackpackScanMode.Outward, "横三格扩圈", [[new(1, 2), new(2, 2), new(3, 2)],
                [new(1, 1), new(2, 1), new(2, 3), new(1, 3)], second, third]);
            var seven = Board("scan-seven", new(3, 3), new() { Width = 5, Height = 5,
                MainCardCells = [new(1, 1), new(2, 1), new(1, 2), new(2, 2), new(3, 2), new(1, 3), new(2, 3)],
                ScanCenter = new(2, 2) });
            CheckBatches(seven, BackpackScanMode.Outward, "七格跳圈", [
                [new(1, 1), new(1, 2), new(2, 1), new(1, 3), new(2, 2), new(2, 3), new(3, 2)], second, third]);
            Check(StageBackpack.BuildScanBatches(seven.Layout, seven.Main, 1, out _)[1].Number == 2,
                "第二批保留实际圈号 2，空的第一圈没有时间或额度");
            var only = Board("scan-bar", new(2, 1), new() { Width = 3, Height = 1,
                MainCardCells = [new(0, 0), new(1, 0), new(2, 0)], ScanCenter = new(1, 0) });
            CheckBatches(only, BackpackScanMode.Outward, "仅有功法", [[new(0, 0), new(1, 0), new(2, 0)]]);

            foreach (bool blade in new[] { false, true })
            {
                var method = BackpackModelTests.RegisterGongFa(PracticePath.None, "scan-single", square);
                var shape = ShapeDefineMgr.Instance.Get(method.BackpackShape);
                shape.Cells = (from x in Enumerable.Range(-2, 5) from y in Enumerable.Range(-2, 5)
                               where Math.Abs(x + y) <= 2 select new BackpackCell(x, y)).ToList();
                shape.Cells.AddRange(blade ? new BackpackCell[] { new(-5, 0), new(-4, 0), new(-3, 0), new(3, 0), new(4, 0), new(5, 0) }
                    : [new(-3, 0), new(-3, 3), new(0, 3), new(3, 0), new(3, -3), new(0, -3)]);
                var layout = new NpcBackpackData();
                NpcSystemBackpack.ComposeSpace(layout, method.GetBackpackDefinition(1), []);
                foreach (var mode in new[] { BackpackScanMode.TopDown, BackpackScanMode.LeftToRight, BackpackScanMode.Outward })
                {
                    method.ScanMode = mode;
                    var batches = StageBackpack.BuildScanBatches(layout, method, 1, out var order);
                    var sequence = batches.SelectMany(b => b.Cells).ToList();
                    Check(order.Count == 25 && layout.ValidCells.ToHashSet().SetEquals(sequence) &&
                        sequence.Select(c => order[c]).SequenceEqual(Enumerable.Range(0, 25)), "异形盘逐格唯一，末格可追溯");
                    if (mode == BackpackScanMode.Outward)
                        Check(batches.Select(b => b.Cells.Count).SequenceEqual(blade ? [1, 6, 12, 2, 2, 2] : [1, 6, 12, 6]),
                            "双锋剑和六瓣莲扩圈");
                    else
                    {
                        bool rows = mode == BackpackScanMode.TopDown;
                        Check(batches.Count == (blade ? rows ? 5 : 11 : 7) &&
                            sequence.SequenceEqual(layout.ValidCells.OrderBy(c => rows ? c.Y : c.X).ThenBy(c => rows ? c.X : c.Y)),
                            "异形盘按实际行列顺序扫描");
                    }
                }
            }
            var rectangle = Board("scan-single", new(2, 2), new() { Width = 6, Height = 4, MainCardCells = [new(1, 1)] });
            CheckBatches(rectangle, BackpackScanMode.TopDown, "非方盘逐行", [
                [new(0, 0), new(1, 0), new(2, 0), new(3, 0), new(4, 0), new(5, 0)],
                [new(0, 1), new(1, 1), new(2, 1), new(3, 1), new(4, 1), new(5, 1)],
                [new(0, 2), new(1, 2), new(2, 2), new(3, 2), new(4, 2), new(5, 2)],
                [new(0, 3), new(1, 3), new(2, 3), new(3, 3), new(4, 3), new(5, 3)]]);
            CheckBatches(rectangle, BackpackScanMode.LeftToRight, "非方盘逐列", [
                [new(0, 0), new(0, 1), new(0, 2), new(0, 3)], [new(1, 0), new(1, 1), new(1, 2), new(1, 3)],
                [new(2, 0), new(2, 1), new(2, 2), new(2, 3)], [new(3, 0), new(3, 1), new(3, 2), new(3, 3)],
                [new(4, 0), new(4, 1), new(4, 2), new(4, 3)], [new(5, 0), new(5, 1), new(5, 2), new(5, 3)]]);

            var top = Board("scan-single", new(3, 3), square, expandUp: true);
            var expanded = top.Layout;
            Check(expanded.MainOrigin == new BackpackCell(0, 1) && expanded.MainCardCells.Single() == new BackpackCell(2, 3)
                && BackpackCoordinates.Neighbor(expanded.MainCardCells.Single(), 4, expanded.MainOrigin) == new BackpackCell(1, 2)
                && expanded.Cells[(2, 0)].IsVitalCard && expanded.Cells[(3, 0)].IsExpansionCell, "向上扩一行，主包原点和圆心同移");
            CheckBatches(top, BackpackScanMode.Outward, "上扩一行后扩圈", [
                [new(2, 3)],
                [new(1, 2), new(2, 2), new(3, 3), new(2, 4), new(1, 4), new(1, 3)],
                [new(0, 2), new(1, 1), new(2, 1), new(3, 1), new(3, 2), new(4, 3),
                    new(3, 4), new(3, 5), new(2, 5), new(1, 5), new(0, 4), new(0, 3)],
                [new(0, 1), new(2, 0), new(3, 0), new(4, 1), new(4, 2), new(4, 4), new(4, 5), new(0, 5)]]);
        }

        private static void LastCellAndMovement()
        {
            foreach (var mode in Enum.GetValues<BackpackScanMode>())
            {
                var npc = NewNpc(mode, 5, 5, new(2, 2));
                var pair = BackpackModelTests.Place(npc, "bp_soul_reserve_pair", 0, 2);
                var pack = StageNpc.CreateStageNpc(npc).Backpack;
                bool outward = mode == BackpackScanMode.Outward;
                Check(pack.GetCardCells(pair.Id).SequenceEqual([new BackpackCell(0, 2), new(1, 2)]) &&
                    pack.IsCardCompleteAt(pair.Id, new(0, 2)) == outward &&
                    pack.IsCardCompleteAt(pair.Id, new(1, 2)) != outward, $"{mode} 同一横牌按格序决定末格");
            }

            var ring = NewNpc(BackpackScanMode.Outward, 5, 5, new(2, 2));
            var across = BackpackModelTests.Place(ring, "bp_soul_reserve_pair", 1, 1, BackpackRotation.Clockwise120);
            var columns = NewNpc(BackpackScanMode.LeftToRight, 5, 5, new(2, 2));
            var moving = BackpackModelTests.Place(columns, "bp_soul_reserve_pair", 2, 0);
            var source = BackpackModelTests.Place(columns, "bp_focus", 2, 1);
            var reserve = columns.GainCard("bp_soul_reserve_pair");
            columns.AssignToReserve(reserve.Id);
            var inserted = columns.GainCard("bp_soul_reserve_pair");
            var scene = Scene(ring, columns);
            try
            {
                var a = scene.GetCombatants()[ring.Id];
                a.Backpack.ManaDustEnabled = true;
                var b = scene.GetCombatants()[columns.Id];
                var card = a.GetField().Single(c => c.Id == across.Id);
                Check(!a.Backpack.IsCardCompleteAt(across.Id, new(1, 1)) &&
                    a.Backpack.IsCardCompleteAt(across.Id, new(1, 2)), "同圈相邻两格分居批首和批尾");
                card.TryChargeMana(ElementType.Jin);
                a.Backpack.PlaceMana(new(2, 1), ElementType.Jin);
                a.Backpack.Charge(19);
                b.Backpack.Charge(9);
                scene.Tick();
                Check(card.UseCount == 1 && a.Backpack.HasManaDust(new(2, 1)), "跨起点的牌等到批尾，可用批中吸到的灵元");

                var bag = b.Backpack;
                var batches = bag.ScanBatches;
                var active = b.GetField().Single(c => c.Id == moving.Id);
                Check(b.SlideStageCard(active, StageCardSlideType.Left) && !bag.IsCardCompleteAt(moving.Id, new(1, 0)),
                    "左滑后一格已扫，另一格未扫，本轮不补发");
                Check(b.SlideStageCard(active, StageCardSlideType.Right) && bag.IsCardCompleteAt(moving.Id, new(4, 0)),
                    "再滑到全未扫的列可在新末格发动");
                Check(b.TryDeploy(b.GetReserve().Single(), StageCardSlideType.Left, b.GetField().Single(c => c.Id == source.Id)) &&
                    bag.CardAt(new(1, 1)) == reserve.Id && !bag.IsCardCompleteAt(reserve.Id, new(1, 1)), "部署跨过已扫列");
                bag.Insert(inserted, false);
                Check(bag.CardAt(new(1, 0)) == inserted.Id && !bag.IsCardCompleteAt(inserted.Id, new(1, 0)), "临时插入也检查越线");
                bag.RemoveCard(inserted.Id);
                Check(!bag.IsCardCompleteAt(inserted.Id, new(1, 0)) && ReferenceEquals(batches, bag.ScanBatches),
                    "移除清掉末格，滑移、部署和插入均未重排格序");
                bag.Charge(40);
                scene.Tick();
                Check(bag.Round == 2 && bag.IsCardCompleteAt(reserve.Id, new(1, 1)), "新轮清除越线标记");
            }
            finally { scene.Cleanup(); }
        }

        private static void IndependentBatches()
        {
            var a = NewNpc(BackpackScanMode.Outward, 5, 5, new(2, 2));
            var b = NewNpc(BackpackScanMode.LeftToRight, 5, 5, new(2, 2));
            foreach (var owner in new[] { a, b })
            {
                BackpackModelTests.Place(owner, "bp_attack", 1, 2);
                BackpackModelTests.Place(owner, "bp_attack", 2, 1);
            }
            var scene = Scene(a, b);
            var events = new List<(int Tick, int Id, int Round, string Name)>();
            var listener = new DelegateEventListener((name, _, payload) =>
            {
                var owner = ((APIContext)payload).Caster;
                events.Add((scene.CurrentTick, owner.Id, owner.Backpack.Round, name));
            });
            string[] watched = ["OnRoundEnd", "OnRoundStart", "OnBaseManaDraw"];
            foreach (var name in watched) EventMgr.Instance.RegisterEvent("scan-round", name, ScopeKey.Global, listener);
            try
            {
                var outward = scene.GetCombatants()[a.Id];
                var vertical = scene.GetCombatants()[b.Id];
                var rings = outward.Backpack;
                var columns = vertical.Backpack;
                foreach (var owner in new[] { outward, vertical })
                    foreach (var card in owner.GetField().Where(c => c.DefineId == "bp_attack")) Light(owner, card);
                for (int i = 0; i < 9; i++) scene.Tick();
                Check(rings.BatchIndex == 0 && rings.ScanProgress == 9 && rings.ScannedIndex == -1, "9 点未扫");
                scene.Tick();
                Check(rings.BatchIndex == 1 && rings.ScannedIndex == 0 && columns.ScannedIndex == 4,
                    "10 点各扫一批，被动功法独占首批");
                while (scene.CurrentTick < 20) scene.Tick();
                Check(outward.GetField().Single(c => c.UseCount == 1).Id == rings.CardAt(new(2, 1)) &&
                    vertical.GetField().Single(c => c.UseCount == 1).Id == columns.CardAt(new(1, 2)),
                    "同样的两张牌，扩圈由 B 先发动，逐列由 A 先发动");
                while (scene.CurrentTick < 40) scene.Tick();
                Check(rings.Round == 2 && rings.BatchIndex == 0 && columns.Round == 1 && columns.BatchIndex == 4,
                    "40 Tick 只有四批的扩圈方换轮");
                Check(outward.GetField().Single(c => c.Id == rings.CardAt(new(1, 2))).LitCount == 1 &&
                    vertical.GetField().Count(c => c.UseCount == 1) == 2, "同圈 A 保留点亮，分两列时两张牌均能出手");
                Check(scene.TraceLog.Any(line => line.Contains($"Tick=40 Npc={a.Id} Round=1") && line.Contains("Batch=4/4 第3圈")) &&
                    scene.TraceLog.Any(line => line.Contains($"Tick=40 Npc={b.Id} Round=1") && line.Contains("Batch=4/5 第4列")),
                    "战报区分执行批次、实际圈号与列号");
                while (scene.CurrentTick < 50) scene.Tick();
                Check(rings.Round == 2 && rings.BatchIndex == 1 && columns.Round == 2 && columns.BatchIndex == 0,
                    "50 Tick 逐列方才结束首轮");
                Check(events.SequenceEqual([
                    (40, a.Id, 1, "OnRoundEnd"), (40, a.Id, 2, "OnRoundStart"), (40, a.Id, 2, "OnBaseManaDraw"),
                    (50, b.Id, 1, "OnRoundEnd"), (50, b.Id, 2, "OnRoundStart"), (50, b.Id, 2, "OnBaseManaDraw")]),
                    "两方各自在轮末、新轮首、基础补灵依次派发一次");
                columns.AddStun(2);
                columns.Charge(25);
                scene.Tick();
                Check(columns.BatchIndex == 2 && columns.ScanProgress == 5 && columns.StunTicks == 1,
                    "眩晕时充能 25 点实际扫两列余 5，只消耗一个真实 Tick");
            }
            finally
            {
                foreach (var name in watched) EventMgr.Instance.RemoveEvent(name, ScopeKey.Global, listener);
                scene.Cleanup();
            }
        }

        private static void DustRevisit()
        {
            var a = NewNpc();
            var probe = BackpackModelTests.Place(a, "bp_focus", 3, 0);
            var scene = Scene(a, NewNpc());
            try
            {
                var owner = scene.GetCombatants()[a.Id];
                owner.Backpack.ManaDustEnabled = true;
                var card = owner.GetField().Single(c => c.Id == probe.Id);
                var cell = new BackpackCell(1, 0);
                owner.Backpack.PlaceMana(cell, ElementType.Jin);
                owner.Backpack.Charge(scene.TicksPerRow * owner.Backpack.Height);
                scene.Tick();
                Check(owner.Backpack.Round == 2 && owner.Backpack.HasManaDust(cell) && card.UseCount == 1,
                    "充能跨轮且轮首结束后，首行原格仍然有尘");
                owner.Backpack.PlaceMana(new(2, 0), ElementType.Jin);
                owner.Backpack.Charge(scene.TicksPerRow);
                scene.Tick();
                Check(!owner.Backpack.HasManaDust(cell) && card.UseCount == 2, "扫回原格清尘，同一行仍能发动");
                owner.Backpack.PlaceMana(cell, ElementType.Jin);
                owner.Backpack.Charge(scene.TicksPerRow * 2 * owner.Backpack.Height);
                scene.Tick();
                Check(!owner.Backpack.HasManaDust(cell) && card.UseCount == 3, "一个 Tick 内先落尘再扫回同格，访问两次才清尘");
            }
            finally { scene.Cleanup(); }
        }

        private static void ExactClock()
        {
            var source = NewNpc();
            var layout = source.GetBackpackSnapshot();
            var cards = source.GetStageCardSnapshot();
            Check(BackpackModelTests.TryCreateBackpack(layout, cards, out var fast).Success, "创建加速用背包");
            fast.AddHaste(20);
            for (int i = 0; i < 4; i++) Check(!fast.AdvanceTick(), "双倍速前四 Tick 不满行");
            Check(fast.AdvanceTick() && fast.ScanProgress == 0, "双倍速五 Tick 一行");
            Check(BackpackModelTests.TryCreateBackpack(layout, cards, out var slow).Success, "创建减速用背包");
            slow.AddSlow(20);
            for (int i = 0; i < 19; i++) Check(!slow.AdvanceTick(), "半速精确累计不截断");
            Check(slow.ScanProgress == 9.5m && slow.AdvanceTick() && slow.SlowTicks == 0, "半速二十 Tick 一行且独立到期");
            slow.AdvanceNaturalTick();
            Check(slow.ScanProgress == 1, "减速到期恢复正常");
            Check(BackpackModelTests.TryCreateBackpack(layout, cards, out var overlap).Success, "创建测速叠加用背包");
            overlap.AddHaste(2); overlap.AddHaste(3); overlap.AddSlow(8);
            for (int i = 0; i < 5; i++) overlap.AdvanceNaturalTick();
            Check(overlap.ScanProgress == 5 && overlap.HasteTicks == 0 && overlap.SlowTicks == 3, "同类延时，异类独立计时倍率相乘");
            for (int i = 0; i < 3; i++) overlap.AdvanceNaturalTick();
            Check(overlap.ScanProgress == 6.5m && overlap.SlowTicks == 0, "加速先到期后仅半速");
            foreach (var mode in new[] { 0, 1, 2, 3 })
            {
                Check(BackpackModelTests.TryCreateBackpack(layout, cards, out var pack).Success, "创建充能用背包");
                if ((mode & 1) != 0) pack.AddHaste(12);
                if ((mode & 2) != 0) pack.AddSlow(17);
                pack.Charge(4); pack.Charge(10);
                Check(pack.TryTakeRow() && pack.ScanProgress == 4 && !pack.TryTakeRow(), "各倍率充能十进度均一行并保留4/10");
                Check(pack.HasteTicks == ((mode & 1) != 0 ? 12 : 0) && pack.SlowTicks == ((mode & 2) != 0 ? 17 : 0), "充能不扣真实时间");
            }
        }

        private static void StageSequence()
        {
            var source = NewNpc();
            var stage = new PracticeStage();
            Check(!stage.Init(6002, source, 0).Success && stage.GetParticipants().Count == 0,
                "非正时长不能建立局内副本");
            foreach (int interval in new[] { 0, -1 })
            {
                var invalid = new PracticeStage { TicksPerRow = interval };
                Check(!invalid.Init(6002, source, 2).Success && invalid.GetParticipants().Count == 0,
                    "非正扫描间隔不能进入逐批消费循环");
            }
            Check(stage.Init(6002, source, 2).Success, "时长修正后可重新初始化");
            var actor = stage.GetParticipants()[source.Id];
            Check(!stage.Init(6003, source, 3).Success && ReferenceEquals(actor, stage.GetParticipants()[source.Id]),
                "重复初始化不能替换已建副本");
            int starts = 0;
            var listener = new DelegateEventListener((_, _, _) => starts++);
            EventMgr.Instance.RegisterEvent("stage-sequence", "OnRoundStart", ScopeKey.Global, listener);
            try
            {
                stage.PreStart();
                stage.Start();
                stage.Tick();
                Check(!actor.Backpack.AdvanceTick(0) && !actor.Backpack.TryTakeRow(-1) && actor.Backpack.ScanProgress == 1,
                    "无效单步间隔不推进时钟或增加扫描进度");
                stage.RunToEnd();
            }
            finally { EventMgr.Instance.RemoveEvent("OnRoundStart", ScopeKey.Global, listener); }
            stage.Tick();
            Check(stage.CurrentTick == 2 && stage.IsFinished && starts == 1 &&
                actor.Backpack.ScanProgress == 2 && stage.GetSettlements().Count == 1,
                "手动推进后继续运行不重开首轮，结束后不再计时");
        }

        private static void MultipleRows()
        {
            var a = NewNpc(); var b = NewNpc();
            var probes = Enumerable.Range(0, 5).Select(y => BackpackModelTests.Place(a, "bp_focus", 2, y)).ToArray();
            var scene = Scene(a, b);
            var na = scene.GetCombatants()[a.Id]; var nb = scene.GetCombatants()[b.Id];
            var cards = probes.Select(world => na.GetField().Single(c => c.Id == world.Id)).ToArray();
            foreach (var card in cards) Light(na, card);
            // 首行卡首次发动后，右侧格的灵元可为第六次行扫描再次点亮它。
            na.Backpack.PlaceMana(new(3, 0), ElementType.Jin);
            for (int i = 0; i < 4; i++) scene.Tick();
            na.Backpack.Charge(60);
            scene.Tick();
            Check(na.Backpack.Round == 2 && na.Backpack.Row == 1 && na.Backpack.ScanProgress == 5, "同 Tick 跨轮六行并保留余量");
            Check(nb.Backpack.Row == 0 && nb.Backpack.ScanProgress == 5, "充能不推进对手");
            Check(cards.Select(c => c.UseCount).SequenceEqual(new[] { 2, 1, 1, 1, 1 }), "六次扫描逐行实际发动，跨轮再次扫到首行");
            na.Backpack.Charge(10000); scene.Tick();
            Check(na.Backpack.Round == 202 && na.Backpack.Row == 1 && na.Backpack.ScanProgress == 6, "一千合法行压力不静默截断");
            scene.Cleanup();
        }

        private static void EffectBoundary()
        {
            var a = NewNpc(); var b = NewNpc();
            var worldCard = BackpackModelTests.Place(a, "bp_focus", 1, 0);
            var scene = Scene(a, b); var npc = scene.GetCombatants()[a.Id];
            var card = npc.GetField().Single(c => c.Id == worldCard.Id);
            using var lua = new NLua.Lua();
            card.env = (NLua.LuaTable)lua.DoString("return {Apply=function(self,ctx) ctx.Caster.Backpack:AddHaste(1); ctx.Caster.Backpack:Charge(20) end}")[0];
            card.ScanLuaHooks(); Light(npc, card);
            for (int i = 0; i < 10; i++) scene.Tick();
            Check(card.UseCount == 1 && card.ApplyCount == 1 && npc.Backpack.Row == 3, "行内充能完成当前行后再扫新增两行，无重入");
            Check(npc.Backpack.HasteTicks == 1 && npc.Backpack.ScanProgress == 0, "行内一 Tick 加速未被额外扫描扣除");
            scene.Tick();
            Check(npc.Backpack.HasteTicks == 0 && npc.Backpack.ScanProgress == 2, "新加速从下一真实 Tick 生效一次");
            scene.Cleanup();
        }

        private static void SimultaneousRoundEnd()
        {
            var a = NewNpc(); var b = NewNpc();
            var wa = BackpackModelTests.Place(a, "bp_attack", 2, 4);
            var wb = BackpackModelTests.Place(b, "bp_guard", 2, 4);
            var scene = Scene(a, b); var na = scene.GetCombatants()[a.Id]; var nb = scene.GetCombatants()[b.Id];
            var ca = na.GetField().Single(c => c.Id == wa.Id); var cb = nb.GetField().Single(c => c.Id == wb.Id);
            Light(na, ca); Light(nb, cb); var hp = nb.GetHp();
            na.Backpack.Charge(50); nb.Backpack.Charge(50); scene.Tick();
            Check(nb.GetHp() == hp - 2 && ca.ApplyCount == 1 && cb.ApplyCount == 1, "同时多行跨轮先配对一次");
            Check(na.PendingSlot == null && nb.PendingSlot == null && !scene.TraceLog.Any(x => x.Contains("轮末强制")), "同时轮末不重复直击");
            Check(na.Backpack.Round == 2 && nb.Backpack.Round == 2, "双方各自轮末一次");
            scene.Cleanup();
        }

        private static void DefeatStopsCharge()
        {
            var a = NewNpc(); var b = NewNpc();
            b.Stats.SetBase("ShenShi", 1);
            var worldCard = BackpackModelTests.Place(a, "bp_focus", 1, 0);
            var scene = Scene(a, b); var na = scene.GetCombatants()[a.Id]; var nb = scene.GetCombatants()[b.Id];
            var card = na.GetField().Single(c => c.Id == worldCard.Id);
            using var lua = new NLua.Lua();
            card.env = (NLua.LuaTable)lua.DoString("return {Apply=function(self,ctx) ctx.Caster:GetTarget():AddWound('bp_wound_small') end}")[0];
            card.ScanLuaHooks(); Light(na, card);
            na.Backpack.Charge(100); nb.Backpack.Charge(100); scene.Tick();
            Check(scene.IsFinished && !nb.IsActive && na.Backpack.Row == 1 && nb.Backpack.Row == 1, "同批完成后败退，不继续剩余九行充能");
            Check(na.Backpack.ScanProgress == 91 && nb.Backpack.ScanProgress == 91, "败退后未消费剩余进度");
            scene.Cleanup();
        }

        private static void EquippedForms()
        {
            var a = NewNpc();
            var b = NewNpc();
            var shortSword = EquipDefineMgr.Instance.Get("short_sword");
            Card PlaceSlash(int row, int spareColumn)
            {
                var weapon = a.GainEquip("card_fabao_jian", shortSword.ID);
                a.EquipFaBao(weapon.Id);
                var forms = a.GetAllCards().Where(c => c.Id != weapon.Id && c.ParentCardId == weapon.Id).ToArray();
                var slash = forms.Single(c => c.DefineId == "card_form_zhan");
                a.PlaceBackpackCardInternal(slash.Id, 1, row);
                a.PlaceBackpackCardInternal(forms.Single(c => c.DefineId == "card_form_jie").Id, spareColumn, 4);
                return slash;
            }
            var first = PlaceSlash(0, 1);
            var second = PlaceSlash(3, 2);
            var block = BackpackModelTests.Place(b, "bp_guard", 1, 1);
            var scene = Scene(a, b);
            var owner = scene.GetCombatants()[a.Id];
            var opponent = scene.GetCombatants()[b.Id];
            var card = owner.GetField().Single(c => c.Id == first.Id);
            var other = owner.GetField().Single(c => c.Id == second.Id);
            void To(int tick)
            {
                while (!scene.IsFinished && scene.CurrentTick < tick) scene.Tick();
            }
            Light(owner, card);
            card.Freeze();
            To(10);
            Check(card.UseCount == 0 && card.LitCount == 1 && !card.IsFrozen, "卡牌因冻结跳过发动，解冻后保留蓄灵");

            // 让解冻后的招式重新入场，与下一行的防招对拼。
            owner.RemoveStageCard(card);
            owner.DealFieldChange();
            foreach (var cell in owner.Backpack.EmptyCells().Where(c => c.Y == 0).ToArray())
                owner.Backpack.PlaceMana(cell, ElementType.Huo);
            owner.AddStageCard(card);
            owner.DealFieldChange();
            Check(owner.Backpack.GetCardCells(card.Id).All(c => c.Y == 1), "同一招式实例改到下一扫描行");
            Light(owner, card);
            Light(opponent, opponent.GetField().Single(c => c.Id == block.Id));
            To(20);
            Check(card.UseCount == 1 && card.ApplyCount == 1 && owner.PendingSlot == null,
                "解冻后，包外父装备仍可供招式发动及对拼");
            Light(owner, other);
            To(40);
            Check(other.UseCount == 1 && owner.PendingSlot?.SourceCard.Id == second.Id &&
                owner.PendingSlot.ContestValue == shortSword.AttackBase && card.ParentCardId != other.ParentCardId,
                "另一把短剑的同名招式也可发动，读取绑定装备的攻击");
            scene.Cleanup();
        }
    }
}
