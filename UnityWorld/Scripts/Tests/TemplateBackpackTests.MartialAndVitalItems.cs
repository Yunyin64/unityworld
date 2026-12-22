using UnityWorld.Core;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Tests
{
    /// <summary>验证体修装配和本命物占格。</summary>
    public static partial class TemplateBackpackTests
    {
        private static void DiagonalEquipment()
        {
            var main = BackpackModelTests.RegisterGongFa(PracticePath.Wu, new BackpackLevelDefine
            {
                Width = 5, Height = 5, MainCardCells = [new(0, 0)],
                CellOverrides = [new() { X = 2, Y = 2, IsEquipCell = true }]
            });
            var template = new NpcDefine
            {
                ID = "diagonal-equipment", MainGongFaId = main.ID,
                InitStat = new() { ["ShenShi"] = 10, ["QiXue"] = 10, ["QiGan"] = 10, ["TiPo"] = 10 },
                InitCardPlacements =
                [
                    new() { Key = main.ID, Value = new(1, 1) },
                    new() { Key = "card_fabao_jian", Value = new(2, 2), Rotation = BackpackRotation.Clockwise60 },
                    new() { Key = "card_form_zhan", ParentPlacementIndex = 2, Value = new(1, 4) },
                    new() { Key = "card_form_ci", ParentPlacementIndex = 2, Value = new(2, 4) },
                    new() { Key = "card_form_ge", ParentPlacementIndex = 2, Value = new(3, 4) }
                ],
                InitEquip = [new() { CardID = "card_fabao_jian", EquipID = "long_sword", PlacementIndex = 2 }]
            };
            var npc = NpcMgr.Instance.Assemble(template);
            var sword = npc.GetAllCards().Single(c => c.DefineId == "card_fabao_jian");
            var layout = npc.GetBackpackSnapshot();
            Check(npc.GetCombatCardSnapshot().EquippedFaBao.Contains(sword.Id), "斜放长剑末格覆盖装备格");
            NpcSystemBackpack.SetPosition(layout, sword, new(2, 2), BackpackRotation.None);
            var rejected = NpcMgr.Instance.BackpackSystem.SaveDraft(npc, NpcMgr.Instance.CardSystem.GetData(npc.Id), layout, []);
            Check(!rejected.Success && rejected.Issues.Any(s => s.Contains("父卡")) &&
                npc.GetBackpackSnapshot().GetRotation(sword.Id) == BackpackRotation.Clockwise60 &&
                npc.GetAllCards().Count(c => c.IsZhaoShi && c.ParentCardId == sword.Id) == 3,
                "转离装备格后拒绝无父招式，保留已保存朝向和三个绑定");
            NpcMgr.Instance.Remove(npc.Id);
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
                    // L3 从奇数行开始，下一行的扩展格向右多一列。
                    new() { Key = "card_jin_slash", Value = new(9, 3) },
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
                ExpectInvalid(() => NpcMgr.Instance.Assemble(invalid), "隔一格不算共边");
                invalid.InitCardPlacements[1].Value = new(7, 7);
                ExpectInvalid(() => NpcMgr.Instance.Assemble(invalid), "最靠近右下角的扩展格也没有贴边");
                invalid.InitCardPlacements[1].Value = new(6, 2);
                invalid.InitCardPlacements[2].Value = new(7, 3);
                Check(NpcMgr.Instance.Assemble(invalid) == null, "模板装配拒绝本命物本体与其他卡重叠");

                var left = Copy(template);
                left.VitalItemLayout!.MainBackpackOrigin = new(5, 1);
                left.InitCardPlacements[0].Value = new(7, 3);
                left.InitCardPlacements[1].Value = new(1, 2);
                left.InitCardPlacements[2].Value = new(4, 3);
                left.InitCardPlacements[3].Value = new(8, 3);
                var restored = NpcMgr.Instance.Assemble(Copy(left)).GetBackpackSnapshot();
                Check(restored.MainOrigin == new BackpackCell(4, 0) && restored.ValidCells.Count == 31 &&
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
                // 两块 L3 在公开 (4,6) 共用一个包外扩展格。
                two.InitCardPlacements[1].Value = new(2, 5);
                two.InitCardPlacements[2] = new() { Key = card.ID, Value = new(5, 7) };
                two.InitCardPlacements[3].Value = new(4, 6);
                var paired = NpcMgr.Instance.Assemble(Copy(two));
                var pairedLayout = paired.GetBackpackSnapshot();
                int firstVital = pairedLayout.PlacedCards[1].CardId, secondVital = pairedLayout.PlacedCards[2].CardId;
                var combatBackpack = CombatNpc.CreateCombatNpc(paired).Backpack;
                Check(combatBackpack.IsVitalCard(firstVital) && combatBackpack.IsVitalCard(secondVital) &&
                    !combatBackpack.IsVitalCard(pairedLayout.PlacedCards[3].CardId) &&
                    pairedLayout.ExpansionCells.Count() == 3, "模板保留多个本命，重叠扩展格只计一次");
                paired.UnassignCard(firstVital);
                Check(paired.GetBackpackCardPosition(pairedLayout.PlacedCards[3].CardId) == new BackpackPosition(4, 6) &&
                    CombatNpc.CreateCombatNpc(paired).Backpack.IsVitalCard(secondVital),
                    "拆一件后另一件保留共享扩展格");
                var placed = paired.GainCard(card.ID);
                paired.PlaceBackpackCard(placed.Id, 2, 5);
                Check(CombatNpc.CreateCombatNpc(paired).Backpack.IsVitalCard(placed.Id), "已有本命仍可贴边拼接另一件");

                var loose = right.GainCard(card.ID);
                right.PlaceBackpackCard(loose.Id, 1, 4);
                Check(NpcSystemBackpack.IsVitalCard(right.GetBackpackSnapshot(), right.GetBackpackPlacements()[vitalId]), "第二张候选按普通卡摆");
                ExpectInvalid(() => right.UnassignCard(vitalId), "扩展位上有卡时拒绝拆包", "越出");
                Check(NpcSystemBackpack.IsVitalCard(right.GetBackpackSnapshot(), right.GetBackpackPlacements()[vitalId]), "失败后保留本命物");
                right.UnassignCard(layout.PlacedCards[2].CardId);
                right.UnassignCard(vitalId);
                Check(right.GetBackpackSnapshot().ValidCells.Count == 25, "移除依附牌后可以拆回原包");
                right.PlaceBackpackCard(loose.Id, 6, 2);
                Check(NpcSystemBackpack.IsVitalCard(right.GetBackpackSnapshot(), right.GetBackpackPlacements()[loose.Id]), "一次摆放直接认定另一个实例");
                int dependent = layout.PlacedCards[2].CardId;
                right.PlaceBackpackCard(dependent, 9, 3);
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
    }
}
