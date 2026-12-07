using UnityWorld.Core;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests
{
    /// <summary>正式数据、重复实例、坐标和装配事务验收。</summary>
    public static class TemplateBackpackTests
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
            var defaultLayout = new CultivationDefine { ID = "default-layout" }.GetBackpackDefinition(1);
            Check(defaultLayout.GetValidCells().Count == 25 && defaultLayout.MainCardCells.SequenceEqual([new(2, 2)]), "功法默认 5×5");
            var second = new BackpackLevelDefine { Level = 2, Width = 6, Height = 4, MainCardCells = [new(1, 1)] };
            var cultivation = new CultivationDefine { ID = "rectangle-layout", BackpackLevels = [defaultLayout, second] };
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
                instance.BaseData.Shape.Clear();
                Check(instance.GetSize() == 0 && card.GetShape().Count == size, "实例占格独立派生，修改实例不污染定义");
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

            var file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, """[{"ID":"duplicate"},{"ID":"duplicate"}]""");
                ExpectInvalid(() => ShapeDefineMgr.Instance.Load(file), "重复形状 ID 被拒绝", "duplicate");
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
                ExpectInvalid(() => NpcMgr.Instance.Assemble(template), "模板预检拒绝形状引用", card.ID, "bad-reference");
                card.SizeShape = "L3";
                template.InitCardPlacements[1].Value = new(5, 1);
                Check(NpcMgr.Instance.Assemble(template) == null, "模板装配拒绝异形越界");
                template.InitCardPlacements[1].Value = new(3, 2);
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
            Check(player.GetAllCards().Any(c => c.DefineId == "card_jin_slash"), "玩家获得功法发牌保留");
            var equipped = generated.GainEquip("card_fabao_jian", "long_sword"); generated.EquipFaBao(equipped.Id); generated.AssignAllToField();
            generated.EquipFaBao(equipped.Id);
            Check(generated.GetAllCards().Count(c => c.Id != equipped.Id && c.ParentCardId == equipped.Id) == equipped.GetEquip().FormList.Count,
                "非模板装备重复装配只复用本件装备的自带招式");
        }

        private static void GlobalInitialTraitCounts()
        {
            var manager = NpcMgr.Instance;
            var traits = manager.TraitSystem;
            var original = GlobalSettingMgr.Instance!;
            var fixtureRoot = Directory.CreateTempSubdirectory("npc-trait-quota-");
            var fixtureData = fixtureRoot.CreateSubdirectory("Data");
            string fixturePath = Path.Combine(fixtureData.FullName, "GlobalSetting.json");
            var settings = new GlobalSettingMgr(fixtureRoot.FullName);
            var actors = new List<Npc>();
            try
            {
                File.WriteAllText(fixturePath, """[{"Key":"InitialTraitCounts","ListValue":[{"Category":"personality","Count":1}]}]""");
                settings.Init();
                manager.Init();
                var generated = manager.AssembleGenerated(new NpcDefine { ID = "generated-trait-quota" });
                actors.Add(generated);
                Check(traits.GetTraits(generated.Id, "personality").Count == 1, "普通 NPC 按全局配置补一项性格");

                var preset = new NpcDefine { ID = "preset-trait-quota", InitialTraits = ["brave"] };
                var generatedWithPreset = manager.AssembleGenerated(preset);
                actors.Add(generatedWithPreset);
                Check(traits.GetTraits(generatedWithPreset.Id, "personality").Count == 1 && generatedWithPreset.HasTrait("brave"),
                    "预设性格占用生成名额");

                var player = manager.AssembleGenerated(new NpcDefine { ID = "player-without-trait-quota" }, NpcAssemblySource.Player);
                actors.Add(player);
                var template = manager.Assemble(Basic());
                actors.Add(template);
                Check(traits.GetTraits(player.Id, "personality").Count == 0 && traits.GetTraits(template.Id, "personality").Count == 0,
                    "手工装配的玩家和试战模板不从全局配置补抽");

                Check(traits.AddTrait(generatedWithPreset, "generous") && traits.GetTraits(generatedWithPreset.Id, "personality").Count == 2,
                    "后天获得性格不占用生成配额");
            }
            finally
            {
                foreach (var actor in actors) manager.Remove(actor.Id);
                settings.End();
                original.Init();
                manager.Init();
                File.Delete(fixturePath);
                fixtureData.Delete();
                fixtureRoot.Delete();
            }
        }

        private static void PersonalityTraitsPreserveOriginalValues()
        {
            var manager = NpcMgr.Instance;
            var npc = manager.Assemble(Basic());
            try
            {
                var personality = manager.PersonalitySystem.GetData(npc.Id);
                float[] ReadPersonality() =>
                [
                    npc.GetBoldness(), npc.GetCompassion(), npc.GetGreed(), npc.GetHonor(),
                    npc.GetRationality(), npc.GetSociability(), npc.GetVengefulness(), npc.GetZeal()
                ];

                var original = ReadPersonality();
                Check(manager.TraitSystem.AddTrait(npc, "brave") && ReadPersonality().SequenceEqual(original),
                    "持有勇敢时八维性格沿用出生值");
                Check(ReferenceEquals(personality, manager.PersonalitySystem.GetPersonality(npc.Id)),
                    "性格系统返回角色原有性格数据");
                Check(manager.TraitSystem.RemoveTrait(npc, "brave") && ReadPersonality().SequenceEqual(original),
                    "移除勇敢时八维性格沿用出生值");
            }
            finally
            {
                manager.Remove(npc.Id);
            }
        }

        private static void TraitAppearanceUsesBaseLook()
        {
            var manager = NpcMgr.Instance;
            var low = TraitDefineMgr.Instance.Get("brave");
            var high = TraitDefineMgr.Instance.Get("generous");
            var originalLow = low.Appearance;
            var originalHigh = high.Appearance;
            var npc = manager.Assemble(Basic());
            try
            {
                var basis = manager.AppearanceSystem.GetData(npc.Id);
                var original = basis.Parts["hairFront"];
                var alternatives = GameDataMgr.Instance.Appearance.Parts(basis.Rig)
                    .Where(part => part.Slot == "hairFront" && part.Address != original.Address).Take(2).ToArray();
                low.Appearance = [new(basis.Rig, "hairFront", alternatives[0].Address, 1)];
                high.Appearance = [new(basis.Rig, "hairFront", alternatives[1].Address, 2)];
                Check(manager.TraitSystem.AddTrait(npc, low.ID) && manager.TraitSystem.AddTrait(npc, high.ID),
                    "为同一插槽挂两个外观贡献");
                Check(npc.AppearanceData.Parts["hairFront"].Address == alternatives[1].Address &&
                    basis.Parts["hairFront"] == original, "按优先级显示且基础外观保留");

                manager.TraitSystem.RemoveTrait(npc, high.ID);
                Check(npc.AppearanceData.Parts["hairFront"].Address == alternatives[0].Address, "撤销后露出剩余外观");
                manager.TraitSystem.RemoveTrait(npc, low.ID);
                Check(npc.AppearanceData.Parts["hairFront"] == original, "撤销最后一项后恢复基础外观");
            }
            finally
            {
                low.Appearance = originalLow;
                high.Appearance = originalHigh;
                manager.Remove(npc.Id);
            }
            Check(!manager.AppearanceSystem.Contains(npc.Id), "注销角色时注销基础外观");
        }

        private static void TraitCardUsesNormalRemoval()
        {
            var manager = NpcMgr.Instance;
            var trait = TraitDefineMgr.Instance.Get("brave");
            var configuredCards = trait.Cards;
            Npc? npc = null;
            try
            {
                trait.Cards = ["card_jin_slash"];
                var template = Basic();
                template.InitialTraits = [trait.ID];
                npc = manager.Assemble(template);
                var owned = npc.GetAllCards().First(card => card.DefineId == "card_jin_slash");
                Check(npc.HasTrait(trait.ID) && manager.TraitSystem.GetGrantedCardIds(npc.Id, trait.ID).Count == 1,
                    "模板出生回调授予初始 Trait 和它附带的卡");
                Check(manager.TraitSystem.RemoveTrait(npc, trait.ID) &&
                    npc.GetBackpackCardPosition(owned.Id) == new BackpackPosition(1, 1),
                    "失去未装配的 Trait 卡时保留配装");
                Check(manager.TraitSystem.AddTrait(npc, trait.ID), "Trait 赋予同定义的独立卡实例");
                int granted = manager.TraitSystem.GetGrantedCardIds(npc.Id, trait.ID).Single();
                npc.PlaceBackpackCard(granted, 2, 1);
                Check(manager.TraitSystem.RemoveTrait(npc, trait.ID) &&
                    !npc.GetAllCardIds().Contains(granted) && CardMgr.Instance.GetById(granted) == null &&
                    npc.GetAllCardIds().Contains(owned.Id) && npc.GetBackpackPlacements().Count == 0 &&
                    !npc.HasTrait("PracticePath_Ling"), "普通上场卡消失时清空配装、撤销道途并保留同名自有卡");
                Check(CombatNpc.CreateCombatNpc(npc) == null, "清空配装后拒绝进战");
            }
            finally
            {
                trait.Cards = configuredCards;
                if (npc != null) manager.Remove(npc.Id);
            }
        }

        private static void RejectAndRollback()
        {
            foreach (var scenario in new (string Name, Action<NpcDefine> Change)[]
            {
                ("缺主功法", d => d.MainGongFaId = ""),
                ("主功法无实例", d => d.MainGongFaId = "huo_fa"),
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
                catch (InvalidOperationException ex) { Check(ex.Message.Contains(bad.ID), scenario.Name + "诊断含模板ID"); }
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

        private static void MartialPlacement()
        {
            var template = Copy(NpcDefineMgr.Instance.Get("test_npc_a"));
            template.InitCardPlacements.RemoveRange(7, 3);
            template.InitCardPlacements[2].Value = new(1, 5);
            template.InitCardPlacements.Add(new() { Key = "card_fabao_jian", Value = new(4, 5) });
            template.InitEquip.Add(new() { CardID = "card_fabao_jian", EquipID = "long_sword", PlacementIndex = 8 });
            var npc = NpcMgr.Instance.Assemble(Copy(template));
            var swords = npc.GetAllCards().Where(card => card.DefineId == "card_fabao_jian").ToArray();
            bool IsForm(Card card) => card.IsZhaoShi;
            Check(!npc.GetAllCards().Any(IsForm), "格外法宝不提前发招式");
            ExpectInvalid(() => npc.EquipFaBao(swords[1].Id), "旧手动入口不能绕过装备格", "覆盖装备格");
            int sp = npc.GetFieldSize();
            npc.Stats.AddModifier("SpMax", StatModifier.Override(sp + 2));
            var manager = NpcMgr.Instance;
            var previewLayout = npc.GetBackpackSnapshot();
            var previewCards = manager.CardSystem.GetData(npc.Id).CloneSelection();
            NpcSystemBackpack.SetPosition(previewLayout, swords[0], new(3, 1));
            var previewForms = EquipDefineMgr.Instance.Get("long_sword").FormListBase
                .Select((id, index) => (Id: -index - 1, ParentId: swords[0].Id, DefineId: id)).ToArray();
            var previewCells = previewLayout.ValidCells.Where(cell =>
                previewLayout.PlacedCards.All(entry => !entry.OccupiedCells.Contains(cell))).Take(previewForms.Length).ToArray();
            for (int index = 0; index < previewForms.Length; index++)
            {
                int id = previewForms[index].Id;
                previewCards.Field.Add(id);
                previewLayout.PlacedCards.Add(new() { CardId = id, Position = BackpackCoordinates.ToPosition(previewCells[index]) });
            }
            var rejected = manager.BackpackSystem.SaveDraft(npc, previewCards, previewLayout, previewForms);
            Check(!rejected.Success && rejected.Issues.Any(issue => issue.Contains("SP")) &&
                !npc.GetAllCards().Any(IsForm), "首次装备超 SP 时保存失败且不登记招式");
            npc.Stats.AddModifier("SpMax", StatModifier.Override(sp + 3));
            npc.PlaceBackpackCard(swords[0].Id, 3, 1);
            var forms = npc.GetAllCards().Where(card => IsForm(card) && card.ParentCardId == swords[0].Id).ToArray();
            Check(forms.Length == 3 && !npc.GetAllCards().Any(card => IsForm(card) && card.ParentCardId == swords[1].Id),
                "只给首次压格的法宝发招式");
            Check(npc.GetFieldSize() == sp + 3 && forms.All(card => npc.GetFieldIds().Contains(card.Id)) &&
                npc.GetCombatCardSnapshot().EquippedFaBao.SequenceEqual([swords[0].Id]), "长剑末格压装备格自动摆放，只有命中的实例生效");
            var battle = new CombatScene();
            battle.Init(8123, [(npc, CombatTeam.TeamA), (BackpackModelTests.CreateNpc(), CombatTeam.TeamB)]);
            var departed = new List<int>();
            var leave = new DelegateEventListener((_, _, args) => departed.Add(((APIContext)args).SourceCard.Id));
            EventMgr.Instance.RegisterEvent("martial-leave-protection", "OnCardLeave", ScopeKey.Global, leave);
            try
            {
                battle.PreStart();
                battle.Start();
                var owner = battle.GetCombatants()[npc.Id];
                var equipped = owner.GetField().Single(card => card.Id == swords[0].Id);
                var unequipped = owner.GetField().Single(card => card.Id == swords[1].Id);
                Check(!owner.TryRecall(equipped), "召回沿用已装备法宝离场保护");
                var remove = new APIContext { Caster = owner, Scene = battle, SourceCard = equipped, CardTargets = [equipped, unequipped] };
                remove.Set("Domain", "Selected");
                CombatBaseFunc.RemoveCard(remove);
                owner.DealFieldChange();
                Check(departed.SequenceEqual([unequipped.Id]) &&
                    owner.GetField().Contains(equipped) && !owner.GetField().Contains(unequipped) &&
                    forms.All(form => owner.Backpack.Placements.ContainsKey(form.Id)),
                    "离场 Action 保留已装备法宝和它的招式，普通法宝仍可离场");
            }
            finally
            {
                EventMgr.Instance.RemoveEvent("OnCardLeave", ScopeKey.Global, leave);
                battle.Cleanup();
            }
            var free = npc.GetBackpackSnapshot().ValidCells.First(cell => npc.GetBackpackPlacements().Values.All(cells => !cells.Contains(cell)));
            var at = BackpackCoordinates.ToPosition(free);
            npc.PlaceBackpackCard(forms[0].Id, at.X, at.Y);
            Check(npc.GetBackpackCardPosition(forms[0].Id) == at && npc.GetFieldSize() == sp + 3, "招式可换位且不改绑定或 SP");
            npc.PlaceBackpackCard(swords[0].Id, 1, 5);
            Check(npc.GetFieldSize() == sp && forms.All(card => npc.GetBackpackCardPosition(card.Id) == null), "移开长剑一起收回招式");
            npc.Stats.AddModifier("SpMax", StatModifier.Override(sp + 2));
            var returningLayout = previewLayout.Clone();
            var returningCards = manager.CardSystem.GetData(npc.Id).CloneSelection();
            foreach (var preview in previewForms)
            {
                var form = forms.Single(card => card.DefineId == preview.DefineId);
                returningCards.Field.Add(form.Id);
                returningLayout.PlacedCards.Single(entry => entry.CardId == preview.Id).CardId = form.Id;
            }
            rejected = manager.BackpackSystem.SaveDraft(npc, returningCards, returningLayout, []);
            Check(!rejected.Success && rejected.Issues.Any(issue => issue.Contains("SP")) &&
                npc.GetBackpackCardPosition(swords[0].Id) == new BackpackPosition(1, 5) &&
                forms.All(card => npc.GetBackpackCardPosition(card.Id) == null), "失败保留原位和持有实例");

            npc.Stats.AddModifier("SpMax", StatModifier.Override(sp + 3));
            var sword = swords[0];
            sword.GetKeywords().Add("Consume");
            sword.BaseData.StackMax = sword.BaseData.Stack = 1;
            npc.PlaceBackpackCard(sword.Id, 3, 1);
            var opening = new DelegateEventListener((_, _, args) =>
            {
                var ctx = (APIContext)args;
                if (ctx.Caster.Id != npc.Id || ctx.Caster.Backpack.Round != 1) return;
                Check(ctx.Caster.GetField().Single(card => card.Id == sword.Id).TryConsume(), "战斗中耗尽装备次数");
            });
            EventMgr.Instance.RegisterEvent("martial-equipped-consume", "OnRoundStart", ScopeKey.Global, opening);
            try { CombatMgr.Instance.RunCombat(npc, BackpackModelTests.CreateNpc()); }
            finally { EventMgr.Instance.RemoveEvent("OnRoundStart", ScopeKey.Global, opening); }
            Check(sword.GetStack() == 0 && npc.GetBackpackCardPosition(sword.Id) == new BackpackPosition(3, 1) &&
                forms.All(card => npc.GetBackpackCardPosition(card.Id).HasValue),
                "消耗装备的边界测试只回写次数，法宝和招式保留原位");
            var validation = npc.ValidateBackpackLayout();
            Check(!validation.Success && validation.Issues.Any(issue => issue.Contains("剩余 0/1")),
                "下场仍要检查已装备卡的消耗次数");

            var stationary = Copy(NpcDefineMgr.Instance.Get("test_npc_a"));
            stationary.InitCardPlacements[2].Value = new(4, 5);
            Check(NpcMgr.Instance.Assemble(stationary) == null, "模板装配拒绝依赖格外父装备的招式");
        }

        private static void VitalItemLayouts()
        {
            // 以现有配置做独立测试牌，正式卡表无需加入临时本命物。
            var card = CardDefineMgr.Instance.Get("card_jin_needle");
            var original = card.SizeShape;
            card.SizeShape = "L3";
            try
            {
                ExpectInvalid(() => card.GetShape(_ => new ShapeDefine
                {
                    Cells = [new(0, 0), new(0, 1), new(1, 1)],
                    ExpansionCells = [new(0, 0), new(2, 1), new(2, 1)]
                }), "扩展格不能重复或覆盖本体", "扩展格");
                var template = Basic();
                template.MainGongFaId = "hun_frost_mind";
                template.InitGongFa.Clear();
                template.InitCardPlacements =
                [
                    new() { Key = template.MainGongFaId, Value = new(3, 3) },
                    new() { Key = card.ID, Value = new(6, 2) },
                    new() { Key = "card_jin_slash", Value = new(8, 3) },
                    new() { Key = "card_jin_slash", Value = new(4, 3) }
                ];
                template.VitalItemLayout = new() { PlacementIndices = [2] };
                var right = NpcMgr.Instance.Assemble(Copy(template));
                var layout = right.GetBackpackSnapshot();
                int vitalId = layout.PlacedCards[1].CardId;
                Check(layout.ValidCells.Count == 31 && layout.ExpansionCells.Count() == 3 &&
                    right.GetFieldSize() == 6 && right.GetBackpackPlacements()[vitalId].Count == 3, "25+6 格、3 格本体计 SP");
                var overlap = Copy(template);
                overlap.InitCardPlacements.RemoveRange(2, 2);
                overlap.InitCardPlacements[1].Value = new(5, 2);
                Check(NpcMgr.Instance.Assemble(overlap).GetBackpackSnapshot().ExpansionCells.Count() == 2, "与原包重叠的红格只算一次");
                var invalid = Copy(template);
                invalid.InitCardPlacements[1].Value = new(7, 2);
                ExpectInvalid(() => NpcMgr.Instance.Assemble(invalid), "隔一格和斜角都不算共边", "共边");
                invalid.InitCardPlacements[1].Value = new(6, 7);
                ExpectInvalid(() => NpcMgr.Instance.Assemble(invalid), "只有角点接触不拼接", "共边");
                invalid.InitCardPlacements[1].Value = new(6, 2);
                invalid.InitCardPlacements[2].Value = new(6, 3);
                Check(NpcMgr.Instance.Assemble(invalid) == null, "模板装配拒绝本命物本体与其他卡重叠");

                var left = Copy(template);
                left.VitalItemLayout!.MainBackpackOrigin = new(4, 1);
                left.InitCardPlacements[0].Value = new(6, 3);
                left.InitCardPlacements[1].Value = new(1, 2);
                left.InitCardPlacements[2].Value = new(3, 3);
                left.InitCardPlacements[3].Value = new(7, 3);
                var restored = NpcMgr.Instance.Assemble(Copy(left)).GetBackpackSnapshot();
                Check(restored.MainOrigin == new BackpackCell(3, 0) && restored.ValidCells.Count == 31 &&
                    restored.PlacedCards.Select(entry => entry.Position).SequenceEqual(left.InitCardPlacements.Select(entry => entry.Value)),
                    "左扩包重载后保留原点、固定格和每张卡锚点");

                var top = Copy(template);
                top.VitalItemLayout!.MainBackpackOrigin = new(1, 4);
                top.InitCardPlacements[0].Value = new(3, 6);
                top.InitCardPlacements[1].Value = new(2, 2);
                top.InitCardPlacements[2].Value = new(4, 3);
                top.InitCardPlacements[3].Value = new(4, 6);
                var projected = NpcMgr.ResolveTemplateSpace(top, CultivationDefineMgr.Instance.Get(top.MainGongFaId),
                    CardDefineMgr.Instance.Get, ShapeDefineMgr.Instance.Get);
                var topNpc = NpcMgr.Instance.Assemble(Copy(top));
                var topBattle = CombatNpc.CreateCombatNpc(topNpc);
                Check(projected.MainOrigin == new BackpackCell(0, 3) && projected.Height == 8 &&
                    topBattle.Backpack.GetLayoutSnapshot().ValidCells.SequenceEqual(projected.ValidCells) &&
                    topNpc.GetFieldSize() == 6 &&
                    topBattle.Backpack.GetCardCells(topBattle.Backpack.MainCardId).SequenceEqual([new(2, 5)]),
                    "上扩包在预检和重载后保留固定格、SP 及八行扫描空间");

                var opponent = NpcMgr.Instance.Assemble(Basic());
                var scene = new CombatScene();
                scene.Init(8123, [(right, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], 99);
                try
                {
                    scene.PreStart();
                    scene.Start();
                    var owner = scene.GetCombatants()[right.Id];
                    var vital = owner.GetField().Single(item => item.Id == vitalId);
                    Check(!owner.SlideCombatCard(vital, CombatCardSlideType.Up), "战斗内不能滑动本命物");
                    Check(!owner.TryRecall(vital), "召回本命物失败且保留扩展格");
                    var remove = new APIContext { Caster = owner, Scene = scene, SourceCard = vital };
                    remove.Set("Domain", "Self");
                    CombatBaseFunc.RemoveCard(remove);
                    owner.DealFieldChange();
                    Check(owner.Backpack.GetCardCells(vitalId).Count == 3 &&
                        !owner.Backpack.IsValid(new(7, 0)) && owner.Backpack.Capacity == 31, "战斗内锁定本命与有效空间");
                    var spells = owner.GetField().Where(item => item.DefineId == "card_jin_slash")
                        .OrderBy(item => owner.Backpack.GetCardCells(item.Id)[0].X).ToArray();
                    owner.Backpack.RemoveMana(int.MaxValue, null, scene.Soul);
                    foreach (var spell in spells)
                    {
                        var source = owner.Backpack.EmptyCells()[^1];
                        owner.Backpack.PlaceMana(source, ElementType.Jin);
                        Check(owner.Backpack.TryAssign(source, spell), "主包与扩展格内的牌均能蓄灵");
                    }
                    for (int tick = 0; tick < 30; tick++) scene.Tick();
                    Check(owner.PendingSlot?.SourceCard == spells[0] && spells[1].HasActivationResources(),
                        "同一行跨接缝只允许先扫到的主动牌发动");
                    while (!scene.IsFinished) scene.Tick();
                    Console.WriteLine($"VITAL_ITEM_BATTLE_OK cells={owner.Backpack.Capacity} round={owner.Backpack.Round} ticks={scene.CurrentTick}");
                }
                finally { scene.Cleanup(); }

                var two = Copy(template);
                two.VitalItemLayout!.PlacementIndices = [2, 3];
                two.InitCardPlacements[1].Value = new(1, 5);
                two.InitCardPlacements[2] = new() { Key = card.ID, Value = new(3, 7) };
                two.InitCardPlacements[3].Value = new(3, 6);
                var paired = NpcMgr.Instance.Assemble(Copy(two));
                var pairedLayout = paired.GetBackpackSnapshot();
                int firstVital = pairedLayout.PlacedCards[1].CardId, secondVital = pairedLayout.PlacedCards[2].CardId;
                var combatBackpack = CombatNpc.CreateCombatNpc(paired).Backpack;
                Check(combatBackpack.IsVitalCard(firstVital) && combatBackpack.IsVitalCard(secondVital) &&
                    !combatBackpack.IsVitalCard(pairedLayout.PlacedCards[3].CardId) &&
                    pairedLayout.ExpansionCells.Count() == 3, "模板保留多个本命，重叠扩展格只计一次");
                paired.UnassignCard(firstVital);
                Check(paired.GetBackpackCardPosition(pairedLayout.PlacedCards[3].CardId) == new BackpackPosition(3, 6) &&
                    CombatNpc.CreateCombatNpc(paired).Backpack.IsVitalCard(secondVital),
                    "拆一件后另一件保留共享扩展格");
                var placed = paired.GainCard(card.ID);
                paired.PlaceBackpackCard(placed.Id, 1, 5);
                Check(CombatNpc.CreateCombatNpc(paired).Backpack.IsVitalCard(placed.Id), "已有本命仍可贴边拼接另一件");

                var loose = right.GainCard(card.ID);
                right.PlaceBackpackCard(loose.Id, 1, 2);
                Check(NpcSystemBackpack.IsVitalCard(right.GetBackpackSnapshot(), right.GetBackpackPlacements()[vitalId]), "第二张候选按普通卡摆");
                ExpectInvalid(() => right.UnassignCard(vitalId), "扩展位上有卡时拒绝拆包", "越出");
                Check(NpcSystemBackpack.IsVitalCard(right.GetBackpackSnapshot(), right.GetBackpackPlacements()[vitalId]), "失败后保留本命物");
                right.UnassignCard(layout.PlacedCards[2].CardId);
                right.UnassignCard(vitalId);
                Check(right.GetBackpackSnapshot().ValidCells.Count == 25, "移除依附牌后可以拆回原包");
                right.PlaceBackpackCard(loose.Id, 6, 2);
                Check(NpcSystemBackpack.IsVitalCard(right.GetBackpackSnapshot(), right.GetBackpackPlacements()[loose.Id]), "一次摆放直接认定另一个实例");
                int dependent = layout.PlacedCards[2].CardId;
                right.PlaceBackpackCard(dependent, 8, 3);
                right.RemoveCard(loose);
                Check(right.GetBackpackPlacements().Count == 0 && right.GetFieldIds().Count == 0 &&
                    right.GetAllCardIds().Contains(dependent) && !right.GetAllCardIds().Contains(loose.Id) &&
                    !right.HasTrait("PracticePath_Hun"), "失去本命物时清空配装并保留其他卡");
                Check(CombatNpc.CreateCombatNpc(right) == null, "失去本命物后拒绝进战");
                right.SelectMainGongFa(layout.PlacedCards[0].CardId);
                Check(CombatNpc.CreateCombatNpc(right).Backpack.Capacity == 25,
                    "重新选择仍持有的主功法后可以进战");
            }
            finally { card.SizeShape = original; }
        }

        private static void ExpectInvalid(Action action, string detail, params string[] diagnostic)
        {
            try { action(); }
            catch (InvalidOperationException ex) { Check(diagnostic.All(ex.Message.Contains), detail + "，实际错误：" + ex.Message); return; }
            throw new InvalidOperationException("应拒绝：" + detail);
        }
    }
}
