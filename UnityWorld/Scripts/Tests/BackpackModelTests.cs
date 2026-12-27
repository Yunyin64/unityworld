using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests
{
    /// <summary>真实 JSON + 世界管理器的背包模型断言；异常使控制台返回失败。</summary>
    public static partial class BackpackModelTests
    {
        private static int _assertions;
        private static int _gongFaSequence;
        private static void Check(bool condition, string message)
        {
            _assertions++;
            if (!condition) throw new InvalidOperationException("背包断言失败：" + message);
        }
        private static void Reject(Action action, string message)
        {
            try { action(); }
            catch (InvalidOperationException) { _assertions++; return; }
            throw new InvalidOperationException("应拒绝：" + message);
        }

        /// <summary>按测试要求创建背包和主功法，不依赖正式表里的功法记录。</summary>
        public static Npc CreateNpc(int width = 6, int height = 5, BackpackLevelDefine? nextLevel = null,
            BackpackScanMode mode = BackpackScanMode.TopDown, BackpackCell mainCell = default)
        {
            var npc = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "geometry-test", InitStat = new() { ["QiXue"] = 10, ["TiPo"] = 10, ["QiGan"] = 10, ["LingJi"] = 10, ["ShenShi"] = 10, ["WuXing"] = 10, ["JiYuan"] = 10, ["MeiLi"] = 10 } });
            var main = AddGongFa(npc, width, height, nextLevel, mainCell);
            var method = CultivationDefineMgr.Instance.Get(main.DefineId);
            method.ScanMode = mode;
            npc.SelectMainGongFa(main.Id);
            return npc;
        }

        private static Card AddGongFa(Npc npc, int width, int height, BackpackLevelDefine? nextLevel = null, BackpackCell mainCell = default)
        {
            var firstLevel = new BackpackLevelDefine { Level = 1, Width = width, Height = height, MainCardCells = [mainCell] };
            var gongFa = RegisterGongFa(PracticePath.None, nextLevel == null ? [firstLevel] : [firstLevel, nextLevel]);
            var instance = npc.GainCard(gongFa.ID);
            GongFaMgr.Instance.InstantiateFromDefine(instance.Id, gongFa);
            return instance;
        }

        internal static CultivationDefine RegisterGongFa(PracticePath path, params BackpackLevelDefine[] levels) =>
            RegisterGongFa(path, "1", levels);

        // 夹具用指定的盘面生成独立形状，正式逻辑仍从卡形推导固定格。
        internal static CultivationDefine RegisterGongFa(PracticePath path, string shapeId, params BackpackLevelDefine[] levels)
        {
            var id = $"backpack-test-gongfa-{++_gongFaSequence}";
            var layout = levels[0];
            var card = new CardDefine { ID = id, DisplayName = $"测试功法 {layout.Width}×{layout.Height}", SizeShape = shapeId, Keywords = ["Passive"] };
            string RegisterShape(BackpackLevelDefine board)
            {
                var (q, r) = BackpackCoordinates.ToAxial(board.ScanCenter ?? board.MainCardCells[0]);
                BackpackCell Offset(BackpackCell cell)
                {
                    var (x, y) = BackpackCoordinates.ToAxial(cell);
                    return new(x - q, y - r);
                }
                var valid = board.ValidCells.Count > 0 ? board.ValidCells :
                    Enumerable.Range(0, board.Height).SelectMany(y => Enumerable.Range(0, board.Width)
                        .Select(x => new BackpackCell(x, y))).ToList();
                var shape = new ShapeDefine { ID = $"{id}-{board.Level}", Type = ShapeType.Backpack,
                    Cells = valid.Select(Offset).ToList() };
                foreach (var cell in board.EquipmentCells.Select(Offset))
                    shape.CellOverrides.Add(new() { X = cell.X, Y = cell.Y, IsEquipCell = true });
                ShapeDefineMgr.Instance.AddDefine(shape, nameof(BackpackModelTests));
                return shape.ID;
            }
            var gongFa = new CultivationDefine
            {
                ID = id,
                DisplayName = card.DisplayName,
                PathType = path,
                ScanMode = BackpackScanMode.TopDown,
                BackpackShape = RegisterShape(layout),
                BackpackLevels = levels.Skip(1).Select(l => new BackpackShapeLevel
                    { Level = l.Level, BackpackShape = RegisterShape(l) }).ToList()
            };

            // 通过正式索引和装配入口建立引用，同时让夹具自己提供卡牌及功法定义。
            CardDefineMgr.Instance.AddDefine(card, nameof(BackpackModelTests));
            CultivationDefineMgr.Instance.AddDefine(gongFa, nameof(BackpackModelTests));
            return gongFa;
        }
        /// <summary>按内部坐标和指定朝向摆放测试卡。</summary>
        public static Card Place(Npc npc, string definition, int x, int y, BackpackRotation rotation = BackpackRotation.None)
        {
            var card = npc.GainCard(definition);
            npc.PlaceBackpackCard(card.Id, checked(x + 1), checked(y + 1), rotation);
            return card;
        }
        private static StageNpc Snapshot(Npc npc)
        {
            var combat = StageNpc.CreateStageNpc(npc);
            combat.InitDeck();
            return combat;
        }
        private static StageCard Find(StageNpc npc, Card card) => npc.GetField().Single(c => c.Id == card.Id);

        public static void Run()
        {
            _assertions = 0;
            HexCoordinates();
            PlacementQueries();
            ScanDefinitions();
            ScanLoadouts();
            Layouts();
            RotatedPlacements();
            RotatedCombatPlacement();
            CombatLoadValidatesPlacement();
            IsolationAndCarry();
            TargetSelection();
            CardManaLifecycle();
            CombatRegression();
            LuaFixtures();
            Console.WriteLine($"BACKPACK_MODEL_TESTS_OK assertions={_assertions}");
        }

        private static void ScanDefinitions()
        {
            var method = new CultivationDefine { ID = "scan-levels", DisplayName = "同名功法" };
            Reject(() => method.GetBackpackDefinition(1), "未填写扫法");
            method.ScanMode = (BackpackScanMode)99;
            Reject(() => method.GetBackpackDefinition(1), "未定义的扫法");
            method.ScanMode = BackpackScanMode.Outward;
            Reject(() => method.GetBackpackDefinition(1), "一级缺少形状");
            method = RegisterGongFa(PracticePath.None, "2",
                new() { Width = 6, Height = 4, MainCardCells = [new(2, 1)] },
                new() { Level = 2, Width = 4, Height = 6, MainCardCells = [new(1, 2)] });
            method.ScanMode = BackpackScanMode.Outward;
            var one = method.GetBackpackDefinition(1).Clone();
            var two = method.GetBackpackDefinition(2);
            Check(one.GetValidCells().Count == 24 && one.ScanCenter == new BackpackCell(2, 1) &&
                two.ScanCenter == new BackpackCell(1, 2) && two.MainCardCells.SequenceEqual([new(1, 2), new(2, 2)]),
                "各级共用扫法，双格卡按零点对齐");
            Reject(() => method.GetBackpackDefinition(3), "未配置等级");
            method.BackpackLevels.Add(new() { Level = 1, BackpackShape = method.BackpackShape });
            Reject(() => method.GetBackpackDefinition(1), "重复一级");
            method.BackpackLevels[1].Level = 2;
            Reject(() => method.GetBackpackDefinition(2), "重复额外等级");
            method.BackpackLevels.RemoveAt(1);
            var level = method.BackpackLevels[0];
            string saved = level.BackpackShape;
            foreach (string bad in new[] { "missing", "1", "" })
            {
                level.BackpackShape = bad;
                Reject(() => method.GetBackpackDefinition(2), "缺失或用途错误的二级形状");
            }
            level.BackpackShape = saved;
            var shape = ShapeDefineMgr.Instance.Get(saved);
            shape.CellOverrides.Add(new() { X = 1, Y = 0, IsEquipCell = true });
            Reject(() => method.GetBackpackDefinition(2), "装备格压住主卡");
            shape.CellOverrides.Clear();
            shape.Cells.Remove(new(1, 0));
            Reject(() => method.GetBackpackDefinition(2), "二级缺格");
            Check(two.MainCardCells.Count == 2 && two.GetValidCells().Count == 24, "修改定义不影响已解析的布局");
            shape.Cells.Add(new(1, 0));

            var rows = RegisterGongFa(PracticePath.Ling, new BackpackLevelDefine { Width = 5, Height = 5, MainCardCells = [new(2, 2)] });
            var columns = RegisterGongFa(PracticePath.Ling, rows.GetBackpackDefinition(1));
            columns.BackpackShape = rows.BackpackShape;
            columns.ScanMode = BackpackScanMode.LeftToRight;
            Check(rows.DisplayName == columns.DisplayName && rows.ID != columns.ID &&
                CultivationDefineMgr.Instance.Get(rows.ID).ScanMode == BackpackScanMode.TopDown &&
                CultivationDefineMgr.Instance.Get(columns.ID).ScanMode == BackpackScanMode.LeftToRight,
                "同名同尺寸的功法按 ID 读取各自的扫法");
        }

        private static void ScanLoadouts()
        {
            ShapeDefineMgr.Instance.AddDefine(new() { ID = "right-pivot", Type = ShapeType.Card, Cells = [new(-1, 0), new(0, 0)] }, nameof(BackpackModelTests));
            var main = RegisterGongFa(PracticePath.None, "right-pivot", new BackpackLevelDefine
            {
                Width = 6, Height = 4, MainCardCells = [new(1, 1), new(2, 1)], ScanCenter = new(2, 1)
            });
            main.ScanMode = BackpackScanMode.Outward;
            var second = RegisterGongFa(PracticePath.None, new BackpackLevelDefine
                { Width = 6, Height = 4, MainCardCells = [new(0, 0)] });
            second.ScanMode = BackpackScanMode.LeftToRight;
            // 两个包外本体 (-1,1)、(-1,2) 各自贴原主包，共用扩展格 (-2,1)。
            var level = main.GetBackpackDefinition(1);
            var left = NpcSystemBackpack.JoinVitalItem(level, default, new(0, 2), [new(0, 0)], [new(-1, 0)]);
            var lower = NpcSystemBackpack.JoinVitalItem(level, default, new(0, 3), [new(0, 0)], [new(0, -1)]);
            var expanded = new NpcBackpackData { Path = PracticePath.Hun };
            NpcSystemBackpack.ComposeSpace(expanded, level, [left.Value, lower.Value]);
            Check(expanded.MainOrigin == new BackpackCell(2, 0) && expanded.ToLevelDefinition(main: main).ScanCenter == new BackpackCell(4, 1) &&
                expanded.Cells.Count == 27 && expanded.ExpansionCells.Single() == new BackpackCell(0, 1),
                "左扩包保留右格圆心，重合扩展只算一次");
            Check(NpcSystemBackpack.JoinVitalItem(level, expanded.MainOrigin, new(0, 2), [new(0, 0)], [new(-1, 0)]) == null,
                "只贴扩展格不能继续拼接");
            var template = new NpcDefine
            {
                ID = "scan-loadout", MainGongFaId = main.ID,
                InitStat = new() { ["ShenShi"] = 10, ["QiXue"] = 10, ["QiGan"] = 10, ["TiPo"] = 10 },
                InitGongFa = [new() { DefineId = second.ID, PlacementIndex = 1 }, new() { DefineId = main.ID, PlacementIndex = 2 }],
                InitCardPlacements = [new() { Key = second.ID, Value = new(1, 1) }, new() { Key = main.ID, Value = new(3, 2) }]
            };
            foreach (var kind in new[] { NpcTypes.NpcType.Human, NpcTypes.NpcType.Monster })
            {
                template.NpcType = kind;
                var npc = NpcMgr.Instance.Assemble(template);
                var method = NpcSystemBackpack.GetMainDefinition(npc.GetStageCardSnapshot());
                var layout = npc.GetBackpackSnapshot().ToLevelDefinition(main: method);
                Check(method.ScanMode == BackpackScanMode.Outward && layout.ScanCenter == new BackpackCell(2, 1) &&
                    layout.MainCardCells.Count == 2, $"{kind} 模板按主功法取扫法，保留右侧圆心");
                NpcMgr.Instance.Remove(npc.Id);
            }
            template.NpcType = NpcTypes.NpcType.Human;
            // 绑定阶段失败也要清掉已经创建的卡和功法，不依赖特定报错文案。
            var held = CardMgr.Instance.GetAll().Select(c => c.Id).ToHashSet();
            var methods = GongFaMgr.Instance.GetAll().Select(g => g.Id).ToHashSet();
            template.InitEquip.Add(new() { CardID = second.ID, PlacementIndex = 2, EquipID = "long_sword" });
            Reject(() => NpcMgr.Instance.Assemble(template), "装备绑定指向另一张卡");
            template.InitEquip.Clear();
            Check(held.SetEquals(CardMgr.Instance.GetAll().Select(c => c.Id)) &&
                methods.SetEquals(GongFaMgr.Instance.GetAll().Select(g => g.Id)), "装配中断不残留卡与功法");
            foreach (var source in new[] { NpcAssemblySource.Generated, NpcAssemblySource.Player })
            {
                var npc = NpcMgr.Instance.AssembleGenerated(template, source);
                var equipped = npc.GetAllCards().Single(card => card.DefineId == main.ID);
                var practice = npc.GetAllCards().Single(card => card.DefineId == second.ID);
                npc.SelectMainGongFa(equipped.Id);
                npc.PlaceBackpackCard(practice.Id, 1, 1);
                Check(npc.TrySetPracticeGongFa(practice.Id) &&
                    NpcSystemBackpack.GetMainDefinition(npc.GetStageCardSnapshot()).ScanMode == BackpackScanMode.Outward,
                    $"{source} 换修炼目标或放入副功法不改扫法");
                npc.SelectMainGongFa(practice.Id);
                var method = NpcSystemBackpack.GetMainDefinition(npc.GetStageCardSnapshot());
                Check(method.ScanMode == BackpackScanMode.LeftToRight && npc.GetBackpackSnapshot().ToLevelDefinition(main: method).ScanCenter == null,
                    "出战主功法改为逐列后不残留旧圆心");
                NpcMgr.Instance.Remove(npc.Id);
            }
        }

        private static void HexCoordinates()
        {
            var origin = new BackpackCell(2, 1);
            foreach (var (row, q) in new[] { (-3, 2), (-2, 1), (-1, 1), (0, 0), (1, 0), (2, -1), (3, -1) })
            {
                var cell = new BackpackCell(2, 1 + row);
                Check(BackpackCoordinates.ToAxial(cell, origin) == (q, row) &&
                    BackpackCoordinates.FromAxial((q, row), origin) == cell, $"主包相对行 {row} 双向换算");
            }

            var center = new BackpackCell(2, 2);
            BackpackCell[] ring = [new(3, 2), new(2, 3), new(1, 3), new(1, 2), new(1, 1), new(2, 1)];
            var neighbors = new HashSet<BackpackCell>();
            for (int i = 0; i < 6; i++)
            {
                var neighbor = BackpackCoordinates.Neighbor(center, i);
                Check(neighbor == ring[i] && BackpackCoordinates.Distance(center, neighbor) == 1 &&
                    BackpackCoordinates.Neighbor(neighbor, (i + 3) % 6) == center, $"六邻方向 {i} 及反向");
                Check(BackpackCoordinates.Neighbor(new(4, 3), i, origin) == new BackpackCell(neighbor.X + 2, neighbor.Y + 1),
                    "向左、向上扩包不翻转原主包斜邻");
                neighbors.Add(neighbor);
            }
            Check(neighbors.Count == 6 && BackpackCoordinates.Distance(center, center) == 0 &&
                BackpackCoordinates.Distance(center, new(0, 0)) == 3, "首圈六格，同格零步，左上角三步");
        }

        private static void PlacementQueries()
        {
            // 故意逆序建盘。第一行中间有卡，第二行中间是洞，每行最左的一对会压到资源。
            var board = (from y in new[] { 1, 0 }
                         from x in new[] { 4, 3, 2, 1, 0 }
                         where x != 2 || y == 0
                         select new BackpackCell(x, y)).ToDictionary(c => (c.X, c.Y));
            bool Occupied(BackpackCell c) => c == new BackpackCell(2, 0);
            var resources = new HashSet<BackpackCell> { new(0, 0), new(1, 1) };
            BackpackCell[] pair = [new(0, 0), new(1, 0)];
            IEnumerable<BackpackPosition> Pairs(BackpackPlacementRule rule) =>
                BackpackCoordinates.FindPlacements(board, pair, Occupied, rule: rule, hasResource: resources.Contains);
            BackpackPosition[] empty = [new(4, 1), new(4, 2)];
            BackpackPosition[] all = [new(1, 1), new(4, 1), new(1, 2), new(4, 2)];
            Check(Pairs(BackpackPlacementRule.EmptyOnly).SequenceEqual(empty) &&
                Pairs(BackpackPlacementRule.PreferEmpty).SequenceEqual(empty) &&
                Pairs(BackpackPlacementRule.AllowResources).SequenceEqual(all),
                "整牌按中心行列找位，后遇到的纯空位也优先于覆盖资源，卡和空洞始终阻挡");
            Check(BackpackCoordinates.FindPlacements(board, [new(0, 0)], Occupied, hasResource: resources.Contains)
                .SequenceEqual([new(2, 1), new(4, 1), new(5, 1), new(1, 2), new(4, 2), new(5, 2)]),
                "单格形状沿用补灵行列顺序，排除卡、灵元、灵尘和空洞");
            resources.UnionWith([new(4, 0), new(3, 1)]);
            Check(!Pairs(BackpackPlacementRule.EmptyOnly).Any() &&
                Pairs(BackpackPlacementRule.PreferEmpty).SequenceEqual(all),
                "没有完整纯空落点才返回全部允许覆盖资源的中心");

            var sparse = new[] { new BackpackCell(0, 0), new(2, 0), new(1, 1) }.ToDictionary(c => (c.X, c.Y));
            Check(BackpackCoordinates.FindPlacements(sparse, [new(-1, 0), new(1, 0)], _ => false)
                .Single() == new BackpackPosition(2, 1), "空心形状的中心可以是洞");
            Check(BackpackCoordinates.FindPlacements(sparse, [new(1, 0), new(3, 0)], _ => false)
                .Single() == new BackpackPosition(0, 1), "不丢弃中心在包外的完整落点");
            BackpackCell[] diagonal = [new(0, 1), new(0, 0)];
            Check(BackpackCoordinates.FindPlacements(sparse, diagonal, _ => false, new(0, 1))
                .Single() == new BackpackPosition(1, 1) &&
                !BackpackCoordinates.FindPlacements(sparse, diagonal, _ => false, new(0, 1), at: new(3, 1)).Any(),
                "向上扩包按主包原点算行奇偶，指定原位失败时不自动换位");
        }

        private static void RotatedPlacements()
        {
            var card = new CardDefine { ID = "rotate-l3", SizeShape = "L3" };
            var initial = card.GetShape(out var expansion);
            var body = initial;
            var extra = expansion;
            var pivot = new BackpackCell(2, 2);
            var main = new BackpackLevelDefine { Width = 1, Height = 1, ValidCells = [new(0, 0)], MainCardCells = [new(0, 0)] };
            BackpackCell[] tips = [new(3, 2), new(2, 3), new(1, 3), new(1, 2), new(1, 1), new(2, 1)];
            Check(Enum.GetValues<BackpackRotation>().Length == 6, "六档朝向");
            foreach (var rotation in Enum.GetValues<BackpackRotation>())
            {
                var direct = BackpackCoordinates.RotateShape(card, ShapeDefineMgr.Instance.Get, rotation, out var directExtra);
                Check(body.SequenceEqual(direct) && extra.SequenceEqual(directExtra), $"连续转动与指定 {rotation} 一致");
                var placed = BackpackCoordinates.GetCells(BackpackCoordinates.ToPosition(pivot), body);
                var extended = BackpackCoordinates.GetCells(BackpackCoordinates.ToPosition(pivot), extra);
                Check(placed[1] == pivot && placed[2] == tips[(int)rotation] &&
                    BackpackCoordinates.Distance(placed[0], extended[0]) == 1, "中心固定，折角末端和扩展同步转动");
                var joined = NpcSystemBackpack.JoinVitalItem(main, pivot, new(3, 3), [new(0, 0)],
                    BackpackCoordinates.Rotate([new(0, 0)], [new(1, 0)], rotation));
                Check(joined?.Expansion.Single() == tips[(int)rotation], "单格本体的扩展能从六侧接入");
                var entry = new InitCardPlacement { Key = "rotated", Value = new(2, 2), Rotation = rotation };
                var json = System.Text.Json.JsonSerializer.Serialize(entry);
                Check(System.Text.Json.JsonSerializer.Deserialize<InitCardPlacement>(json).Rotation == rotation, "六档朝向往返");
                extra = BackpackCoordinates.Rotate(body, extra, BackpackRotation.Clockwise60);
                body = BackpackCoordinates.Rotate(body, body, BackpackRotation.Clockwise60);
            }
            Check(body.SequenceEqual(initial) && extra.SequenceEqual(expansion), "六次旋转后本体和扩展逐格复原");
            Check(new InitCardPlacement().Rotation == BackpackRotation.None, "模板缺省朝向为不旋转");
            Reject(() => BackpackCoordinates.Rotate(initial, initial, (BackpackRotation)6), "超过六档");
            Reject(() => BackpackCoordinates.Rotate(initial, initial, (BackpackRotation)(-1)), "负朝向");
            foreach (var position in new BackpackPosition[] { new(3, 3), new(3, 4), new(0, 0) })
            foreach (var offsets in new BackpackCell[][] { [new(-1, 0), new(0, 0), new(1, 0)], [new(1, 0), new(2, 0)], [new(-1, 0), new(1, 0)] })
            {
                var turned = offsets.ToList();
                for (int i = 0; i < 6; i++)
                {
                    var cells = BackpackCoordinates.GetCells(position, turned);
                    Check(BackpackCoordinates.CenterAt(cells[0], turned[0]) == position, "奇偶行旋转中心不动");
                    turned = BackpackCoordinates.Rotate(turned, turned, BackpackRotation.Clockwise60);
                }
                Check(turned.SequenceEqual(offsets), "偏心或空心旋转六次复原");
            }

            var npc = CreateNpc();
            var horizontal = npc.GainCard("bp_charge");
            var diagonal = npc.GainCard("bp_charge");
            npc.PlaceBackpackCard(horizontal.Id, 3, 2);
            npc.PlaceBackpackCard(diagonal.Id, 6, 3, BackpackRotation.Clockwise60);
            var layout = npc.GetBackpackSnapshot();
            var entryCopy = layout.PlacedCards.Single(entry => entry.CardId == diagonal.Id);
            Check(entryCopy.Rotation == BackpackRotation.Clockwise60 &&
                entryCopy.OccupiedCells.SequenceEqual([new(4, 1), new(5, 2), new(5, 3)]), "奇数起行的右下三格");
            Check(layout.GetRotation(horizontal.Id) == BackpackRotation.None, "同定义横放与斜放互不影响");
            Check(!npc.PlaceBackpackCard(diagonal.Id, 6, 3, BackpackRotation.None).Success, "转回横放越界");
            var battle = Snapshot(npc);
            Check(battle.Backpack.GetCardRotation(diagonal.Id) == BackpackRotation.Clockwise60 &&
                battle.Backpack.GetCardCells(diagonal.Id).SequenceEqual(entryCopy.OccupiedCells), "战斗使用最终朝向和占格");
            entryCopy.OccupiedCells.Clear();
            Check(npc.GetBackpackPlacements()[diagonal.Id].Count == 3, "快照占格深复制");
            var wound = npc.GainCard("bp_wound_wide");
            npc.PlaceBackpackCard(wound.Id, 1, 3, BackpackRotation.Clockwise60);
            Check(!npc.PlaceBackpackCard(wound.Id, 1, 3, BackpackRotation.Clockwise240).Success, "固定卡即使占格相同也锁住朝向");
            Check(npc.GetBackpackSnapshot().GetRotation(wound.Id) == BackpackRotation.Clockwise60, "固定卡首次落位可选朝向");
        }

        private static void RotatedCombatPlacement()
        {
            var world = CreateNpc();
            var source = world.GainCard("bp_charge");
            world.PlaceBackpackCard(source.Id, 3, 3, BackpackRotation.Clockwise60);
            var blocker = Place(world, "bp_focus", 3, 1);
            var scene = new CombatStage();
            scene.Init(734, [(world, CombatTeam.TeamA), (CreateNpc(), CombatTeam.TeamB)], 100);
            try
            {
                scene.PreStart();
                scene.Start();
                var combat = scene.GetCombatants()[world.Id];
                Check(!combat.Backpack.IsCardCompleteAt(source.Id, new(1, 1)) &&
                    combat.Backpack.IsCardCompleteAt(source.Id, new(2, 3)), "斜放的末格跨到第三行");
                Check(combat.SlideStageCard(Find(combat, source), StageCardSlideType.Right), "旋转后的卡可以平移");
                var layout = combat.Backpack.GetLayoutSnapshot();
                var moved = layout.PlacedCards.Single(entry => entry.CardId == source.Id);
                Check(moved.Rotation == BackpackRotation.Clockwise60 && moved.Position == new BackpackPosition(4, 3) &&
                    moved.OccupiedCells.SequenceEqual([new(2, 1), new(3, 2), new(3, 3)]),
                    "平移只改变本场实际格，朝向保持斜放");
                Check(combat.Backpack.CardAt(new(1, 1)) == null && combat.Backpack.CardAt(new(2, 1)) == source.Id &&
                    combat.Backpack.CardAt(new(3, 1)) == blocker.Id &&
                    world.GetBackpackCardPosition(source.Id) == new BackpackPosition(3, 3), "战中邻接与战前摆放各自使用实际格");

                var auto = combat.Backpack.FindPlacement(source, true);
                Check(auto.Count == 3 && auto.Select(cell => cell.Y).Distinct().Count() == 1, "自动寻位采用初始横条");
            }
            finally { scene.Cleanup(); }
        }

        private static void Layouts()
        {
            var missing = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "geometry-test", InitStat = new() { ["QiXue"] = 10, ["TiPo"] = 10, ["QiGan"] = 10, ["LingJi"] = 10, ["ShenShi"] = 10, ["WuXing"] = 10, ["JiYuan"] = 10, ["MeiLi"] = 10 } });
            Check(StageNpc.CreateStageNpc(missing) == null, "没有主功法时不创建战斗角色");
            var a = CreateNpc(nextLevel: new BackpackLevelDefine { Level = 2, Width = 8, Height = 5, MainCardCells = [new(1, 0)] });
            var b = CreateNpc(8, 3);
            var validation = new NpcBackpackValidation();
            var da = a.GetBackpackSnapshot().ToLevelDefinition();
            var db = b.GetBackpackSnapshot().ToLevelDefinition();
            Check(da.Width == 6 && da.Height == 5 && da.GetValidCells().Count == 30, "宽6高5");
            Check(db.Width == 8 && db.Height == 3 && db.GetValidCells().Count == 24, "宽8高3");
            var main = a.GetStageCardSnapshot().MainGongFaCardId.Value;
            Check(!a.PlaceBackpackCardInternal(main, 1, 0).Success, "移动主功法");
            Check(!a.AssignToReserve(main).Success, "候补主功法");
            Check(!a.UnassignCard(main).Success, "取消主功法");
            Check(a.GetFieldIds().Contains(main) && !a.GetReserveIds().Contains(main) &&
                a.GetBackpackCardPosition(main).HasValue, "拒绝后主功法仍在原位，不能被写进候补");
            var card = Place(a, "bp_charge", 3, 1);
            Check(a.GetFieldSize() == 4, "三格卡占三SP，主卡占一SP");
            Check(!a.PlaceBackpackCardInternal(card.Id, 0, 0).Success, "覆盖主功法");
            Check(!a.PlaceBackpackCardInternal(card.Id, 5, 4).Success, "越界");
            var other = Place(a, "bp_attack", 1, 1);
            Check(!a.PlaceBackpackCardInternal(other.Id, 2, 1).Success, "重叠");
            Check(a.GetBackpackPlacements()[other.Id][0] == new BackpackCell(1, 1), "失败编辑回滚");
            a.AssignToReserve(other.Id);
            Check(!a.GetBackpackPlacements().ContainsKey(other.Id) && a.GetReserveIds().Contains(other.Id), "候补移除占格");
            a.PlaceBackpackCardInternal(other.Id, 4, 4);
            Check(!a.GetReserveIds().Contains(other.Id), "放置移回Field");
            var secondary = AddGongFa(a, 8, 3);
            a.PlaceBackpackCardInternal(secondary.Id, 5, 4);
            Check(a.ValidateBackpackLayout().Success && a.GetBackpackSnapshot().ValidCells.Count == 30, "副功法不扩包");
            var cloned = a.GetBackpackSnapshot();
            cloned.PlacedCards.Clear();
            var clonedCards = a.GetStageCardSnapshot();
            clonedCards.Field.Clear();
            Check(a.GetBackpackPlacements()[card.Id].Count == 3 && a.GetFieldIds().Count == 4, "布局及选择标记分别深拷贝");
            var duplicate = a.GetStageCardSnapshot();
            duplicate.Field.Add(card.Id);
            Check(!validation.ValidatePlacements(a.GetBackpackSnapshot(), duplicate).Success, "重复Field");
            var duplicateLayout = a.GetBackpackSnapshot();
            duplicateLayout.PlacedCards.Add(duplicateLayout.PlacedCards.Single(entry => entry.CardId == card.Id).Clone());
            Check(!validation.ValidatePlacements(duplicateLayout, a.GetStageCardSnapshot()).Success, "重复摆放条目");
            duplicateLayout = a.GetBackpackSnapshot();
            duplicateLayout.PlacedCards.Single(entry => entry.CardId == main).Position = new(4, 1);
            Check(!validation.ValidatePlacements(duplicateLayout, a.GetStageCardSnapshot()).Success, "篡改主功法固定位置");
            a.SelectMainGongFa(main, 2);
            Check(a.ValidateBackpackLayout().Success && a.GetBackpackSnapshot().Width == 8 &&
                a.GetBackpackPlacements()[main][0] == new BackpackCell(1, 0), "等级更新空间与固定格");
            var badDefinition = da.Clone();
            badDefinition.MainCardCells.Add(new(0, 0));
            Reject(() => badDefinition.GetValidCells(), "固定格重复");
            var badShape = StageCard.CreateFromData(card);
            badShape.BaseData.Shape.Clear();
            Check(!NpcSystemCard.ValidateCard(badShape).Success, "实例的空形状非法");
            badShape = StageCard.CreateFromData(card);
            badShape.BaseData.ManaCost[ElementType.Jin] = 2;
            Check(NpcSystemCard.ValidateCard(badShape).Success, "修复卡形后可以通过校验");
            badShape.BaseData.ManaCost[ElementType.Jin] = 0;
            Check(!NpcSystemCard.ValidateCard(badShape).Success, "主动卡费用分量必须为正");
            var mismatchedMain = CreateNpc();
            var mainCard = mismatchedMain.GetAllCards().Single(c => c.Id == mismatchedMain.GetStageCardSnapshot().MainGongFaCardId);
            mainCard.BaseData.Shape = [new(0, 0), new(1, 0)];
            Check(!mismatchedMain.ValidateBackpackLayout().Success, "固定主卡位置与本体形状不符");
            var highSp = CreateNpc(8, 3);
            highSp.Stats.SetBase("SpMax", 100);
            var scene = new CombatStage();
            var refused = scene.Init(5, [(a, CombatTeam.TeamA), (highSp, CombatTeam.TeamB)]);
            Check(!refused.Success && refused.Issues.Any(issue => issue.Contains("SP")), "正式进战遇到 SP 超限返回问题");
            var sparse = new BackpackLevelDefine { Width = 3, Height = 2, ValidCells = [new(0, 0), new(2, 1)], MainCardCells = [new(0, 0)] };
            Check(sparse.GetValidCells().Count == 2, "非矩形有效格");

            a.RemoveCard(a.GetAllCards().Single(c => c.Id == main));
            Check(a.GetBackpackPlacements().Count == 0 && a.GetFieldIds().Count == 0 &&
                !a.GetAllCardIds().Contains(main) && CardMgr.Instance.GetById(main) == null &&
                a.GetAllCardIds().Contains(card.Id), "失去主功法清除配装，其他卡仍归角色持有");
        }

        private static void IsolationAndCarry()
        {
            var world = CreateNpc();
            var card = Place(world, "bp_charge", 2, 1, BackpackRotation.Clockwise60);
            var a = Snapshot(world);
            var b = Snapshot(world);
            a.Backpack.ManaDustEnabled = true;
            var ca = Find(a, card);
            var cb = Find(b, card);
            a.Backpack.PlaceMana(new(1, 0), ElementType.Jin);
            Check(a.Backpack.TryAssign(new(1, 0), ca), "单次分配");
            Check(!a.Backpack.TryAssign(new(1, 0), ca), "不重复分配");
            a.Backpack.PlaceMana(new(1, 1), ElementType.Jin);
            // 同源的两个战斗卡 Id 相同，背包不能把灵元写进另一场战斗的卡实例。
            Check(!a.Backpack.TryAssign(new(1, 1), cb) && a.Backpack.Mana.ContainsKey(new(1, 1)) && cb.LitCount == 0, "跨战斗分配失败不消耗源格");
            Check(a.Backpack.SelectManaTarget(new(1, 1), ElementType.Jin, new[] { cb }) == null, "选卡排除另一场战斗的同Id实例");
            a.Backpack.TryAssign(new(1, 1), ca);
            a.Backpack.PlaceMana(new(5, 4), ElementType.Huo);
            for (var tick = 0; tick < 50; tick++)
                if (a.Backpack.AdvanceTick()) a.Backpack.FinishRow();
            Check(a.Backpack.Round == 2 && a.Backpack.Row == 0 && b.Backpack.Round == 1, "扫描时钟独立");
            Check(ca.LitCount == 2 && a.Backpack.Mana.ContainsKey(new(5, 4)), "卡上与格上灵元跨轮");
            Check(cb.LitCount == 0 && b.Backpack.Mana.Count == 0, "战斗资源隔离");
            Check(!ca.HasActivationResources(), "Size3持2不满足");
            a.Backpack.PlaceMana(new(1, 2), ElementType.Jin);
            a.Backpack.TryAssign(new(1, 2), ca);
            Check(ca.HasActivationResources() && !ca.CanAcceptMana(ElementType.Jin), "满3且不溢收");
            Check(a.Backpack.EmptyCells().Count == 22, "30 格扣除 4 格卡、1 枚盘面灵元和 3 格蓄灵留下的软尘");
            Check(a.Backpack.HasManaDust(new(1, 0)) && !b.Backpack.HasManaDust(new(1, 0)), "同源两场背包的尘格独立");
            Check(!a.Backpack.PlaceMana(new(1, 0), ElementType.Jin), "直接落点同样拒绝尘格");
            Check(!a.Backpack.PlaceMana(new(0, 0), ElementType.Jin), "灵元覆盖主卡");
            Check(!a.Backpack.PlaceMana(new(5, 4), ElementType.Jin), "灵元覆盖旧灵元");
            Check(!a.Backpack.IsCardCompleteAt(card.Id, new(2, 1)) && a.Backpack.IsCardCompleteAt(card.Id, new(3, 2)), "最后占格决定扫描完整");
            ca.AddKeyword("test-only");
            ca.BaseData.ManaCost[ElementType.Jin] = 1;
            ca.BaseData.Shape.Clear();
            Check(!card.GetKeywords().Contains("test-only") && !cb.GetKeywords().Contains("test-only") && card.GetManaCost()[ElementType.Jin] == 3 && cb.BaseData.Shape.Count == 3, "CardBaseData私有");
            var beforeInit = StageNpc.CreateStageNpc(world);
            card.AddKeyword("world-later");
            world.AssignToReserve(card.Id);
            beforeInit.InitDeck();
            Check(Find(beforeInit, card).BaseData.Shape.Count == 3 && !Find(beforeInit, card).GetKeywords().Contains("world-later"), "创建时快照不受后续世界变更影响");
            var clockSource = CreateNpc(8, 3);
            Check(TryCreateBackpack(clockSource.GetBackpackSnapshot(), clockSource.GetStageCardSnapshot(), out var shortClock).Success,
                "短时钟使用合法战斗背包");
            for (var tick = 0; tick < 30; tick++) if (shortClock.AdvanceTick()) shortClock.FinishRow();
            Check(shortClock.Round == 2, "3行30Tick");
        }

        private static void TargetSelection()
        {
            var world = CreateNpc();
            var left = Place(world, "bp_attack", 1, 1);
            var right = Place(world, "bp_attack", 3, 1);
            var lower = Place(world, "bp_attack", 2, 2);
            var combat = Snapshot(world);
            var bag = combat.Backpack;
            var source = new BackpackCell(2, 1);
            bag.PlaceMana(source, ElementType.Jin);
            Check(bag.AssignManaAt(source, combat.GetField()).Id == lower.Id, "等距先下方");
            var nextSource = new BackpackCell(2, 0);
            bag.PlaceMana(nextSource, ElementType.Jin);
            Check(bag.AssignManaAt(nextSource, combat.GetField()).Id == left.Id, "已满跳过、等距左方");
            bag.PlaceMana(new(0, 1), ElementType.Jin);
            Check(bag.AssignManaAt(new(0, 1), combat.GetField()).Id == right.Id, "最近已满时找较远需要卡");
            var unusedSource = new BackpackCell(2, 3);
            bag.PlaceMana(unusedSource, ElementType.Jin);
            Check(bag.AssignManaAt(unusedSource, combat.GetField()) == null && bag.Mana.ContainsKey(unusedSource), "无候选原地保留");
            Check(Find(combat, right).LitCount == 1, "重复扫描不复制资源");
            var other = Snapshot(world);
            other.Backpack.ManaDustEnabled = true;
            other.Backpack.PlaceMana(source, ElementType.Huo);
            Check(other.Backpack.AssignManaAt(source, other.GetField()) == null, "缺灵但元素不匹配不接收");
            // 策略改由背包实例持有，查询和实际分配必须共用替换后的距离函数。
            other.Backpack.ManaTargetDistance = (_, center) => center.X == 3 ? 0 : 10;
            Check(other.Backpack.SelectManaTarget(source, ElementType.Jin, other.GetField()).Id == right.Id, "距离策略可注入");
            Check(other.Backpack.Mana[source].Equals(ElementType.Huo) && Find(other, right).LitCount == 0, "只选目标不改变灵元或点亮");
            var injectedSource = other.Backpack.EmptyCells()[0];
            other.Backpack.PlaceMana(injectedSource, ElementType.Jin);
            Check(other.Backpack.AssignManaAt(injectedSource, other.GetField()).Id == right.Id &&
                other.Backpack.HasManaDust(injectedSource) && Find(other, right).LitCount == 1, "实际分配沿用注入距离并只转移一次");
        }

        /// <summary>卡持有混合元素蓄灵，离场清空，重新放入后只能从空状态开始。</summary>
        private static void CardManaLifecycle()
        {
            var world = CreateNpc();
            var opponent = CreateNpc();
            world.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "mana-lifecycle"));
            opponent.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "mana-lifecycle"));
            var source = Place(world, "bp_charge", 2, 0);
            source.BaseData.ManaCost = new() { [ElementType.Huo] = 2, [ElementType.Jin] = 1 };
            var scene = new CombatStage();
            scene.Init(734, [(world, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], 100);
            try
            {
                scene.PreStart(); scene.Start();
                var npc = scene.GetCombatants()[world.Id];
                npc.Backpack.ManaDustEnabled = true;
                var card = Find(npc, source);
                void Assign(ElementType element)
                {
                    var cell = npc.Backpack.EmptyCells()[0];
                    npc.Backpack.PlaceMana(cell, element);
                    Check(npc.Backpack.TryAssign(cell, card) && npc.Backpack.HasManaDust(cell), "分配成功后原元素进卡，源格留下软尘");
                }
                Assign(ElementType.Huo); Assign(ElementType.Jin);
                Check(card.LitCount == 2 && !card.HasActivationResources() && card.CanAcceptMana(ElementType.Huo) &&
                    !card.CanAcceptMana(ElementType.Jin), "卡自身识别2/3及剩余元素需求");
                Assign(ElementType.Huo);
                Check(card.HasActivationResources() && card.AssignedElements.Count(e => e.Equals(ElementType.Huo)) == 2, "混合元素3/3满灵");
                Check(card.AssignedElements is IList<ElementType> view && view.IsReadOnly, "卡上蓄灵对外只读");
                npc.RemoveStageCard(card); npc.DealFieldChange();
                Check(card.LitCount == 0 && !npc.Backpack.Placements.ContainsKey(card.Id), "离场同时清空蓄灵并释放占格");
                var rejectedCell = npc.Backpack.EmptyCells()[0];
                npc.Backpack.PlaceMana(rejectedCell, ElementType.Huo);
                Check(!npc.Backpack.TryAssign(rejectedCell, card) && npc.Backpack.Mana.ContainsKey(rejectedCell), "离场卡不能接收格上灵元");
                npc.AddStageCard(card); npc.DealFieldChange();
                Check(card.LitCount == 0 && npc.Backpack.Placements.ContainsKey(card.Id), "重新入场从空蓄灵开始");
                Assign(ElementType.Huo);
                Check(card.LitCount == 1 && !card.HasActivationResources(), "重新入场按本卡需求重新蓄灵");
            }
            finally { scene.Cleanup(); }
        }

        private static CombatStage Scene(int ticks = 3)
        {
            var scene = new CombatStage();
            scene.Init(12345, [(CreateNpc(), CombatTeam.TeamA), (CreateNpc(8, 3), CombatTeam.TeamB)], ticks);
            return scene;
        }

        private static void LuaFixtures()
        {
            foreach (var definition in new[] { "bp_attack", "bp_charge", "bp_guard", "bp_focus" })
            {
                var world = CreateNpc();
                world.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "scan-test"));
                var worldCard = Place(world, definition, 2, definition == "bp_charge" ? 1 : 0,
                    definition == "bp_charge" ? BackpackRotation.Clockwise60 : BackpackRotation.None);
                var scene = new CombatStage();
                scene.Init(12345, [(world, CombatTeam.TeamA), (CreateNpc(8, 3), CombatTeam.TeamB)], 100);
                scene.PreStart(); scene.Start();
                var npc = scene.GetCombatants()[world.Id];
                var card = Find(npc, worldCard);
                for (int i = 0; i < card.GetSize(); i++)
                {
                    var cell = npc.Backpack.EmptyCells()[0];
                    npc.Backpack.PlaceMana(cell, ElementType.Jin);
                    npc.Backpack.TryAssign(cell, card);
                }
                for (int i = 0; i < (definition == "bp_charge" ? 30 : 10); i++) scene.Tick();
                Check(card.UseCount == 1, "Lua卡由扫描使用一次");
                if (definition == "bp_focus") Check(npc.ShieldValue == 2 && card.ApplyCount == 1, "无拼点Lua效果一次");
                else
                {
                    Check(npc.PendingSlot?.SourceCard == card && card.ApplyCount == 0, "拼点先单槽等待，不提前Apply");
                    var expected = definition == "bp_charge" ? 12 : definition == "bp_guard" ? 4 : 6;
                    Check(npc.PendingSlot.ContestValue == expected, "拼点Lua数值");
                    while (scene.CurrentTick < 50) scene.Tick();
                    Check(npc.PendingSlot == null && card.ApplyCount == 1, "本方轮末出槽后Apply一次");
                }
                scene.Cleanup();
            }
        }

        private static void CombatRegression()
        {
            var limited = Scene(3);
            var result = limited.Run();
            Check(result.GetValue<CombatEndReason>("EndReason") == CombatEndReason.TurnLimitReached && result.GetValue<int>("TotalTicks") == 3, "Run返回真实结果，严格Tick上限");
            Check(result.GetValue<CombatTeam>("WinnerTeam") == CombatTeam.None && result.Get<List<CombatantResult>>("Combatants").Count == 2, "上限平局记录双方结果");
            var victory = Scene();
            victory.GetCombatants().Values.Last().Status = CombatantStatus.Defeated;
            result = victory.Run();
            Check(result.GetValue<CombatTeam>("WinnerTeam") == CombatTeam.TeamA && result.GetValue<CombatEndReason>("EndReason") == CombatEndReason.AllDefeated, "单方胜利");
            var both = Scene();
            foreach (var npc in both.GetCombatants().Values) npc.Status = CombatantStatus.Defeated;
            result = both.Run();
            Check(result.GetValue<CombatTeam>("WinnerTeam") == CombatTeam.None && result.Get<List<CombatantResult>>("Combatants").All(c => c.IsDefeated), "双方同时败退安全结束");

            foreach (var sample in new[]
            {
                (ContestType.Zhan, 6, ContestType.Zhan, 4, 6),
                (ContestType.Zhan, 6, ContestType.Ci, 4, 2),
                (ContestType.Zhan, 6, ContestType.Da, 4, 2),
                (ContestType.Zhan, 4, ContestType.Zhan, 4, 0),
                (ContestType.Parry, 6, ContestType.Zhan, 4, 0)
            })
            {
                var scene = Scene();
                scene.PreStart(); scene.Start();
                var a = scene.GetCombatants().Values.First();
                var b = scene.GetCombatants().Values.Last();
                var hpA = a.GetHp(); var hpB = b.GetHp();
                a.GetField()[0].AddKeyword("Zhan");
                a.ResolveContest(new ContestData { SourceCard = a.GetField()[0], ContestType = sample.Item1, ContestValue = sample.Item2 },
                    new ContestData { SourceCard = b.GetField()[0], ContestType = sample.Item3, ContestValue = sample.Item4 });
                a.DealDamage(); b.DealDamage();
                Check(hpA == a.GetHp() && hpB - b.GetHp() == sample.Item5, $"拼点回归 {sample.Item1}/{sample.Item3}");
                scene.Cleanup();
            }
            var shieldScene = Scene();
            shieldScene.PreStart(); shieldScene.Start();
            var attacker = shieldScene.GetCombatants().Values.First();
            var defender = shieldScene.GetCombatants().Values.Last();
            var hp = defender.GetHp();
            defender.ChangeShield(3);
            attacker.Straight(new ContestData { SourceCard = attacker.GetField()[0], ContestType = ContestType.Zhan, ContestValue = 6 });
            defender.DealDamage();
            Check(hp - defender.GetHp() == 3 && defender.ShieldValue == 0, "直击全额6，盾吸收3");
            hp = defender.GetHp();
            attacker.Straight(new ContestData { SourceCard = attacker.GetField()[0], ContestType = ContestType.Parry, ContestValue = 6 });
            defender.DealDamage();
            Check(hp == defender.GetHp(), "防御直击不伤害");
            shieldScene.Cleanup();
        }
    }
}
