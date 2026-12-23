using UnityWorld.Core;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests
{
    /// <summary>正式数据、重复实例、坐标和装配事务验收。</summary>
    public static partial class TemplateBackpackTests
    {
        private static int _assertions;
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };
        private static void Check(bool value, string detail)
        {
            _assertions++;
            if (!value) throw new InvalidOperationException("模板背包断言失败：" + detail);
        }
        private static NpcDefine Copy(NpcDefine definition) => JsonSerializer.Deserialize<NpcDefine>(JsonSerializer.Serialize(definition, JsonOptions), JsonOptions)!;
        private static NpcDefine Basic() => new()
        {
            ID = "template-contract", MainGongFaId = "jin_fa",
            InitStat = new() { ["ShenShi"] = 12, ["QiXue"] = 10, ["QiGan"] = 20, ["TiPo"] = 10 },
            InitGongFa = [new() { DefineId = "jin_fa", CurrentPoint = 100, PlacementIndex = 1 }],
            InitCardPlacements = [new() { Key = "jin_fa", Value = new(3, 3) }, new() { Key = "card_jin_slash", Value = new(1, 1) }, new() { Key = "card_jin_slash", Value = new(1, 2) }]
        };

        public static void Run()
        {
            _assertions = 0;
            // 配置诊断与属性预览在 tools/template-editor 中验证，此处只覆盖后端装配。
            DiagonalEquipment();
            CoordinatesAndShapes();
            ConfiguredShapes();
            ConfiguredShapeBattle();
            InstanceAndSnapshotIsolation();
            GeneratedAndPlayerCardSources();
            GlobalInitialTraitCounts();
            PersonalityTraitsPreserveOriginalValues();
            TraitAppearanceUsesBaseLook();
            TraitCardUsesNormalRemoval();
            RejectAndRollback();
            PracticeSelection();
            FormalTemplates();
            PathModifiers();
            MartialPlacement();
            VitalItemLayouts();
            CultivationRewardTests.Run();
            Console.WriteLine($"TEMPLATE_BACKPACK_TESTS_OK assertions={_assertions}");
        }

        private static void PracticeSelection()
        {
            var manager = NpcMgr.Instance;
            var template = Basic();
            template.InitCardPlacements.Insert(0, new() { Key = "mu_fa", Value = new(2, 1) });
            template.InitGongFa[0] = new() { DefineId = "jin_fa", CurrentPoint = 100, PlacementIndex = 2 };
            var npc = manager.Assemble(template);
            try
            {
                Check(npc.GetNowGongFaData()?.DefineId == "jin_fa" && npc.GetAllCards().Count == 4,
                    "模板按显式主功法补选，与功法列表顺序无关，初始卡不重复发放");
                var gold = npc.GetNowGongFaData();
                var wood = npc.GetAllSlots().Single(method => method.DefineId == "mu_fa");
                Check(npc.TrySetPracticeGongFa(null), "清空修炼选择");
                ExpectInvalid(() => npc.SelectMainGongFa(int.MaxValue), "无效主功法无法设置");
                Check(npc.GetNowGongFaData() == null, "正式换装失败保留空选择");
                npc.SelectMainGongFa(gold.Id);
                Check(npc.GetNowGongFaData() == gold, "正式设置主功法补选空列表");
                Check(npc.TrySetPracticeGongFa(wood.Id), "改练副功法");
                npc.SelectMainGongFa(gold.Id);
                Check(npc.GetNowGongFaData() == wood, "正式设置主功法保留已有修炼选择");
            }
            finally { manager.Remove(npc.Id); }
        }

        private static void ConfiguredShapes()
        {
            var defaultLayout = new CultivationDefine { ID = "default-layout", ScanMode = BackpackScanMode.TopDown }.GetBackpackDefinition(1);
            Check(defaultLayout.GetValidCells().Count == 25 && defaultLayout.MainCardCells.SequenceEqual([new(2, 2)]), "功法默认 5×5");
            var second = new BackpackLevelDefine { Level = 2, Width = 6, Height = 4, MainCardCells = [new(1, 1)] };
            var cultivation = new CultivationDefine { ID = "rectangle-layout", ScanMode = BackpackScanMode.LeftToRight, BackpackLevels = [defaultLayout, second] };
            var layout = cultivation.GetBackpackDefinition(2);
            Check(layout.GetValidCells().Count == 24 && layout.MainCardCells.SequenceEqual([new(1, 1)]), "指定等级提供矩形与固定格");
            second.ValidCells = second.GetValidCells().Where(cell => cell != new BackpackCell(0, 0)).ToList();
            ExpectInvalid(() => cultivation.GetBackpackDefinition(2), "正式矩形拒绝缺口", "rectangle-layout", "2");

            foreach (var (id, size) in new[] { ("L3", 3), ("Square4", 4), ("L5", 5) })
            {
                var card = JsonSerializer.Deserialize<CardDefine>($$"""
                    { "ID": "shape-{{id}}", "SizeShape": "{{id}}", "keywords": ["Passive"] }
                    """, JsonOptions)!;
                var instance = CardMgr.Instance.InstantiateFromDefine(card);
                Check(instance.GetSize() == size && instance.BaseData.Shape.SequenceEqual(ShapeDefineMgr.Instance.Get(id).Cells),
                    $"正式 {id} 配置解析为独立占格并计入 Size");
                NpcSystemCard.ValidateCard(instance);
                if (id == "L3")
                {
                    var copy = instance.CreateDataSnapshot();
                    copy.BaseData.ExpansionCells.Add(new(0, 0));
                    ExpectInvalid(() => NpcSystemCard.ValidateCard(copy), "快照中扩展不得覆盖本体", "L3", "扩展格");
                    copy.BaseData.Shape.Clear();
                    Check(instance.BaseData.ExpansionCells.Count == 3 && instance.BaseData.ExpansionCells.Contains(new(0, -1))
                        && instance.GetSize() == 3, "负偏移保留，快照的本体和扩展均与实例隔离");
                }
                instance.BaseData.Shape.Clear();
                instance.BaseData.ExpansionCells.Clear();
                Check(instance.GetSize() == 0 && card.GetShape(out var extra).Count == size &&
                    extra.Count == (id == "L3" ? 3 : 0), "实例占格独立派生，修改实例不污染定义");
                CardMgr.Instance.UnregisterCard(instance.Id);
            }

            var invalid = JsonSerializer.Deserialize<CardDefine>("""{"ID":"invalid-shape"}""", JsonOptions)!;
            ExpectInvalid(() => invalid.GetShape(), "没有配置形状引用被拒绝", "invalid-shape", "SizeShape");
            invalid.SizeShape = "missing-shape";
            ExpectInvalid(() => invalid.GetShape(), "未知形状被拒绝", "invalid-shape", "missing-shape");
            ExpectInvalid(() => invalid.GetShape(id => new ShapeDefine { ID = id, Cells = [] }),
                "空形状被拒绝", "missing-shape", "本体格");
            ExpectInvalid(() => invalid.GetShape(id => new ShapeDefine { ID = id, Cells = [new(0, 0), new(0, 0), new(1, 0)] }),
                "重复格子被拒绝", "missing-shape");
            ExpectInvalid(() => invalid.GetShape(id => new ShapeDefine { ID = id, Cells = [new(1, 0)] }),
                "未归零的形状被拒绝", "missing-shape", "归零");
            ExpectInvalid(() => invalid.GetShape(id => new ShapeDefine
                { ID = id, Cells = [new(0, 0)], ExpansionCells = [new(0, -1), new(0, -1)] }),
                "重复扩展格被拒绝", "missing-shape", "扩展格");

            var file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, """[{"ID":"duplicate"},{"ID":"duplicate"}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "重复形状 ID 被拒绝", "duplicate");
                File.WriteAllText(file, """[{"ID":"empty","Cells":[]}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "加载拒绝空本体", "empty", "本体格");
                File.WriteAllText(file, """[{"ID":"repeat","Cells":[{"X":0,"Y":0},{"X":0,"Y":0}]}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "加载拒绝重复本体", "repeat", "重复");
                File.WriteAllText(file, """[{"ID":"overlap","Cells":[{"X":0,"Y":0}],"ExpansionCells":[{"X":0,"Y":0}]}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "加载拒绝本体与扩展重叠", "overlap", "扩展格");
                File.WriteAllText(file, """[{"ID":"corner","Cells":[{"X":1,"Y":0},{"X":0,"Y":1}],"ExpansionCells":[{"X":0,"Y":-1}]}]""");
                ShapeDefineMgr.Instance.Load(file);
                var corner = new CardDefine { ID = "corner-test", SizeShape = "corner" };
                Check(corner.GetShape(out var expansion).SequenceEqual([new(1, 0), new(0, 1)]) &&
                    expansion.Single() == new BackpackCell(0, -1), "本体允许空角，扩展不单独归零");
            }
            finally
            {
                File.Delete(file);
                ShapeDefineMgr.Instance.Load();
            }
        }

        private static void ConfiguredShapeBattle()
        {
            var card = CardDefineMgr.Instance.Get("card_jin_slash");
            var old = (card.SizeShape, card.ManaCost);
            var template = Basic();
            template.InitCardPlacements = [new() { Key = "jin_fa", Value = new(3, 3) }, new() { Key = card.ID, Value = new(2, 1) }];
            try
            {
                card.ManaCost = new() { ["Jin"] = 3 };
                card.SizeShape = "bad-reference";
                ExpectInvalid(() => NpcMgr.Instance.Assemble(template), "卡形引用无效时停止装配", card.ID, "bad-reference");
                card.SizeShape = "L3";
                template.InitCardPlacements[1].Value = new(5, 1);
                Check(NpcMgr.Instance.Assemble(template) == null, "模板装配拒绝异形越界");
                template.InitCardPlacements[1].Value = new(2, 2);
                Check(NpcMgr.Instance.Assemble(template) == null, "模板装配拒绝异形覆盖主功法");
                template.InitCardPlacements[1].Value = new(2, 1);
                var npc = NpcMgr.Instance.Assemble(template);
                var opponent = BackpackModelTests.CreateNpc();
                var scene = new CombatScene();
                scene.Init(7481, [(npc, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], 100);
                try
                {
                    scene.PreStart();
                    scene.Start();
                    var owner = scene.GetCombatants()[npc.Id];
                    var attack = owner.GetField().Single(c => c.DefineId == card.ID);
                    Check(npc.GetFieldSize() == 4 && owner.Backpack.GetCardCells(attack.Id).SequenceEqual([new(1, 0), new(1, 1), new(2, 1)]),
                        "模板真实装配与战斗使用相同异形占格");
                    owner.Backpack.RemoveMana(int.MaxValue, null, scene.Soul);
                    var notch = new BackpackCell(2, 0);
                    owner.Backpack.PlaceMana(notch, ElementType.Jin);
                    Check(owner.Backpack.TryAssign(notch, attack), "异形缺角可容纳灵元");
                    for (int i = 0; i < 2; i++)
                    {
                        var cell = owner.Backpack.EmptyCells()[^1];
                        owner.Backpack.PlaceMana(cell, ElementType.Jin);
                        Check(owner.Backpack.TryAssign(cell, attack), "3格卡蓄满三枚灵元");
                    }
                    Check(owner.SlideCombatCard(attack, CombatCardSlideType.Right)
                        && owner.Backpack.GetCardCells(attack.Id).SequenceEqual([new(3, 0), new(3, 1), new(4, 1)]),
                        "整张 L 形按实际占格滑到矩形边缘");
                    for (int i = 0; i < 10; i++) scene.Tick();
                    Check(owner.PendingSlot == null, "跨行卡第一行不会发动");
                    for (int i = 0; i < 10; i++) scene.Tick();
                    Check(owner.PendingSlot?.SourceCard == attack, "跨行卡扫到第二行最后一格才发动");
                }
                finally { scene.Cleanup(); }
            }
            finally { (card.SizeShape, card.ManaCost) = old; }
        }

        private static void CoordinatesAndShapes()
        {
            var position = new BackpackCell(3, 0);
            var equipmentCell = position with { IsEquipCell = true };
            Check(position == equipmentCell && new HashSet<BackpackCell> { equipmentCell }.Contains(position),
                "卡形用同一坐标命中带装备标记的背包格");
            var layout = new NpcBackpackData { Cells = { [(equipmentCell.X, equipmentCell.Y)] = equipmentCell } };
            var snapshot = layout.Clone();
            snapshot.Cells[(3, 0)] = position;
            Check(layout.Cells[(3, 0)].IsEquipCell && !snapshot.Cells[(3, 0)].IsEquipCell,
                "编辑副本改格子标记时原背包保留其标记");
            Check(BackpackCoordinates.ToCell(new(1, 1)) == new BackpackCell(0, 0), "公开(1,1)转换");
            Check(BackpackCoordinates.ToPosition(new(4, 4)) == new BackpackPosition(5, 5), "公开(5,5)转换");
            var npc = NpcMgr.Instance.Assemble(Basic());
            var horizontal = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "size-three-geometry", SizeShape = "3", Keywords = ["Passive"] });
            npc.GainCard(horizontal);
            npc.PlaceBackpackCard(horizontal.Id, 2, 4);
            Check(npc.GetBackpackCardPosition(horizontal.Id) == new BackpackPosition(2, 4), "装配保存公开坐标");
            Check(horizontal.BaseData.Shape.SequenceEqual(new[] { new BackpackCell(0, 0), new(1, 0), new(2, 0) }), "三格横条定义");
            Check(npc.GetBackpackPlacements()[horizontal.Id].SequenceEqual(new[] { new BackpackCell(1, 3), new(2, 3), new(3, 3) }), "横条派生占格");
            var before = npc.GetBackpackPlacements()[horizontal.Id].ToList();
            ExpectInvalid(() => npc.PlaceBackpackCard(horizontal.Id, 4, 2), "越界");
            Check(npc.GetBackpackCardPosition(horizontal.Id) == new BackpackPosition(2, 4) && npc.GetBackpackPlacements()[horizontal.Id].SequenceEqual(before), "失败不修改装配与派生索引");
            ExpectInvalid(() => npc.PlaceBackpackCard(horizontal.Id, 0, 4), "公开零坐标");
            ExpectInvalid(() => npc.PlaceBackpackCard(horizontal.Id, 2, 3), "覆盖主功法");
            var one = npc.GainCard("card_jin_slash");
            npc.PlaceBackpackCard(one.Id, 5, 5);
            Check(npc.GetBackpackCardPosition(one.Id) == new BackpackPosition(5, 5), "右下角摆放");
            var corrupt = npc.GetBackpackSnapshot();
            corrupt.PlacedCards.Single(entry => entry.CardId == horizontal.Id).Position = new(4, 4);
            Check(!ValidationMgr.Instance!.Backpack.ValidatePlacements(corrupt, npc.GetCombatCardSnapshot()).Success, "非法候选位置");
            Check(npc.GetBackpackCardPosition(horizontal.Id) == new BackpackPosition(2, 4), "布局候选位置独立");
            int registered = CardMgr.Instance.Count;
            ExpectInvalid(() => CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "no-shape", Keywords = ["Passive"] }),
                "无形状引用的卡不能登记", "no-shape", "SizeShape");
            Check(CardMgr.Instance.Count == registered, "形状校验发生在实例登记之前");
            var missingMain = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "missing-main", SizeShape = "1", Keywords = ["Fixed"] });
            ExpectInvalid(() => NpcSystemCard.ValidateCard(missingMain), "装配时拒绝零 Main", "missing-main", "缺少 Main");
            int cardCount = CardMgr.Instance.Count;
            int itemCount = ItemMgr.Instance.Count;
            ExpectInvalid(() => CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "missing-item-define", SizeShape = "1", DisplayName = "缺定义的物品", Keywords = ["Passive", "Item"]
            }), "创建物品前必须有同 ID 的定义", "缺定义的物品", "missing-item-define", "ItemDefine");
            Check(CardMgr.Instance.Count == cardCount && ItemMgr.Instance.Count == itemCount, "缺定义时不会登记卡或物品");
            var twoMain = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "two-main", SizeShape = "1", Keywords = ["Active", "FaBao"] });
            ExpectInvalid(() => NpcSystemCard.ValidateCard(twoMain), "装配时拒绝多 Main", "two-main", "Active", "FaBao");
            var passive = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "passive-size-three", SizeShape = "3", Keywords = ["Passive"] });
            NpcSystemCard.ValidateCard(passive);
            Check(!passive.BaseData.HasActiveAbility && passive.GetManaCost().Count == 0, "纯被动不强制主动费用");
            var eventOnly = CardMgr.Instance.InstantiateFromDefine(new CardDefine { ID = "event-fee", SizeShape = "2", Keywords = ["FaBao"], ManaCost = new() { ["Jin"] = 1 } });
            NpcSystemCard.ValidateCard(eventOnly);
            eventOnly.GetManaCost().Clear();
            ExpectInvalid(() => NpcSystemCard.ValidateCard(eventOnly), "主动卡费用不能为空");
            var badCost = CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "bad-key", SizeShape = "1", Keywords = ["FaBao"], ManaCost = new() { ["None"] = 1, ["Hou"] = 1 }
            });
            npc.GainCard(badCost);
            ExpectInvalid(() => npc.PlaceBackpackCardInternal(badCost.Id, 0, 1), "摆卡时报告未知费用键", "bad-key", "Hou");
            npc.RemoveCard(badCost);
        }

        private static void InstanceAndSnapshotIsolation()
        {
            var definition = Basic();
            var roundtrip = Copy(definition);
            Check(roundtrip.InitCardPlacements.Count == 3 && roundtrip.InitCardPlacements[1].Key == roundtrip.InitCardPlacements[2].Key, "JSON列表保留重复key");
            var a = NpcMgr.Instance.Assemble(roundtrip);
            var b = NpcMgr.Instance.Assemble(roundtrip);
            var duplicates = a.GetAllCards().Where(c => c.DefineId == "card_jin_slash").ToArray();
            Check(duplicates.Length == 2 && duplicates[0].Id != duplicates[1].Id, "同定义独立实例");
            Check(a.GetBackpackCardPosition(duplicates[0].Id) == new BackpackPosition(1, 1) && a.GetBackpackCardPosition(duplicates[1].Id) == new BackpackPosition(1, 2), "重复key独立位置");
            var sa = CombatNpc.CreateCombatNpc(a); sa.InitDeck();
            var sb = CombatNpc.CreateCombatNpc(a); sb.InitDeck();
            var ca = sa.GetField().Single(c => c.Id == duplicates[0].Id);
            var cb = sb.GetField().Single(c => c.Id == duplicates[0].Id);
            var privateLayout = sa.Backpack.GetLayoutSnapshot();
            privateLayout.PlacedCards.Single(entry => entry.CardId == ca.Id).Position = new(5, 5);
            Check(sb.Backpack.GetCardPosition(cb.Id) == new BackpackPosition(1, 1) && a.GetBackpackCardPosition(duplicates[0].Id) == new BackpackPosition(1, 1), "同源战斗布局快照独立");
            a.PlaceBackpackCard(duplicates[0].Id, 5, 1);
            Check(b.GetBackpackCardPosition(b.GetAllCards()[1].Id) == new BackpackPosition(1, 1) && definition.InitCardPlacements[1].Value == new BackpackPosition(1, 1), "装配不改其他NPC或模板");
            var manaCell = sa.Backpack.EmptyCells()[0];
            sa.Backpack.PlaceMana(manaCell, ElementType.Jin); sa.Backpack.TryAssign(manaCell, ca);
            Check(ca.LitCount == 1 && cb.LitCount == 0 && sa.GetField().Single(c => c.Id == duplicates[1].Id).LitCount == 0, "重复实例及同源战斗点亮隔离");
        }

        private static void GeneratedAndPlayerCardSources()
        {
            var generated = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "generated-no-template", InitGongFa = [new() { DefineId = "jin_fa", CurrentPoint = 25 }] });
            Check(generated.GetAllCards().Count(c => c.DefineId == "jin_fa") == 1 && generated.GetAllCards().Any(c => c.DefineId == "card_jin_slash"), "非模板功法解锁发牌保留");
            var player = NpcMgr.Instance.AssembleGenerated(new NpcDefine { ID = "player-no-template" }, NpcAssemblySource.Player);
            CultivationMgr.Instance.AddCultivation(player, "jin_fa", 25);
            var book = player.GetAllSlots().Single(s => s.DefineId == "jin_fa");
            var rewards = book.GetRewards()!;
            Check(rewards.GetCandidates(0).SequenceEqual(["card_jin_slash"]) && rewards.GetSelected(0) == null &&
                !player.GetAllCards().Any(c => c.DefineId == "card_jin_slash"), "玩家获得功法时保留固定奖励待领");
            Check(book.TryClaimReward(player, 0, "card_jin_slash") &&
                player.GetAllCards().Count(c => c.DefineId == "card_jin_slash") == 1, "玩家领取后获得一张固定卡");
            var equipped = generated.GainEquip("card_fabao_jian", "long_sword"); generated.EquipFaBao(equipped.Id); generated.AssignAllToField();
            generated.EquipFaBao(equipped.Id);
            Check(generated.GetAllCards().Count(c => c.Id != equipped.Id && c.ParentCardId == equipped.Id) == equipped.GetEquip().FormList.Count,
                "非模板装备重复装配只复用本件装备的自带招式");
        }

        private static void RejectAndRollback()
        {
            foreach (var scenario in new (string Name, Action<NpcDefine> Change)[]
            {
                ("缺主功法", d => d.MainGongFaId = ""),
                ("主功法无实例", d => d.MainGongFaId = "Ling_XuanYan"),
                ("主功法多实例", d => d.InitCardPlacements.Add(new() { Key = "jin_fa", Value = new(5, 5) })),
                ("主功法错位", d => d.InitCardPlacements[0].Value = new(1, 5)),
                ("缺坐标", d => d.InitCardPlacements[1].Value = null),
                ("缺定义", d => d.InitCardPlacements[1].Key = "does-not-exist"),
                ("重叠", d => d.InitCardPlacements[1].Value = new(3, 3)),
                ("越界", d => d.InitCardPlacements[1].Value = new(6, 2)),
                ("SP不足", d => d.InitStat["ShenShi"] = 2),
                ("SP超空间", d => d.InitStat["ShenShi"] = 26),
                ("绑定歧义", d => d.InitEquip.Add(new() { CardID = "card_jin_slash", EquipID = "long_sword" })),
                ("绑定序号错误", d => d.InitEquip.Add(new() { CardID = "card_jin_slash", EquipID = "long_sword", PlacementIndex = 1 })),
                ("绑定成功后布局失败", d => { d.InitEquip.Add(new() { CardID = "card_jin_slash", EquipID = "long_sword", PlacementIndex = 2 }); d.InitCardPlacements[2].Value = new(1, 1); })
            })
            {
                var bad = Basic(); scenario.Change(bad);
                var cardIds = CardMgr.Instance.GetAll().Select(c => c.Id).ToHashSet();
                var gongIds = GongFaMgr.Instance.GetAll().Select(c => c.Id).ToHashSet();
                var equipIds = EquipMgr.Instance.GetAll().Select(c => c.Id).ToHashSet();
                var npcIds = NpcMgr.Instance.GetAll().Select(c => c.Id).ToHashSet();
                var registrations = RegistrationCounts();
                Npc result = null;
                try { result = NpcMgr.Instance.Assemble(bad); }
                // 缺定义和无效绑定直接传播原异常，这里只核对装配结果和注册清理。
                catch (InvalidOperationException) { }
                catch (NullReferenceException) when (bad.MainGongFaId.Length == 0 ||
                    bad.InitCardPlacements.Any(entry => !CardDefineMgr.Instance.Contains(entry.Key))) { }
                Check(result == null, "应拒绝 " + scenario.Name);
                Check(cardIds.SetEquals(CardMgr.Instance.GetAll().Select(c => c.Id)) && gongIds.SetEquals(GongFaMgr.Instance.GetAll().Select(c => c.Id)) && equipIds.SetEquals(EquipMgr.Instance.GetAll().Select(c => c.Id)) && npcIds.SetEquals(NpcMgr.Instance.GetAll().Select(c => c.Id)), scenario.Name + "撤销全部全局注册");
                Check(registrations.SequenceEqual(RegistrationCounts()), scenario.Name + "撤销全部NPC和Card子系统注册");
            }
        }

        private static int[] RegistrationCounts() => [NpcMgr.Instance.BioSystem.RegisteredCount, NpcMgr.Instance.CardSystem.RegisteredCount,
            NpcMgr.Instance.CultivationSystem.RegisteredCount, NpcMgr.Instance.PositionSystem.RegisteredCount,
            NpcMgr.Instance.TraitSystem.RegisteredCount, NpcMgr.Instance.PersonalitySystem.RegisteredCount,
            NpcMgr.Instance.BehaviorSystem.RegisteredCount, CardMgr.Instance.DataSystem.RegisteredCount,
            CardMgr.Instance.GongFaSystem.RegisteredCount, CardMgr.Instance.EquipSystem.RegisteredCount, CardMgr.Instance.ItemSystem.RegisteredCount];

        private static void FormalTemplates()
        {
            Check(CardDefineMgr.Instance.GetAll().All(c => c.GetShape().Count > 0), "所有正式卡引用有效的非空本体形状");
            foreach (var definition in NpcDefineMgr.Instance.GetAll())
            {
                var npc = NpcMgr.Instance.Assemble(definition);
                var layout = npc.GetBackpackSnapshot().ToLevelDefinition();
                var expectedLayout = CultivationDefineMgr.Instance.Get(definition.MainGongFaId).GetBackpackDefinition(1);
                Check(layout.Width == expectedLayout.Width && layout.Height == expectedLayout.Height &&
                    layout.GetValidCells().ToHashSet().SetEquals(expectedLayout.GetValidCells()), definition.ID + "装配空间符合主功法配置");
                Check(npc.GetAllCards().Count == definition.InitCardPlacements.Count && npc.GetReserveIds().Count == 0, definition.ID + "仅显式卡上场");
                var combat = CombatNpc.CreateCombatNpc(npc); combat.InitDeck();
                Check(combat.Backpack.Width == expectedLayout.Width && combat.Backpack.Height == expectedLayout.Height &&
                    combat.Backpack.GetCardCells(combat.Backpack.MainCardId).ToHashSet().SetEquals(expectedLayout.MainCardCells),
                    definition.ID + "战斗空间和主功法占格符合配置");
                Check(combat.GetField().Count == definition.InitCardPlacements.Count, definition.ID + "无需辅助布置的真实战斗快照");
                if (definition.ID == "test_npc_a")
                {
                    var sword = combat.GetField().Single(c => c.DefineId == "card_fabao_jian");
                    var forms = combat.GetField().Where(c => c.Id != sword.Id && c.ParentCardId == sword.Id).ToArray();
                    var requiredForms = EquipDefineMgr.Instance.Get("long_sword").FormListBase;
                    Check(forms.Select(c => c.DefineId).OrderBy(id => id, StringComparer.Ordinal)
                        .SequenceEqual(requiredForms.OrderBy(id => id, StringComparer.Ordinal)), "示例武修的长剑招式全部绑定到同一装备实例");
                }
                var free = combat.Backpack.EmptyCells().ToHashSet();
                Check(free.Any(c => free.Contains(new(c.X + 1, c.Y))), definition.ID + "保留完整两格伤口位置");
                Console.WriteLine($"TEMPLATE_LAYOUT_OK id={definition.ID} cards={npc.GetAllCards().Count} sp={npc.GetFieldSize()}/{npc.GetSpMax()} cells={layout.GetValidCells().Count}");
            }
        }

        private static void PathModifiers()
        {
            var manager = NpcMgr.Instance;
            var warrior = manager.Assemble(NpcDefineMgr.Instance.Get("test_npc_a"));
            var spirit = manager.Assemble(Basic());
            var wolf = manager.Assemble(NpcDefineMgr.Instance.Get("monster_wolf_0"));
            Check(warrior.GetPath() == PracticePath.Wu && spirit.GetPath() == PracticePath.Ling &&
                wolf.GetPath() == PracticePath.None, "修炼侧读取背包道途，灰狼走公共规则");
            Check(warrior.HasTrait("PracticePath_Wu") && spirit.HasTrait("PracticePath_Ling") &&
                !wolf.HasTrait("PracticePath_Wu") && !wolf.HasTrait("PracticePath_Ling") && !wolf.HasTrait("PracticePath_Hun"),
                "模板装配按背包道途授予对应 Trait");
            Check(CombatNpc.CreateCombatNpc(warrior).GetStat("ManaDrawCost") == 3 &&
                CombatNpc.CreateCombatNpc(wolf).GetStat("ManaDrawCost") == 3 &&
                CombatNpc.CreateCombatNpc(spirit).GetStat("ManaDrawCost") == 6, "灵修常驻 Trait 随角色属性进入战斗");
            var method = spirit.GainCard("wu_stone_body");
            GongFaMgr.Instance.InstantiateFromDefine(method.Id, CultivationDefineMgr.Instance.Get(method.DefineId));
            CultivationMgr.Instance.AddCultivation(spirit, method.DefineId, 1);
            Check(CultivationMgr.Instance.SwitchCultivation(spirit, method.DefineId) &&
                spirit.GetPath() == PracticePath.Ling, "切换正在修炼的功法不改道途");
            var martialTrait = TraitDefineMgr.Instance.Get("PracticePath_Wu");
            int duration = martialTrait.DurationWeeks;
            try
            {
                martialTrait.DurationWeeks = 0;
                ExpectInvalid(() => manager.Assemble(NpcDefineMgr.Instance.Get("test_npc_a")),
                    "无效道途 Trait 直接报错", "PracticePath_Wu");
            }
            finally
            {
                martialTrait.DurationWeeks = duration;
            }

            Check(manager.TraitSystem.AddTrait(spirit, "PracticePath_Hun") && manager.TraitSystem.AddTrait(spirit, "brave"),
                "准备多个道途 Trait 和一条普通 Trait");
            spirit.SelectMainGongFa(method.Id);
            Check(spirit.GetPath() == PracticePath.Wu && spirit.GetBackpackSnapshot().EquipmentCells.Any(),
                "切换出战主功法更新同一份角色道途");
            Check(spirit.HasTrait("PracticePath_Wu") && !spirit.HasTrait("PracticePath_Ling") &&
                !spirit.HasTrait("PracticePath_Hun") && spirit.HasTrait("brave") && spirit.GetBaseManaDraw() == 3,
                "切换武修后清除其他道途 Trait，保留普通 Trait");

            var emptyDraft = manager.CardSystem.GetData(spirit.Id).CloneSelection();
            emptyDraft.MainGongFaCardId = null;
            emptyDraft.Field.Clear();
            emptyDraft.Reserve.Clear();
            emptyDraft.EquippedFaBao.Clear();
            Check(manager.BackpackSystem.SaveDraft(spirit, emptyDraft, new NpcBackpackData(), []).Success &&
                spirit.GetPath() == PracticePath.None && !spirit.HasTrait("PracticePath_Wu"), "清空主功法后撤销道途 Trait");
        }

        private static void ExpectInvalid(Action action, string detail, params string[] diagnostic)
        {
            try { action(); }
            catch (InvalidOperationException ex) { Check(diagnostic.All(ex.Message.Contains), detail + "，实际错误：" + ex.Message); return; }
            throw new InvalidOperationException("应拒绝：" + detail);
        }
    }
}
