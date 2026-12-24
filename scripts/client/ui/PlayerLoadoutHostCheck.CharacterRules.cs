using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

internal static partial class PlayerLoadoutHostCheck
{
    private static async Task CheckCardTip(PlayerCardLoadout overlay)
    {
        var tree = overlay.GetTree();
        var actor = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get("test_npc_a"));
        NpcMgr.Instance.Add(actor.Id, actor);
        int mainId = actor.GetStageCardSnapshot().MainGongFaCardId!.Value;
        CultivationMgr.Instance.AddCultivation(actor, "wu_stone_body", 180);
        overlay.Open(actor);
        var cards = ReadView(overlay).Cards;
        var method = cards.Single(card => card.Id == mainId);
        var finished = cards.Single(card => card.DefineId == "wu_stone_body" && card.Id != mainId);
        var sword = cards.Single(card => card.DefineId == "card_fabao_jian");
        var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        var marks = overlay.GetNode<CultivationRewardMilestones>("%Milestones");
        await Frames(tree, 2);
        Vector2 ReachedNode() => marks.GetGlobalTransformWithCanvas() * new Vector2(marks.Size.X * 50 / 180, 6);
        await HoverUntil(tree, ReachedNode, () => marks.TooltipText.EndsWith("已解锁"));
        Check(marks.TooltipText.StartsWith("50 点 · ") && marks.TooltipText.EndsWith("已解锁") && !marks.IsProcessing(),
            "模板已过线但无领奖记录的节点保持静止。");
        int held = actor.GetAllCards().Count;
        Click(tree.Root, ReachedNode());
        Check(actor.GetAllCards().Count == held, "模板历史节点点击不能授卡。");
        overlay.ShowDetails(library, method, true);
        overlay.ShowDetails(library, sword, true);
        await Frames(tree, 4);

        var layer = tree.Root.GetNode<DetailTips>("ClientDetailTips");
        CardTip Tip(string title) => layer.GetChildren().OfType<CardTip>()
            .Single(panel => panel.IsVisibleInTree() && panel.GetNode<Label>("%Title").Text == title);
        var tip = Tip(method.Name);
        Check(!tip.GetNode<Control>("%RewardMilestones").Visible &&
            !Tip(sword.Name).GetNode<Control>("%RewardMilestones").Visible, "模板与非功法的固定详情不开放领奖入口。");
        var backpack = tip.GetNode<Control>("%Backpack");
        // 保留特殊格位置和角色区分的要求，允许下一代重新指定颜色。
        var methodColor = UiPalette.Get("detail.method");
        var equipmentColor = UiPalette.Get("detail.equipment");
        Check(backpack.GetChildCount() == 25 && methodColor != equipmentColor &&
            backpack.GetChild<Polygon2D>(12).Color == methodColor &&
            backpack.GetChild<Polygon2D>(3).Color == equipmentColor, "磐石体特殊格应读取真实配置。");
        Check(tip.GetNode<Label>("%Cultivation").Text.Contains("100/180") &&
            tip.GetNode<Label>("%Reward").Text.Contains("150 · 金甲"), "磐石体修行进度或下一节点错误。");
        var practice = tip.GetNode<CheckButton>("%Practice");
        var description = tip.GetNode<Label>("%Description");
        var effect = tip.GetNode<Control>("%EffectPanel");
        Check(practice.Visible && effect.GetIndex() < practice.GetIndex() && description.Visible &&
            description.Text == CardDefineMgr.Instance.Get(method.DefineId).Desc,
            "效果区应原样显示功法文案，修炼操作位于下方。");
        var equipment = Tip(sword.Name).GetNode<Label>("%Equipment").Text;
        Check(equipment.Contains("攻击") && equipment.Contains("防御") && equipment.Contains("速度") &&
            equipment.Contains("装备中") == sword.IsEquipped, "法宝属性或装备状态错误。");
        await Capture(tree, "card-tip-loadout.png");
        overlay.TakeOff(sword);
        Check(!ReadView(overlay).Cards.Single(card => card.Id == sword.Id).IsEquipped &&
            Tip(sword.Name).GetNode<Label>("%Equipment").Text == equipment.Replace("装备中　", ""),
            "卸下装备后应保留属性并收起装备中状态。");
        DetailTips.ClosePinnedCard(overlay, $"{actor.Id}/{sword.Id}");
        overlay.ShowDetails(library, finished, true);
        await Frames(tree, 4);
        var second = layer.GetChildren().OfType<CardTip>().Single(panel => panel.IsVisibleInTree() && panel != tip);
        Check(second.GetNode<Label>("%Title").Text == method.Name &&
            second.GetNode<Label>("%Cultivation").Text.Contains("180/180　已修满") &&
            !second.GetNode<Label>("%Reward").Visible, "同名功法须各自显示进度，修满时收起下一节点。");
        var secondPractice = second.GetNode<CheckButton>("%Practice");
        Click(tree.Root, secondPractice.GetGlobalTransformWithCanvas() * (secondPractice.Size / 2));
        Check(secondPractice.ButtonPressed && !practice.ButtonPressed && actor.GetNowGongFaData()?.Id == finished.Id,
            "固定详情的修炼开关未写入所选的同名功法实例。");
        DetailTips.ClearPinnedCards(overlay);
        Check(!layer.GetChildren().OfType<CardTip>().Any(panel => panel.IsVisibleInTree()), "关闭后出现残留详情。");
        GD.Print("CARD_TIP_LOADOUT_OK stone=100/180 reward=金甲 dantian=(3,3) equipment=(4,1) practice=input");
    }

    // 验证配装与角色属性、修炼、伤口及战斗快照的联动。
    private static async Task CheckAttributes(PlayerCardLoadout overlay, Npc actor)
    {
        var tree = overlay.GetTree();
        var stats = overlay.GetNode<PlayerLoadoutAttributes>("%Attributes");
        var method = overlay.GetNode<Label>("%MethodValue");
        var total = overlay.GetNode<Label>("%CultivationValue");
        var marks = overlay.GetNode<CultivationRewardMilestones>("%Milestones");
        var layout = ReadView(overlay);
        Check(overlay.GetNode<Label>("%Realm").Text == "练气期" && overlay.GetNode<Label>("%Path").Text == "灵" &&
            overlay.GetNode<Label>("%Hp").Text == actor.GetHpMax().ToString(),
            "境界、道途或生命上限未按角色状态显示。");
        Check(!total.Visible && method.Text.Contains("40 / 100"),
            "总修为缺失态或功法进度错误。");
        stats.ShowCharacter(actor, layout, 64, 100);
        Check(total.Text.Contains("64 / 100") && method.Text.Contains("40 / 100"), "总修为覆盖了主功法修行点。");
        stats.ShowCharacter(actor, layout);
        await Frames(tree, 1);
        await HoverUntil(tree, () => marks.GetGlobalTransformWithCanvas() * new Vector2(marks.Size.X * .5f, 5),
            () => marks.TooltipText == "50 点 · 金针 · 待解锁");
        Check(marks.TooltipText == "50 点 · 金针 · 待解锁", $"50% 节点提示错误：{marks.TooltipText}");
        string slashName = CardDefineMgr.Instance.Get("card_jin_slash").DisplayName;
        int slashes = actor.GetAllCards().Count(card => card.DefineId == "card_jin_slash");
        Check(slashes == 1 && marks.IsProcessing(), "25 点待领金斩应在主功法进度条上明灭。");
        Vector2 SlashNode() => marks.GetGlobalTransformWithCanvas() * new Vector2(marks.Size.X * .25f, 6);
        await HoverUntil(tree, SlashNode, () => marks.TooltipText == $"25 点 · {slashName}");
        Check(marks.TooltipText == $"25 点 · {slashName}" && marks.MouseDefaultCursorShape == Control.CursorShape.PointingHand,
            $"应能悬停待领奖励，实际提示 {marks.TooltipText}。");
        Click(tree.Root, SlashNode());
        await HoverUntil(tree, SlashNode, () => marks.TooltipText.EndsWith("已领取"));
        Check(marks.TooltipText == $"25 点 · {slashName} · 已领取" && !marks.IsProcessing() &&
            actor.GetAllCards().Count(card => card.DefineId == "card_jin_slash") == slashes + 1 &&
            ReadView(overlay).Cards.Count(card => card.DefineId == "card_jin_slash") == slashes + 1,
            $"点击主功法节点后应获得一张金斩并停亮，实际提示 {marks.TooltipText}。");
        Click(tree.Root, SlashNode());
        Check(actor.GetAllCards().Count(card => card.DefineId == "card_jin_slash") == slashes + 1,
            "重按已领的主功法节点不会重复授卡。");
        GD.Print("PLAYER_LOADOUT_ATTRIBUTES_OK realm=练气期 main=40/100 total=missing_then_64/100 milestone=金针待解锁");
    }

    private static async Task CheckEquipmentForms(PlayerCardLoadout overlay, Npc actor, int swordId)
    {
        var tree = overlay.GetTree();
        var layout = ReadView(overlay);
        var sword = layout.Cards.Single(card => card.Id == swordId);
        var forms = layout.Cards.Where(card => card.IsEquipmentForm && card.ParentCardId == swordId).ToArray();
        var tabs = overlay.GetNode<TabBar>("%LibraryTabs");
        Check(tabs.TabCount == 3 && forms.Length == 0,
            "未装备长剑提前发放了招式。");
        var bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        var position = sword.ShelfPosition ?? throw new InvalidOperationException("长剑未收回储物袋。");
        Click(tree.Root, bag.GetGlobalTransformWithCanvas() * bag.GetCellCenter(position));
        await Frames(tree, 3);
        var tips = tree.Root.GetNode<DetailTips>("ClientDetailTips");
        var detail = tips.GetChildren().OfType<Control>()
            .Single(panel => panel.IsVisibleInTree() && panel.GetNode<Label>("%Title").Text == sword.Name)
            .GetNode<Label>("%Description");
        Check(!detail.Text.Contains("装备招式"), "未装备的剑显示了招式。");
        DetailTips.ClearPinnedCards(overlay);
        GD.Print("PLAYER_LOADOUT_EQUIPMENT_FORMS_OK unequipped=no_forms");
    }

    private static async Task CheckPracticeSelection(PlayerCardLoadout overlay, Npc actor,
        PlayerLoadoutCardView gold, PlayerLoadoutCardView wood)
    {
        var tree = overlay.GetTree();
        var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        var layer = tree.Root.GetNode<DetailTips>("ClientDetailTips");
        overlay.ShowDetails(library, gold, true);
        overlay.ShowDetails(library, wood, true);
        await Frames(tree, 3);
        CheckButton Practice(string name) => layer.GetChildren().OfType<Control>()
            .Single(panel => panel.IsVisibleInTree() && panel.GetNode<Label>("%Title").Text == name)
            .GetNode<CheckButton>("%Practice");
        var goldPractice = Practice(gold.Name);
        var woodPractice = Practice(wood.Name);
        Check(goldPractice.Visible && goldPractice.ButtonPressed && woodPractice.Visible && !woodPractice.ButtonPressed,
            "两个固定详情显示各自的修炼状态。");
        Click(tree.Root, woodPractice.GetGlobalTransformWithCanvas() * (woodPractice.Size / 2));
        Check(actor.GetNowGongFaData()?.Id == wood.Id && woodPractice.ButtonPressed && !goldPractice.ButtonPressed &&
            actor.GetStageCardSnapshot().MainGongFaCardId == gold.Id, "点木法同步取消金法，出战主功法保持金法。");
        Click(tree.Root, woodPractice.GetGlobalTransformWithCanvas() * (woodPractice.Size / 2));
        Check(actor.GetNowGongFaData() == null && !woodPractice.ButtonPressed, "再次点击已勾选的功法后停练。");
        DetailTips.ClearPinnedCards(overlay);
        await Frames(tree, 1);
        overlay.ShowDetails(library, gold, true);
        await Frames(tree, 3);
        Check(!Practice(gold.Name).ButtonPressed, "重开功法详情仍处于停练状态。");
        DetailTips.ClearPinnedCards(overlay);
        await Frames(tree, 1);
    }

    private static void CheckCombat(Npc actor, int swordId)
    {
        var define = NpcDefineMgr.Instance.Get("monster_wolf_0");
        var opponent = NpcMgr.Instance.Assemble(define);
        var combat = new CombatStage();
        combat.Init(7481, [(actor, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], 100);
        try
        {
            combat.PreStart();
            combat.Start();
            var fighter = combat.GetCombatants()[actor.Id];
            var main = fighter.GetField().Single(card => card.DefineId == "jin_fa");
            var secondary = fighter.GetField().Single(card => card.DefineId == "mu_fa");
            Check(fighter.Backpack.GetCardCells(main.Id).SequenceEqual([new BackpackCell(2, 2)]) &&
                  fighter.Backpack.GetCardCells(secondary.Id).SequenceEqual([new BackpackCell(1, 1)]) &&
                  fighter.Backpack.GetCardCells(swordId).Count == 0,
                "保存的场上坐标应带入战斗，备战剑不占场上格。");
            GD.Print("PLAYER_LOADOUT_COMBAT_OK main=(3,3) secondary=(2,2) prepared_sword_not_field");
        }
        finally { combat.Cleanup(); }
    }

    private static void CheckPathBattle(Npc actor, int cardId, bool vital)
    {
        var opponent = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get("monster_wolf_0"));
        var combat = new CombatStage();
        combat.Init(7482, [(actor, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], 100);
        try
        {
            combat.PreStart();
            combat.Start();
            var fighter = combat.GetCombatants()[actor.Id];
            var snapshot = new BattleSnapshotProjector().CopyNpc(fighter);
            var projected = snapshot.Cards.Single(card => card.Id == cardId);
            Check(vital
                ? projected.IsVital && snapshot.Backpack.ExpansionCells?.Count == 6 && snapshot.Backpack.ValidCells.Count == 37
                : projected.IsEquipped && snapshot.Backpack.EquipmentCells?.Count == 1,
                "战斗快照丢失已确认的装备或本命状态。");
        }
        finally { combat.Cleanup(); }
    }

    private static async Task CheckSoulReserveBattle(PlayerCardLoadout overlay, Npc actor, Card reserve)
    {
        var exchange = actor.GainCard("bp_soul_exchange");
        var sword = actor.GainCard("card_fabao_jian");
        var supply = actor.GainCard("bp_focus");
        supply.BaseData.Keywords.Add("Consume");
        supply.BaseData.Stack = supply.BaseData.StackMax = 3;
        var manager = NpcMgr.Instance;
        var savedLayout = actor.GetBackpackSnapshot();
        var savedCards = manager.CardSystem.GetData(actor.Id).CloneSelection();
        var reservePlacement = savedLayout.PlacedCards.Single(entry => entry.CardId == reserve.Id);
        Check(savedCards.Reserve.Contains(reserve.Id) && reservePlacement.OccupiedCells.Any(cell =>
            savedLayout.ExpansionCells.Any(expansion => BackpackCoordinates.Distance(expansion, cell, savedLayout.MainOrigin) == 1)),
            "玩家保存的备战实例须与本命扩展格共边。");

        var layout = savedLayout.Clone();
        var cards = savedCards.CloneSelection();
        var occupied = actor.GetBackpackPlacements().Values.SelectMany(cells => cells).Select(cell => (cell.X, cell.Y)).ToHashSet();
        var open = layout.Cells.Keys.Where(cell => !occupied.Contains(cell)).OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToArray();
        var left = open.First(cell => open.Contains((cell.X + 1, cell.Y)) && open.Contains((cell.X + 2, cell.Y)));
        var supplyAt = open.First(cell => cell.Y != left.Y);
        NpcSystemBackpack.SetPosition(layout, sword, new(left.X + 1, left.Y + 1));
        NpcSystemBackpack.SetPosition(layout, exchange, new(left.X + 3, left.Y + 1));
        NpcSystemBackpack.SetPosition(layout, supply, new(supplyAt.X + 1, supplyAt.Y + 1));
        cards.Field.AddRange([exchange.Id, sword.Id, supply.Id]);

        // 给实际保存的备战实例临时附上弹药，测试后还原卡数据及配装草稿。
        var originalAmount = reserve.BaseData.AmountMax;
        reserve.BaseData.AmountMax = 3;
        reserve.BaseData.Keywords.Add("Amount");
        const string modifierSource = "soul-reserve-host-check";
        actor.Stats.AddModifier("ManaDrawCost", StatModifier.Override(0, modifierSource));
        actor.Stats.AddModifier("SpMax", StatModifier.Override(actor.GetFieldSize() + exchange.GetSize() + sword.GetSize() + supply.GetSize(), modifierSource));
        var combat = new CombatStage();
        Control? observer = null;
        try
        {
            Check(manager.BackpackSystem.SaveDraft(actor, cards, layout, []).Success, "保存魂修牌效所需的场上摆放。");
            var opponent = manager.Assemble(NpcDefineMgr.Instance.Get("monster_wolf_0"));
            Check(combat.Init(7483, [(actor, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], 100).Success,
                "从玩家已保存的配装正常进战。");
            combat.EnablePresentationRecording(true);
            combat.PreStart();
            combat.Start();
            var owner = combat.GetCombatants()[actor.Id];
            var incoming = owner.GetReserve().Single(card => card.Id == reserve.Id);
            var consumable = owner.GetField().Single(card => card.Id == supply.Id);
            var projector = new BattleSnapshotProjector();
            projector.CaptureInitial(combat);
            var playback = new BattlePresentationPlayer();
            observer = GD.Load<PackedScene>(Xianxia.Client.BattleWindows.BattleLauncher.ObserverScene).Instantiate<Control>();
            overlay.GetParent().AddChild(observer);
            observer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            var view = new ObserverBattleLayout(observer, () => { }, () => { }, () => { }, () => { }, _ => { });
            int eventOffset = 0;
            long lastSequence = 0;

            NpcSnapshot SubmitFrame()
            {
                int tick = combat.CurrentTick;
                var facts = combat.ReadPresentationEvents(eventOffset);
                eventOffset += facts.Count;
                if (facts.Count > 0) lastSequence = facts[^1].Sequence;
                var snapshot = new BattleSnapshot(tick, 0, combat.TicksPerRow, false,
                    combat.GetCombatants().Values.Select(projector.CopyNpc).ToArray(), null, null) { MainPlayerId = actor.Id };
                playback.Submit(new(BattlePresentationFrame.CurrentSchemaVersion, "soul-reserve-host", tick, tick == 0,
                    snapshot, facts, facts.Count == 0 ? lastSequence : facts[0].Sequence, lastSequence));
                playback.Update(2);
                Check(playback.Diagnostic == null, "观察器能够连续消费这场战斗的回放记录。");
                var displayed = playback.DisplaySnapshot.Participants.Single(npc => npc.Id == actor.Id);
                view.Packs[0].Submit(displayed, combat.TicksPerRow, false);
                view.Actors[0].Submit(displayed);
                return displayed;
            }

            var initial = SubmitFrame();
            Check(initial.Cards.All(card => card.Id != reserve.Id) && initial.Cards.Any(card => card.Id == sword.Id),
                "贴扩展格保存的候补在开战时不占格，原法宝在场。");
            Check(owner.GetField().Single(card => card.Id == exchange.Id).TryChargeMana(ElementType.Jin), "给引魂换阵蓄满。");
            var swapped = initial;
            for (int step = 0; step < (left.Y + 1) * combat.TicksPerRow; step++)
            {
                combat.Tick();
                swapped = SubmitFrame();
            }
            Check(swapped.Cards.All(card => card.Id != sword.Id) && swapped.Sp == initial.Sp - 1 &&
                swapped.Cards.Single(card => card.Id == reserve.Id).Cells.SequenceEqual([new CellSnapshot(left.X + 1, left.Y)]),
                "真实牌效召回左邻长剑，向左部署同一候补实例，2 SP 换成 1 SP。");

            combat.Tick();
            incoming.ConsumeAmount(2);
            Check(incoming.TryChargeMana(ElementType.Jin) && consumable.TryConsume(1) == 1, "布置 1 发、1 格蓄灵及 2 份消耗。");
            Check(owner.TryRecall(incoming) && owner.TryRecall(consumable), "把有余量的两张卡召回。");
            var recalled = SubmitFrame();
            Check(recalled.Sp == swapped.Sp - 2 && recalled.Cards.All(card => card.Id != reserve.Id && card.Id != supply.Id),
                "观察器在召回后清掉两张卡的占格和 SP。");
            await Capture(overlay.GetTree(), "soul-reserve-recalled.png");

            combat.Tick();
            Check(owner.TryDeploy(incoming, new BackpackPosition(left.X + 2, left.Y + 1)) &&
                owner.TryDeploy(consumable, new BackpackPosition(supplyAt.X + 1, supplyAt.Y + 1)), "部署原法术和消耗卡实例。");
            var deployed = SubmitFrame();
            var projected = deployed.Cards.Single(card => card.Id == reserve.Id);
            Check(deployed.Sp == swapped.Sp && projected.Cells.SequenceEqual([new CellSnapshot(left.X + 1, left.Y)]) &&
                projected.AmmoRemaining == 1 && projected.AmmoCapacity == 3 && projected.AssignedElements.Count == 0 &&
                consumable.GetStack() == 2, "观察器显示原卡、占格、SP、1/3 发和空蓄灵，核心消耗数量仍为 2。");
            Check(actor.GetReserveIds().Contains(reserve.Id) && actor.GetBackpackSnapshot().GetPosition(reserve.Id) == reservePlacement.Position,
                "本场往返不改写玩家保存的备战位置。");
            await Capture(overlay.GetTree(), "soul-reserve-redeployed.png");
            GD.Print("PLAYER_LOADOUT_SOUL_RESERVE_OK swap=true ammo=1/3 consume=2 lit=0 replay=true");
        }
        finally
        {
            observer?.QueueFree();
            combat.Cleanup();
            actor.Stats.RemoveModifiersBySource(modifierSource);
            reserve.BaseData.Keywords.Remove("Amount");
            reserve.BaseData.AmountMax = originalAmount;
            Check(manager.BackpackSystem.SaveDraft(actor, savedCards, savedLayout, []).Success, "恢复原样例配装。");
        }
        await Frames(overlay.GetTree(), 2);
    }

    private static void CheckResidentWounds(PlayerCardLoadout overlay, Npc actor)
    {
        actor.Stats.AddModifier("SpMax",
            StatModifier.Override(actor.GetBackpackSnapshot().Cells.Count - 1, "常驻伤口验收"));
        var fixedWound = actor.GainCard("bp_wound_wide");
        var light = actor.GainCard("bp_wound_small");
        var sameName = actor.GainCard("bp_wound_small");
        BackpackPosition FindSpace(Card card)
        {
            var layout = actor.GetBackpackSnapshot();
            var occupied = actor.GetBackpackPlacements().Values.SelectMany(cells => cells).ToHashSet();
            return layout.Cells.Values.Select(BackpackCoordinates.ToPosition).First(position =>
                NpcSystemBackpack.CellsFromPosition(card, position)
                    .All(cell => layout.Cells.ContainsKey((cell.X, cell.Y)) && !occupied.Contains(cell)));
        }
        BackpackPosition Display(BackpackPosition position)
        {
            var offset = ReadView(overlay).FieldOffset;
            return new(position.X + offset.X, position.Y + offset.Y);
        }

        var fixedAt = FindSpace(fixedWound);
        actor.PlaceBackpackCard(fixedWound.Id, fixedAt.X, fixedAt.Y);
        var lightAt = FindSpace(light);
        actor.PlaceBackpackCard(light.Id, lightAt.X, lightAt.Y);
        overlay.Open(actor);
        overlay.TakeOff(overlay.FindCard(fixedWound.Id)!);
        overlay.Place(fixedWound.Id, Display(FindSpace(fixedWound)), "board");
        overlay.TakeOff(overlay.FindCard(ReadView(overlay).MainCardId!.Value)!);
        Check(overlay.FindCard(fixedWound.Id)!.BoardPosition == Display(fixedAt) && ReadView(overlay).MainCardId.HasValue,
            "固定重伤不能拖动、取下或随主功法收起。");

        var movedLight = FindSpace(light);
        overlay.Place(light.Id, Display(movedLight), "board");
        Press(overlay.GetNode<Button>("%SaveButton"));
        Check(actor.GetBackpackCardPosition(light.Id) == lightAt &&
            overlay.GetNode<Label>("%Notice").Text.Contains(sameName.Id.ToString()), "漏装同名常驻实例时保留原布局并报出实例。");
        overlay.Place(sameName.Id, Display(lightAt), "board");
        Press(overlay.GetNode<Button>("%SaveButton"));
        Check(actor.GetBackpackCardPosition(light.Id) == movedLight && actor.GetBackpackCardPosition(sameName.Id) == lightAt,
            "两张同名伤都装上后，轻伤的新位置可以保存。");

        var pending = actor.GainCard("bp_wound_wide");
        var origin = FindSpace(pending);
        var liveLayout = NpcMgr.Instance.BackpackSystem.GetData(actor.Id);
        var cell = BackpackCoordinates.ToCell(origin);
        liveLayout.PendingWounds.Add(pending.Id, new(cell.X - liveLayout.MainOrigin.X, cell.Y - liveLayout.MainOrigin.Y));
        overlay.Open(actor);
        Check(overlay.GetNode<Label>("%Notice").Text.Contains("等待腾位"), "打开窗口时显示待装配重伤。");
        overlay.Place(pending.Id, Display(origin), "board");
        Check(actor.GetBackpackCardPosition(pending.Id) == null, "玩家不能自行摆放待装配重伤。");
        overlay.TakeOff(overlay.FindCard(sameName.Id)!);
        Check(actor.GetBackpackCardPosition(pending.Id) == null && actor.GetBackpackCardPosition(sameName.Id) == lightAt,
            "自动补放不能提交漏装另一张常驻伤口的草稿。");
        overlay.Place(sameName.Id, Display(lightAt), "board");
        Check(actor.GetBackpackCardPosition(pending.Id) == origin, "合法草稿触发自动补位并提交重伤。");
        overlay.Open(actor);
        Check(overlay.FindCard(pending.Id)!.BoardPosition == Display(origin), "重载配装时保留自动落位坐标。");
        GD.Print("PLAYER_LOADOUT_RESIDENT_WOUNDS_OK");
    }

    private static async Task CheckPinnedRewardNodes(PlayerCardLoadout overlay, Npc actor)
    {
        var tree = overlay.GetTree();
        var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        var definition = CultivationDefineMgr.Instance.Get("mu_fa");
        var original = definition.Points;
        var beforeBooks = actor.GetAllSlots().Select(book => book.Id).ToHashSet();
        try
        {
            // 两个奖励共享阈值，点击位置仍须对应各自的原序号。
            int threshold = definition.MaxPoint / 2;
            definition.Points =
            [
                new() { Threshold = threshold, RefId = "card_jin_slash" },
                new() { Threshold = threshold, RefId = "card_jin_needle" }
            ];
            CultivationMgr.Instance.AddCultivation(actor, definition.ID, threshold);
            CultivationMgr.Instance.AddCultivation(actor, definition.ID, threshold);
            var books = actor.GetAllSlots().Where(book => !beforeBooks.Contains(book.Id)).ToArray();
            await Frames(tree, 2);
            int? main = ReadView(overlay).MainCardId;
            int? practicing = actor.GetNowGongFaData()?.Id;
            Check(books.Length == 2 && books.All(book => book.Id != main), "准备两册同名非主功法。");

            overlay.ShowDetails(library, overlay.FindCard(books[0].Id)!, false);
            await Frames(tree, 3);
            var layer = tree.Root.GetNode<DetailTips>("ClientDetailTips");
            var hover = layer.GetChildren().OfType<CardTip>().Single(panel => panel.IsVisibleInTree());
            Check(!hover.GetNode<Control>("%RewardMilestones").Visible, "普通悬浮详情保留只读展示。");
            overlay.ShowDetails(library, overlay.FindCard(books[0].Id)!, true);
            await Frames(tree, 3);
            var first = layer.GetChildren().OfType<CardTip>().Single(panel => panel.IsVisibleInTree());
            overlay.ShowDetails(library, overlay.FindCard(books[1].Id)!, true);
            await Frames(tree, 4);
            var second = layer.GetChildren().OfType<CardTip>().Single(panel => panel.IsVisibleInTree() && panel != first);
            var marks = second.GetNode<CultivationRewardMilestones>("%RewardMilestones");
            Vector2 At(float y) => marks.GetGlobalTransformWithCanvas() *
                new Vector2(marks.Size.X * threshold / definition.MaxPoint, y);
            Check(first.GetNode<CultivationRewardMilestones>("%RewardMilestones").IsProcessing() &&
                marks.IsProcessing(), "同名功法分别明灭显示自己的待领节点。");
            await HoverUntil(tree, () => At(53), () => marks.TooltipText.Contains("金针"));
            Check(marks.TooltipText == $"{threshold} 点 · 金针", $"同阈值第二节点悬停错误：{marks.TooltipText}。");
            int count = actor.GetAllCards().Count;
            Click(tree.Root, At(53));
            Check(books[1].GetRewards()!.GetSelected(1) == "card_jin_needle" &&
                books[1].GetRewards()!.GetSelected(0) == null && marks.IsProcessing() &&
                actor.GetAllCards().Count == count + 1, "点下排节点只领取第二册的第二份奖励。");
            string slashName = CardDefineMgr.Instance.Get("card_jin_slash").DisplayName;
            await HoverUntil(tree, () => At(6), () => marks.TooltipText.Contains(slashName));
            Check(marks.TooltipText == $"{threshold} 点 · {slashName}", "同阈值第一节点仍可悬停。");
            Click(tree.Root, At(6));
            var firstRewards = books[0].GetRewards()!;
            Check(books[1].GetRewards()!.GetSelected(0) == "card_jin_slash" && !marks.IsProcessing() &&
                firstRewards.Nodes.All(index => firstRewards.GetSelected(index) == null) &&
                actor.GetAllCards().Count == count + 2 && ReadView(overlay).MainCardId == main &&
                actor.GetNowGongFaData()?.Id == practicing, "领取只改第二册节点与持卡，修炼及出战选择保持原样。");
            GD.Print("PLAYER_LOADOUT_PINNED_REWARD_NODES_OK same_threshold=two_hit_targets same_name=independent");
        }
        finally
        {
            DetailTips.ClearPinnedCards(overlay);
            foreach (var book in actor.GetAllSlots().Where(book => !beforeBooks.Contains(book.Id)))
                actor.RemoveCard(actor.GetAllCards().Single(card => card.Id == book.Id));
            definition.Points = original;
        }
    }

    private static async Task CheckCultivationWeek(PlayerCardLoadout overlay, Npc actor)
    {
        var tree = overlay.GetTree();
        var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        var gold = ReadView(overlay).Cards.Single(card => card.DefineId == "jin_fa");
        overlay.ShowDetails(library, gold, true);
        await Frames(tree, 3);
        var panel = tree.Root.GetNode<DetailTips>("ClientDetailTips").GetChildren().OfType<Control>()
            .Single(control => control.IsVisibleInTree());
        var practice = panel.GetNode<CheckButton>("%Practice");
        Click(tree.Root, practice.GetGlobalTransformWithCanvas() * (practice.Size / 2));
        Check(actor.GetNowGongFaData()?.Id == gold.Id, "从固定详情选中金法后开始准备过周。");

        var manager = NpcMgr.Instance;
        var plane = PlaneMgr.Instance.MainPlane;
        var tile = plane.Tiles.Keys.First(plane.CanWalk);
        Check(manager.PositionSystem.TryPlace(actor.Id, plane.Id.Value, tile), "把玩家放进实际世界周。");
        actor.Stats.SetBase("WuXing", 10);
        var before = actor.PracticeData.RealmProgress;
        int needles = actor.GetAllCards().Count(card => card.DefineId == "card_jin_needle");
        Check(manager.BehaviorSystem.TryStartWork(actor.Id) &&
            WorldMgr.AdvanceWeek().Npcs.Single(row => row.NpcId == actor.Id).Kind == "worked", "通过世界入口结算工作周。");
        Check(actor.GetNowGongFaData()?.CurrentPoint == 50 && actor.PracticeData.RealmProgress == before + 10 &&
            actor.GetAllCards().Count(card => card.DefineId == "card_jin_needle") == needles &&
            panel.GetNode<Label>("%Cultivation").Text.Contains("50/100"),
            "世界周刷新已固定的功法进度，金针仍在节点待领。");
        var marks = panel.GetNode<CultivationRewardMilestones>("%RewardMilestones");
        await Frames(tree, 2);
        Vector2 NeedleNode() => marks.GetGlobalTransformWithCanvas() * new Vector2(marks.Size.X * .5f, 6);
        await HoverUntil(tree, NeedleNode, () => marks.TooltipText == "50 点 · 金针");
        Check(marks.TooltipText == "50 点 · 金针" && marks.IsProcessing(), "过周后的固定详情应显示待领金针。");
        Click(tree.Root, NeedleNode());
        await HoverUntil(tree, NeedleNode, () => marks.TooltipText == "50 点 · 金针 · 已领取");
        Check(marks.TooltipText == "50 点 · 金针 · 已领取" && !marks.IsProcessing() &&
            actor.GetAllCards().Count(card => card.DefineId == "card_jin_needle") == needles + 1 &&
            ReadView(overlay).Cards.Count(card => card.DefineId == "card_jin_needle") == needles + 1,
            "点击固定详情进度节点后授予金针，已领提示和背包同步刷新。");
        Click(tree.Root, NeedleNode());
        Check(actor.GetAllCards().Count(card => card.DefineId == "card_jin_needle") == needles + 1 &&
            marks.TooltipText == "50 点 · 金针 · 已领取", "重复点击 50 点节点仍只有一张新金针。");
        Click(tree.Root, practice.GetGlobalTransformWithCanvas() * (practice.Size / 2));
        Check(!practice.ButtonPressed && actor.GetNowGongFaData() == null && manager.BehaviorSystem.TryStartWork(actor.Id) &&
            WorldMgr.AdvanceWeek().Npcs.Single(row => row.NpcId == actor.Id).Kind == "worked" &&
            actor.PracticeData.RealmProgress == before + 10, "停练后下一周修为不变。");
        GD.Print("PLAYER_LOADOUT_CULTIVATION_WEEK_OK node=50 stopped=true");
        DetailTips.ClearPinnedCards(overlay);
    }
}
