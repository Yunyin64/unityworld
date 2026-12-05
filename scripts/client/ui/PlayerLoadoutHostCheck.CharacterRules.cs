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
        int mainId = actor.GetCombatCardSnapshot().MainGongFaCardId!.Value;
        CultivationMgr.Instance.AddCultivation(actor, "wu_stone_body", 180);
        overlay.Open(actor);
        var cards = ReadView(overlay).Cards;
        var method = cards.Single(card => card.Id == mainId);
        var finished = cards.Single(card => card.DefineId == "wu_stone_body" && card.Id != mainId);
        var sword = cards.Single(card => card.DefineId == "card_fabao_jian");
        var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        overlay.ShowDetails(library, method, true);
        overlay.ShowDetails(library, sword, true);
        await Frames(tree, 4);

        var layer = tree.Root.GetNode<DetailTips>("ClientDetailTips");
        CardTip Tip(string title) => layer.GetChildren().OfType<CardTip>()
            .Single(panel => panel.IsVisibleInTree() && panel.GetNode<Label>("%Title").Text == title);
        var tip = Tip(method.Name);
        var backpack = tip.GetNode<GridContainer>("%Backpack");
        Check(backpack.Columns == 5 && backpack.GetChildCount() == 25 &&
            backpack.GetChild<ColorRect>(12).Color == new Color("c96f60") &&
            backpack.GetChild<ColorRect>(3).Color == new Color("cfa66a"), "磐石体特殊格应读取真实配置。");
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
        var marks = overlay.GetNode<Control>("%Milestones");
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
            actor.GetCombatCardSnapshot().MainGongFaCardId == gold.Id, "点木法同步取消金法，出战主功法保持金法。");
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
        var combat = new CombatScene();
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
                  fighter.GetField().All(card => card.Id != swordId), "战斗快照坐标或上场集合有误。");
            GD.Print("PLAYER_LOADOUT_COMBAT_OK main=(3,3) secondary=(2,2) reserve_sword_not_field");
        }
        finally { combat.Cleanup(); }
    }

    private static void CheckPathBattle(Npc actor, int cardId, bool vital)
    {
        var opponent = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get("monster_wolf_0"));
        var combat = new CombatScene();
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
        Check(manager.BehaviorSystem.TryStartWork(actor.Id) && WorldMgr.AdvanceWeek().Complete, "通过世界入口结算工作周。");
        Check(actor.GetNowGongFaData()?.CurrentPoint == 50 && actor.PracticeData.RealmProgress == before + 10 &&
            ReadView(overlay).Cards.Any(card => card.DefineId == "card_jin_needle") &&
            panel.GetNode<Label>("%Description").Text.Contains("50/100"),
            "世界周刷新已固定的功法进度，并将节点奖励显示在持有卡中。");
        Click(tree.Root, practice.GetGlobalTransformWithCanvas() * (practice.Size / 2));
        Check(!practice.ButtonPressed && actor.GetNowGongFaData() == null && manager.BehaviorSystem.TryStartWork(actor.Id) &&
            WorldMgr.AdvanceWeek().Complete && actor.PracticeData.RealmProgress == before + 10, "停练后下一周修为不变。");
        GD.Print("PLAYER_LOADOUT_CULTIVATION_WEEK_OK node=50 stopped=true");
    }
}
