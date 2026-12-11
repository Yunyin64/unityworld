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
        public static Npc CreateNpc(int width = 6, int height = 5, BackpackLevelDefine? nextLevel = null)
        {
            var npc = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "geometry-test", InitStat = new() { ["QiXue"] = 10, ["TiPo"] = 10, ["QiGan"] = 10, ["LingJi"] = 10, ["ShenShi"] = 10, ["WuXing"] = 10, ["JiYuan"] = 10, ["MeiLi"] = 10 } });
            var main = AddGongFa(npc, width, height, nextLevel);
            npc.SelectMainGongFa(main.Id);
            return npc;
        }

        private static Card AddGongFa(Npc npc, int width, int height, BackpackLevelDefine? nextLevel = null)
        {
            var firstLevel = new BackpackLevelDefine { Level = 1, Width = width, Height = height, MainCardCells = [new(0, 0)] };
            var gongFa = RegisterGongFa(PracticePath.None, nextLevel == null ? [firstLevel] : [firstLevel, nextLevel]);
            var instance = npc.GainCard(gongFa.ID);
            GongFaMgr.Instance.InstantiateFromDefine(instance.Id, gongFa);
            return instance;
        }

        internal static CultivationDefine RegisterGongFa(PracticePath path, params BackpackLevelDefine[] levels)
        {
            var id = $"backpack-test-gongfa-{++_gongFaSequence}";
            var layout = levels[0];
            var card = new CardDefine { ID = id, DisplayName = $"测试功法 {layout.Width}×{layout.Height}", SizeShape = "1", Keywords = ["Passive"] };
            var gongFa = new CultivationDefine
            {
                ID = id,
                DisplayName = card.DisplayName,
                PathType = path,
                BackpackLevels = [.. levels]
            };

            // 通过正式索引和装配入口建立引用，同时让夹具自己提供卡牌及功法定义。
            CardDefineMgr.Instance.AddDefine(card, nameof(BackpackModelTests));
            CultivationDefineMgr.Instance.AddDefine(gongFa, nameof(BackpackModelTests));
            return gongFa;
        }
        public static Card Place(Npc npc, string definition, int x, int y)
        {
            var card = npc.GainCard(definition);
            npc.PlaceBackpackCardInternal(card.Id, x, y);
            return card;
        }
        private static CombatNpc Snapshot(Npc npc)
        {
            var combat = CombatNpc.CreateCombatNpc(npc);
            combat.InitDeck();
            return combat;
        }
        private static CombatCard Find(CombatNpc npc, Card card) => npc.GetField().Single(c => c.Id == card.Id);

        public static void Run()
        {
            _assertions = 0;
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

        private static void RotatedPlacements()
        {
            var initial = new List<BackpackCell> { new(0, 0), new(0, 1), new(1, 1) };
            var expansion = new[] { new BackpackCell(-1, 0) };
            Check(BackpackCoordinates.Rotate(initial, initial, BackpackRotation.Clockwise90).SequenceEqual([new(1, 0), new(0, 0), new(0, 1)]),
                "L 形顺时针旋转保留每个格的身份与缺角");
            Check(BackpackCoordinates.Rotate([new(0, 0)], expansion, BackpackRotation.Clockwise90).Single() == new BackpackCell(0, -1),
                "单格本体的扩展格与本体同轴旋转");
            var rotated = initial;
            for (int step = 0; step < 4; step++)
                rotated = BackpackCoordinates.Rotate(rotated, rotated, BackpackRotation.Clockwise90);
            Check(rotated.SequenceEqual(initial), "四次旋转恢复初始形状和抓取格身份");

            var main = new BackpackLevelDefine { Width = 3, Height = 3 };
            BackpackPosition[] sides = [new(2, 3), new(3, 2), new(4, 3), new(3, 4)];
            BackpackCell[] outside = [new(0, 2), new(2, 0), new(4, 2), new(2, 4)];
            for (int rotation = 0; rotation < sides.Length; rotation++)
            {
                var joined = NpcSystemBackpack.JoinVitalItem(main, new(1, 1), sides[rotation], [new(0, 0)],
                    BackpackCoordinates.Rotate([new(0, 0)], expansion, (BackpackRotation)rotation));
                Check(joined?.Expansion.Single() == outside[rotation], "本命物旋转后适配主包四边");
            }

            foreach (var rotation in Enum.GetValues<BackpackRotation>())
            {
                var entry = new InitCardPlacement { Key = "rotated", Value = new(2, 2), Rotation = rotation };
                var json = System.Text.Json.JsonSerializer.Serialize(entry);
                var restored = System.Text.Json.JsonSerializer.Deserialize<InitCardPlacement>(json);
                Check(restored.Rotation == rotation, "模板摆放的四档枚举均可往返");
            }
            Check(new InitCardPlacement().Rotation == BackpackRotation.None, "模板缺省朝向为不旋转");
            Reject(() => BackpackCoordinates.Rotate(initial, initial, (BackpackRotation)4), "非法摆放朝向");

            var npc = CreateNpc();
            var horizontal = npc.GainCard("bp_charge");
            var vertical = npc.GainCard("bp_charge");
            npc.PlaceBackpackCard(horizontal.Id, 2, 2, BackpackRotation.Clockwise90);
            npc.PlaceBackpackCard(vertical.Id, 5, 2);
            var layout = npc.GetBackpackSnapshot();
            var placed = layout.PlacedCards.Single(entry => entry.CardId == vertical.Id);
            Check(placed.Rotation == BackpackRotation.None && placed.OccupiedCells.SequenceEqual([new(4, 1), new(4, 2), new(4, 3)]),
                "竖放保存朝向与实际占格");
            Check(layout.GetRotation(horizontal.Id) == BackpackRotation.Clockwise90, "同定义横放与竖放互不影响");
            Reject(() => npc.PlaceBackpackCard(vertical.Id, 5, 2, BackpackRotation.Clockwise90), "旋转后越界");
            var battle = Snapshot(npc);
            Check(battle.Backpack.GetCardRotation(vertical.Id) == BackpackRotation.None &&
                battle.Backpack.GetCardCells(vertical.Id).SequenceEqual(placed.OccupiedCells),
                "战斗使用最终朝向和占格");
            placed.OccupiedCells.Clear();
            Check(npc.GetBackpackPlacements()[vertical.Id].Count == 3, "快照占格深复制");
            var wound = npc.GainCard("bp_wound_wide");
            npc.PlaceBackpackCard(wound.Id, 6, 2, BackpackRotation.Clockwise90);
            Reject(() => npc.PlaceBackpackCard(wound.Id, 6, 2, BackpackRotation.Clockwise270), "固定卡锁住朝向，即使两档实际格相同");
            Check(npc.GetBackpackSnapshot().GetRotation(wound.Id) == BackpackRotation.Clockwise90, "固定卡首次落位可选朝向");
        }

        private static void RotatedCombatPlacement()
        {
            var world = CreateNpc();
            var source = world.GainCard("bp_charge");
            source.BaseData.Shape = BackpackCoordinates.HorizontalShape(3);
            world.PlaceBackpackCard(source.Id, 2, 2, BackpackRotation.Clockwise90);
            var blocker = Place(world, "bp_focus", 3, 1);
            var scene = new CombatScene();
            scene.Init(734, [(world, CombatTeam.TeamA), (CreateNpc(), CombatTeam.TeamB)], 100);
            try
            {
                scene.PreStart();
                scene.Start();
                var combat = scene.GetCombatants()[world.Id];
                Check(!combat.Backpack.IsCardCompleteAt(source.Id, new(1, 1)) &&
                    combat.Backpack.IsCardCompleteAt(source.Id, new(1, 3)), "竖放的末格跨到下一行");
                Check(combat.SlideCombatCard(Find(combat, source), CombatCardSlideType.Right), "旋转后的卡可以平移");
                var layout = combat.Backpack.GetLayoutSnapshot();
                var moved = layout.PlacedCards.Single(entry => entry.CardId == source.Id);
                Check(moved.Rotation == BackpackRotation.Clockwise90 && moved.Position == new BackpackPosition(3, 2) &&
                    moved.OccupiedCells.SequenceEqual([new(2, 1), new(2, 2), new(2, 3)]),
                    "平移只改变本场实际格，朝向保持竖放");
                Check(combat.Backpack.CardAt(new(1, 1)) == null && combat.Backpack.CardAt(new(2, 1)) == source.Id &&
                    combat.Backpack.CardAt(new(3, 1)) == blocker.Id &&
                    world.GetBackpackCardPosition(source.Id) == new BackpackPosition(2, 2), "战中邻接与战前摆放各自使用实际格");

                var auto = combat.Backpack.FindPlacement(source, true);
                Check(auto.Count == 3 && auto.Select(cell => cell.Y).Distinct().Count() == 1, "自动寻位采用初始横条");
            }
            finally { scene.Cleanup(); }
        }

        private static void Layouts()
        {
            var missing = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "geometry-test", InitStat = new() { ["QiXue"] = 10, ["TiPo"] = 10, ["QiGan"] = 10, ["LingJi"] = 10, ["ShenShi"] = 10, ["WuXing"] = 10, ["JiYuan"] = 10, ["MeiLi"] = 10 } });
            Check(CombatNpc.CreateCombatNpc(missing) == null, "没有主功法时不创建战斗角色");
            var a = CreateNpc(nextLevel: new BackpackLevelDefine { Level = 2, Width = 8, Height = 5, MainCardCells = [new(1, 0)] });
            var b = CreateNpc(8, 3);
            var validation = new NpcBackpackValidation();
            var da = a.GetBackpackSnapshot().ToLevelDefinition();
            var db = b.GetBackpackSnapshot().ToLevelDefinition();
            Check(da.Width == 6 && da.Height == 5 && da.GetValidCells().Count == 30, "宽6高5");
            Check(db.Width == 8 && db.Height == 3 && db.GetValidCells().Count == 24, "宽8高3");
            var main = a.GetCombatCardSnapshot().MainGongFaCardId.Value;
            Reject(() => a.PlaceBackpackCardInternal(main, 1, 0), "移动主功法");
            Reject(() => a.AssignToReserve(main), "候补主功法");
            Reject(() => a.UnassignCard(main), "取消主功法");
            var card = Place(a, "bp_charge", 2, 1);
            Check(a.GetFieldSize() == 4, "三格卡占三SP，主卡占一SP");
            Reject(() => a.PlaceBackpackCardInternal(card.Id, 0, 0), "覆盖主功法");
            Reject(() => a.PlaceBackpackCardInternal(card.Id, 5, 4), "越界");
            var other = Place(a, "bp_attack", 1, 1);
            Reject(() => a.PlaceBackpackCardInternal(other.Id, 2, 1), "重叠");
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
            var clonedCards = a.GetCombatCardSnapshot();
            clonedCards.Field.Clear();
            Check(a.GetBackpackPlacements()[card.Id].Count == 3 && a.GetFieldIds().Count == 4, "布局及选择标记分别深拷贝");
            var duplicate = a.GetCombatCardSnapshot();
            duplicate.Field.Add(card.Id);
            Check(!validation.ValidatePlacements(a.GetBackpackSnapshot(), duplicate).Success, "重复Field");
            var duplicateLayout = a.GetBackpackSnapshot();
            duplicateLayout.PlacedCards.Add(duplicateLayout.PlacedCards.Single(entry => entry.CardId == card.Id).Clone());
            Check(!validation.ValidatePlacements(duplicateLayout, a.GetCombatCardSnapshot()).Success, "重复摆放条目");
            duplicateLayout = a.GetBackpackSnapshot();
            duplicateLayout.PlacedCards.Single(entry => entry.CardId == main).Position = new(4, 1);
            Check(!validation.ValidatePlacements(duplicateLayout, a.GetCombatCardSnapshot()).Success, "篡改主功法固定位置");
            a.SelectMainGongFa(main, 2);
            Check(a.ValidateBackpackLayout().Success && a.GetBackpackSnapshot().Width == 8 &&
                a.GetBackpackPlacements()[main][0] == new BackpackCell(1, 0), "等级更新空间与固定格");
            var badDefinition = da.Clone();
            badDefinition.MainCardCells.Add(new(0, 0));
            Reject(() => badDefinition.GetValidCells(), "固定格重复");
            var badShape = CombatCard.CreateFromData(card);
            badShape.BaseData.Shape.RemoveAt(0);
            Reject(() => NpcSystemCard.ValidateCard(badShape), "实例的空形状或非归零形状非法");
            badShape = CombatCard.CreateFromData(card);
            badShape.BaseData.ManaCost[ElementType.Jin] = 2;
            NpcSystemCard.ValidateCard(badShape);
            badShape.BaseData.ManaCost[ElementType.Jin] = 0;
            Reject(() => NpcSystemCard.ValidateCard(badShape), "主动卡费用分量必须为正");
            var mismatchedMain = CreateNpc();
            var mainCard = mismatchedMain.GetAllCards().Single(c => c.Id == mismatchedMain.GetCombatCardSnapshot().MainGongFaCardId);
            mainCard.BaseData.Shape = [new(0, 0), new(1, 0)];
            Check(!mismatchedMain.ValidateBackpackLayout().Success, "固定主卡位置与本体形状不符");
            var highSp = CreateNpc(8, 3);
            highSp.Stats.SetBase("SpMax", 100);
            var scene = new CombatScene();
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
            var card = Place(world, "bp_charge", 2, 0);
            var a = Snapshot(world);
            var b = Snapshot(world);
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
            Reject(() => a.Backpack.PlaceMana(new(1, 0), ElementType.Jin), "直接落点同样拒绝尘格");
            Reject(() => a.Backpack.PlaceMana(new(0, 0), ElementType.Jin), "灵元覆盖主卡");
            Reject(() => a.Backpack.PlaceMana(new(5, 4), ElementType.Jin), "灵元覆盖旧灵元");
            Check(!a.Backpack.IsCardCompleteAt(card.Id, new(2, 1)) && a.Backpack.IsCardCompleteAt(card.Id, new(2, 2)), "最后占格决定扫描完整");
            ca.BaseData.Keywords.Add("test-only");
            ca.BaseData.ManaCost[ElementType.Jin] = 1;
            ca.BaseData.Shape.Clear();
            Check(!card.GetKeywords().Contains("test-only") && !cb.GetKeywords().Contains("test-only") && card.GetManaCost()[ElementType.Jin] == 3 && cb.BaseData.Shape.Count == 3, "CardBaseData私有");
            var beforeInit = CombatNpc.CreateCombatNpc(world);
            card.BaseData.Keywords.Add("world-later");
            world.AssignToReserve(card.Id);
            beforeInit.InitDeck();
            Check(Find(beforeInit, card).BaseData.Shape.Count == 3 && !Find(beforeInit, card).GetKeywords().Contains("world-later"), "创建时快照不受后续世界变更影响");
            var clockSource = CreateNpc(8, 3);
            Check(TryCreateBackpack(clockSource.GetBackpackSnapshot(), clockSource.GetCombatCardSnapshot(), out var shortClock).Success,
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
            other.Backpack.PlaceMana(source, ElementType.Huo);
            Check(other.Backpack.AssignManaAt(source, other.GetField()) == null, "缺灵但元素不匹配不接收");
            // 策略改由背包实例持有，查询和实际分配必须共用替换后的距离函数。
            other.Backpack.ManaTargetDistance = (_, cells) => cells[0].X == 3 ? 0 : 10;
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
            var scene = new CombatScene();
            scene.Init(734, [(world, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], 100);
            try
            {
                scene.PreStart(); scene.Start();
                var npc = scene.GetCombatants()[world.Id];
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
                npc.RemoveCombatCard(card); npc.DealFieldChange();
                Check(card.LitCount == 0 && !npc.Backpack.Placements.ContainsKey(card.Id), "离场同时清空蓄灵并释放占格");
                var rejectedCell = npc.Backpack.EmptyCells()[0];
                npc.Backpack.PlaceMana(rejectedCell, ElementType.Huo);
                Check(!npc.Backpack.TryAssign(rejectedCell, card) && npc.Backpack.Mana.ContainsKey(rejectedCell), "离场卡不能接收格上灵元");
                npc.AddCombatCard(card); npc.DealFieldChange();
                Check(card.LitCount == 0 && npc.Backpack.Placements.ContainsKey(card.Id), "重新入场从空蓄灵开始");
                Assign(ElementType.Huo);
                Check(card.LitCount == 1 && !card.HasActivationResources(), "重新入场按本卡需求重新蓄灵");
            }
            finally { scene.Cleanup(); }
        }

        private static CombatScene Scene(int ticks = 3)
        {
            var scene = new CombatScene();
            scene.Init(12345, [(CreateNpc(), CombatTeam.TeamA), (CreateNpc(8, 3), CombatTeam.TeamB)], ticks);
            return scene;
        }

        private static void LuaFixtures()
        {
            foreach (var definition in new[] { "bp_attack", "bp_charge", "bp_guard", "bp_focus" })
            {
                var world = CreateNpc();
                world.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, "scan-test"));
                var worldCard = Place(world, definition, 2, 0);
                var scene = new CombatScene();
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
                a.GetField()[0].GetKeywords().Add("Zhan");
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
