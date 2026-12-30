using Godot;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace Xianxia.Client.UI;

internal static partial class PlayerLoadoutHostCheck
{
    private const string PickerMethod = "test_client_reward_picker";
    private const string PickerWeekMethod = "test_client_reward_week";
    private const string PickerOldCard = "test_client_reward_old_card";

    private static async Task CheckRewardPicker(TestHome home)
    {
        var tree = home.GetTree();
        Check(WorldMgr._domains.Count == 0, "选牌回归需要独立世界。");
        var temp = Directory.CreateTempSubdirectory("unityworld-reward-picker-");
        PlayerCardLoadout? overlay = null;
        try
        {
            WritePickerFixture(temp.FullName);
            WorldMgr.Initialize(12345, temp.FullName, preparedAssets: GameBootstrap.Assets.Catalog,
                preparedAppearance: GameBootstrap.Assets.Appearance(temp.FullName));
            WorldMgr.Start();
            var birth = NpcDefineMgr.ToBirthContext(new NpcDefine
            {
                ID = "reward-picker-player", InitRealmId = "ling_qi_refining",
                InitStat = new() { ["ShenShi"] = 20, ["QiXue"] = 10, ["TiPo"] = 10 },
                InitGongFa = [new() { DefineId = PickerMethod, CurrentPoint = 0 }]
            });
            birth.AssemblySource = NpcAssemblySource.Player;
            var actor = NpcMgr.Instance.Birth(birth);
            var main = actor.GetAllSlots().Single();
            actor.SelectMainGongFa(main.Id);
            CultivationMgr.Instance.AddCultivation(actor, PickerMethod, 75);
            var book = actor.GetAllSlots().Single(item => item.Id != main.Id);
            var oldCard = actor.GainCard(PickerOldCard);
            var scene = GD.Load<PackedScene>("res://scenes/loadout/player_card_loadout.tscn");
            overlay = scene.Instantiate<PlayerCardLoadout>();
            // 独立选牌用例与固定详情同属窗口，这样 40 层的选牌遮罩能覆盖 30 层的详情。
            home.GetWindow().AddChild(overlay);
            overlay.Open(actor);
            await Frames(tree, 3);

            var picker = overlay.GetNode<CultivationRewardPicker>("%RewardPicker");
            CardTip[] choices = [];
            var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
            var save = overlay.GetNode<Button>("%SaveButton");
            var close = overlay.GetNode<Button>("%CloseButton");
            var positions = ReadView(overlay).FieldCells.Select(BackpackCoordinates.ToPosition)
                .Where(position => position != ReadView(overlay).Dantian).ToArray();
            var firstPosition = positions.First();
            var secondPosition = positions.Last();
            overlay.Place(oldCard.Id, firstPosition, "board");
            Check(ReadView(overlay).MainCardId == main.Id && actor.GetBackpackCardPosition(oldCard.Id) == null &&
                overlay.FindCard(oldCard.Id)?.BoardPosition == firstPosition, "非主功法领奖前存在未保存的摆放草稿。");

            async Task<CultivationRewardMilestones> PinBook()
            {
                overlay.ShowDetails(library, overlay.FindCard(book.Id)!, true);
                await Frames(tree, 4);
                var panel = tree.Root.GetNode<DetailTips>("ClientDetailTips").GetChildren().OfType<CardTip>()
                    .Single(panel => panel.IsVisibleInTree());
                panel.Position = new Vector2(30, 200);
                return panel.GetNode<CultivationRewardMilestones>("%RewardMilestones");
            }

            var marks = await PinBook();
            Vector2 NodeAt(float ratio) => marks.GetGlobalTransformWithCanvas() * new Vector2(marks.Size.X * ratio, 6);
            async Task OpenNode(float ratio)
            {
                await HoverUntil(tree, () => NodeAt(ratio), () => RewardTipText(marks).Contains("2 选 1"));
                Click(tree.Root, NodeAt(ratio));
                await Frames(tree, 3);
                choices = picker.GetNode<HBoxContainer>("%Choices").GetChildren().OfType<CardTip>().ToArray();
                Check(picker.Visible && choices.Length == 2, $"点击 {ratio:P0} 的小池节点会打开两张候选。");
            }

            string[] Titles() => choices.Select(card => card.GetNode<Label>("%Title").Text).ToArray();
            var offered = book.GetRewards()!.GetCandidates(0).ToArray();
            var definitions = offered.Select(id => CardDefineMgr.Instance.Get(id)).ToArray();
            int held = actor.GetAllCards().Count;
            await OpenNode(.25f);
            Check(picker.Layer > tree.Root.GetNode<DetailTips>("ClientDetailTips").Layer &&
                picker.GetNode<ColorRect>("%Backdrop").Color.A is > 0 and < 1 &&
                choices[0].GetGlobalRect().End.X < choices[1].GetGlobalRect().Position.X &&
                Titles().SequenceEqual(definitions.Select(definition => definition.DisplayName)) &&
                actor.GetAllCards().Count == held, "背包上方压暗背景、按原顺序并排显示两张候选，打开时不授卡。");
            for (int i = 0; i < choices.Length; i++)
                Check(choices[i].GetNode<Control>("%Shape").GetChildCount() == definitions[i].GetShape().Count &&
                    choices[i].GetNode<Label>("%Description").Text == definitions[i].Desc &&
                    choices[i].GetNode<Control>("%ManaRow").Visible && choices[i].GetNode<Control>("%Mana").GetChildCount() == 1,
                    "候选卡面显示对应说明、占格和一项灵元消耗。");
            var left = choices[0].GetGlobalRect().GetCenter();
            var right = choices[1].GetGlobalRect().GetCenter();
            var beforeHover = choices[0].GetThemeStylebox("panel");
            await HoverUntil(tree, () => left, () => choices[0].GetThemeStylebox("panel") != beforeHover);
            Check(choices[0].GetThemeStylebox("panel") != beforeHover, "移到左侧卡面时高亮。");
            await Capture(tree, "cultivation-reward-picker.png");

            // 保存按钮和固定详情都在浮层下。点在它们的位置只应关闭浮层。
            Click(tree.Root, save.GetGlobalRect().GetCenter());
            Check(!picker.Visible && overlay.IsVisibleInTree() && !save.Disabled &&
                actor.GetBackpackCardPosition(oldCard.Id) == null, "暗处点击未穿透到保存按钮。");
            await OpenNode(.25f);
            int? practicing = actor.GetMainGongFa()?.Id;
            Click(tree.Root, NodeAt(.25f));
            Check(!picker.Visible && actor.GetMainGongFa()?.Id == practicing && book.GetRewards()!.IsPending(0),
                "暗处点击未穿透到固定详情的领奖节点。");
            await OpenNode(.25f);
            var shelfPosition = overlay.FindCard(book.Id)!.ShelfPosition!.Value;
            var dragStart = library.GetGlobalTransformWithCanvas() * library.GetCellCenter(shelfPosition);
            var dragEnd = save.GetGlobalRect().GetCenter();
            Move(tree.Root, dragStart, Vector2.Zero);
            Mouse(tree.Root, dragStart, MouseButton.Left, true);
            Move(tree.Root, dragEnd, dragEnd - dragStart, MouseButtonMask.Left);
            await Frames(tree, 1);
            Check(picker.Visible && !tree.Root.GuiIsDragging(), "遮罩覆盖的功法卡不能开始背包拖放。");
            Mouse(tree.Root, dragEnd, MouseButton.Left, false);
            await Frames(tree, 1);
            Check(!picker.Visible && !save.Disabled, "遮罩上的拖动结束后背包草稿依然待保存。");
            await OpenNode(.25f);
            tree.Root.PushInput(new InputEventKey { Keycode = Key.Escape, Pressed = true }, true);
            Check(!picker.Visible && overlay.IsVisibleInTree() && actor.GetAllCards().Count == held &&
                overlay.FindCard(oldCard.Id)?.BoardPosition == firstPosition, "Esc 只关闭选牌，保留待领和草稿。");
            await OpenNode(.25f);
            Check(Titles().SequenceEqual(definitions.Select(definition => definition.DisplayName)) &&
                book.GetRewards()!.GetCandidates(0).SequenceEqual(offered), "重开后仍是同一组候选、同一顺序。");

            Click(tree.Root, left);
            Click(tree.Root, right);
            Click(tree.Root, left);
            Check(book.GetRewards()!.GetSelected(0) == offered[0] && actor.GetAllCards().Count == held + 1 &&
                actor.GetAllCards().Count(card => card.DefineId == offered[0]) == 1 &&
                actor.GetAllCards().All(card => card.DefineId != offered[1]), "点击左卡一次即领取，连点和改点右卡均无重复授卡。");
            await tree.ToSignal(tree.CreateTimer(.26), SceneTreeTimer.SignalName.Timeout);
            Click(tree.Root, NodeAt(.25f));
            Check(!picker.Visible && actor.GetAllCards().Count == held + 1 && !save.Disabled &&
                overlay.FindCard(oldCard.Id)?.BoardPosition == firstPosition, "已领节点不能重开，原配装草稿仍可保存。");
            SaveLoadout(overlay);
            var savedPosition = actor.GetBackpackCardPosition(oldCard.Id);
            Check(savedPosition != null && overlay.FindCard(oldCard.Id)?.BoardPosition == firstPosition &&
                actor.GetAllCards().Count == held + 1, "保存保留摆位及已领的新卡。");

            overlay.Place(oldCard.Id, secondPosition, "board");
            Check(overlay.FindCard(oldCard.Id)?.BoardPosition == secondPosition && !save.Disabled,
                "为关闭回归准备另一份未保存的摆位。");
            await OpenNode(.50f);
            var secondOffer = book.GetRewards()!.GetCandidates(1);
            Click(tree.Root, choices[1].GetGlobalRect().GetCenter());
            Check(book.GetRewards()!.GetSelected(1) == secondOffer[1] && actor.GetAllCards().Count == held + 2,
                "点击第二个节点的右卡立即领取该卡。");
            await tree.ToSignal(tree.CreateTimer(.26), SceneTreeTimer.SignalName.Timeout);
            Click(tree.Root, close.GetGlobalRect().GetCenter());
            Check(!overlay.IsVisibleInTree(), "领取反馈结束后可以关闭背包。");
            overlay.Open(actor);
            Check(actor.GetBackpackCardPosition(oldCard.Id) == savedPosition &&
                overlay.FindCard(oldCard.Id)?.BoardPosition == firstPosition && actor.GetAllCards().Count == held + 2,
                "关闭放弃第二份摆位，已领的两张卡都保留。");

            marks = await PinBook();
            await OpenNode(.75f);
            actor.RemoveCard(actor.GetAllCards().Single(card => card.Id == book.Id));
            int afterRemoval = actor.GetAllCards().Count;
            await Frames(tree, 2);
            Click(tree.Root, choices[0].GetGlobalRect().GetCenter());
            Check(!picker.Visible && book.GetRewards() == null && actor.GetAllCards().Count == afterRemoval,
                "功法被移除后，点击过期的卡面不能发卡。");
            GD.Print("CULTIVATION_REWARD_PICKER_OK left=once right=once cancel=esc,backdrop draft=save,discard stale=rejected");
            await CheckMixedRewardWeek(overlay, actor);
            await CheckGroupedRewards(overlay, actor);
            await CheckVariableChoices(overlay, actor);
        }
        finally
        {
            if (overlay != null)
            {
                overlay.Close();
                overlay.QueueFree();
                await Frames(tree, 1);
            }
            WorldMgr.End();
            if (temp.Parent?.FullName != Path.TrimEndingDirectorySeparator(Path.GetTempPath()) ||
                !temp.Name.StartsWith("unityworld-reward-picker-", StringComparison.Ordinal))
                throw new InvalidOperationException("选牌回归临时目录异常。");
            temp.Delete(recursive: true);
        }
    }

    private static async Task CheckMixedRewardWeek(PlayerCardLoadout overlay, Npc actor)
    {
        var tree = overlay.GetTree();
        var manager = NpcMgr.Instance;
        CultivationMgr.Instance.AddCultivation(actor, PickerWeekMethod, 45);
        var book = actor.GetAllSlots().Single(item => item.DefineId == PickerWeekMethod);
        Check(actor.SelectMainGongFa(book.Id).Success, "保存用于真实过周的主功法。");
        overlay.Open(actor);
        var marks = overlay.GetNode<CultivationRewardMilestones>("%Milestones");
        var picker = overlay.GetNode<CultivationRewardPicker>("%RewardPicker");
        var close = overlay.GetNode<Button>("%CloseButton");
        Vector2 NodeAt(float ratio) => marks.GetGlobalTransformWithCanvas() * new Vector2(marks.Size.X * ratio, 6);

        var plane = PlaneMgr.Instance.MainPlane;
        Check(manager.PositionSystem.TryPlace(actor.Id, plane.Id.Value, plane.Tiles.Keys.First(plane.CanWalk)),
            "将玩家放进真实世界周。");
        actor.Stats.SetBase("WuXing", 10 + 35 * 36 / 2); // 加值 +35，一周跨过两档奖励。
        int held = actor.GetAllCards().Count;
        int realm = actor.PracticeData.RealmProgress;
        Check(book.CurrentPoint == 45 && !book.GetRewards()!.Nodes.Any() && !marks.IsProcessing(),
            "45 点时两个节点均未解锁。");
        WorkOneWeek(actor);
        var pending = book.GetRewards()!;
        Check(book.CurrentPoint == 85 && actor.PracticeData.RealmProgress == realm + 40 && marks.IsProcessing() &&
            pending.GetCandidates(0).SequenceEqual(["card_jin_needle"]) && pending.GetCandidates(1).Count == 2 &&
            pending.Nodes.All(i => pending.GetSelected(i) == null) && actor.GetAllCards().Count == held,
            "真实周 45 → 85，50 点固定与 80 点双选同时亮起，授卡增量为零。");

        // 窗口验收记录两个动画时相，便于直接核对节点的明灭。
        if (DisplayServer.GetName() != "headless")
        {
            await tree.ToSignal(tree.CreateTimer(.43), SceneTreeTimer.SignalName.Timeout);
            await Capture(tree, "reward-week-01-pending.png");
            await tree.ToSignal(tree.CreateTimer(.90), SceneTreeTimer.SignalName.Timeout);
            await Capture(tree, "reward-week-02-pulse.png");
        }
        await HoverUntil(tree, () => NodeAt(.80f), () => RewardTipText(marks) == "80 点奖励 · 抽取卡牌（2 选 1）");
        Check(RewardTipText(marks) == "80 点奖励 · 抽取卡牌（2 选 1）", "80 点节点悬停显示双选奖励。");
        Click(tree.Root, NodeAt(.80f));
        await Frames(tree, 3);
        Check(picker.Visible && actor.GetAllCards().Count == held, "打开 80 点候选后持卡仍未增加。");
        await Capture(tree, "reward-week-03-picker.png");
        var chosen = picker.GetNode<HBoxContainer>("%Choices").GetChildren().OfType<CardTip>().Last();
        Click(tree.Root, chosen.GetGlobalRect().GetCenter());
        var afterChoice = book.GetRewards()!;
        Check(afterChoice.GetSelected(1) == pending.GetCandidates(1)[1] && afterChoice.GetSelected(0) == null &&
            actor.GetAllCards().Count == held + 1 && marks.IsProcessing(), "先领 80 点，增加一张，50 点仍发光待领。");
        await tree.ToSignal(tree.CreateTimer(.26), SceneTreeTimer.SignalName.Timeout);
        Click(tree.Root, close.GetGlobalRect().GetCenter());
        Check(!overlay.IsVisibleInTree(), "关闭背包后保留节点奖励。");
        overlay.Open(actor);
        await Frames(tree, 2);
        Check(ReadView(overlay).MainCardId == book.Id && actor.GetAllCards().Count == held + 1,
            "重开背包仍是原册，并保留已领的卡。");
        await HoverUntil(tree, () => NodeAt(.50f), () => RewardTipText(marks) == "50 点奖励 · 金针");
        Check(RewardTipText(marks) == "50 点奖励 · 金针", "50 点固定奖励在重开后仍可单独领取。");
        Click(tree.Root, NodeAt(.50f));
        Click(tree.Root, NodeAt(.50f));
        var complete = book.GetRewards()!;
        Check(!picker.Visible && !marks.IsProcessing() && actor.GetAllCards().Count == held + 2 &&
            complete.GetSelected(0) == "card_jin_needle" && complete.GetSelected(1) == afterChoice.GetSelected(1),
            "再领 50 点只增加一张，两份奖励各自保留记录，已领节点停亮。");
        // 切到法术栏，把两张到账的奖励和停亮节点一起记录下来。
        overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 1;
        await Frames(tree, 2);
        await Capture(tree, "reward-week-04-claimed.png");
        GD.Print("CULTIVATION_REWARD_MIXED_WEEK_OK points=45->85 realm=+40 order=80,50 reward_cards=0,1,2");
    }

    private static async Task CheckGroupedRewards(PlayerCardLoadout overlay, Npc actor)
    {
        var tree = overlay.GetTree();
        var method = CultivationDefineMgr.Instance.Get("Ling_WuXinLunZhuan");
        // 上个用例保留了矩形盘角落的卡，换到六边形盘前先把它收回。
        var previous = actor.GetAllCards().Single(c => c.DefineId == PickerOldCard);
        Check(actor.UnassignCard(previous.Id).Success, "收回前一轮用于验证保存的卡");
        CultivationMgr.Instance.AddCultivation(actor, method.ID, method.Points[2].Threshold);
        var book = actor.GetAllSlots().Single(item => item.DefineId == method.ID);
        Check(actor.SelectMainGongFa(book.Id).Success, "同阈值测试须先装上五行轮转功");
        // 模拟同阈值的第一项已经发放且该法术已离手，只补领另一项。
        Check(book.TryClaimReward(actor, 2, method.Points[2].RefId), "独立领取第一张固定卡");
        int? prior = book.GetRewards()!.GetGrantedCardId(2);
        actor.RemoveCard(actor.GetAllCards().Single(card => card.Id == prior));
        overlay.Open(actor);
        await Frames(tree, 3);
        var marks = overlay.GetNode<CultivationRewardMilestones>("%Milestones");
        Vector2 At(int i) => marks.GetGlobalTransformWithCanvas() *
            new Vector2(marks.Size.X * method.Points[i].Threshold / method.MaxPoint, 6);
        int held = actor.GetAllCards().Count;
        await HoverUntil(tree, () => At(2), () => RewardTipText(marks).Contains("灵盾术"));
        Check(RewardTipText(marks).Contains("已领取") && RewardTipText(marks).Contains("待领取"),
            $"部分已领仍有同一入口，实际提示 {RewardTipText(marks)}，命中 {tree.Root.GuiGetHoveredControl()?.GetPath()}");
        Click(tree.Root, At(2));
        Click(tree.Root, At(2));
        var after = book.GetRewards()!;
        Check(after.GetGrantedCardId(2) == prior && !actor.GetAllCards().Any(card => card.Id == prior) &&
            after.GetGrantedCardId(3) is int id && overlay.FindCard(id)?.ShelfPosition != null &&
            actor.GetAllCards().Count == held + 1, "只补入缺少的灵盾术并定位到真实卡牌");
        int draw = actor.GetBaseManaDraw();
        var tip = GD.Load<PackedScene>("res://scenes/ui/CardTip.tscn").Instantiate<CardTip>();
        tip.Bind(overlay.Describe(overlay.FindCard(book.Id)!));
        Check(!tip.GetNode<Control>("%GongFaStats").Visible, "到达门槛但尚未领取时不显示修炼加成");
        await HoverUntil(tree, () => At(1), () => RewardTipText(marks).Contains("灵元抽取数 +1"));
        Check(RewardTipText(marks).Contains("待领取"), "属性节点按配置生成名称和增量");
        Check(PlayerLoadoutAttributes.RewardName(new CultivationPointDefine
        {
            Type = CultivationPointType.Modifier,
            StatModifiers = [new() { StatId = "QiXue", Value = 2 },
                new() { StatId = "TiPo", Type = UnityWorld.Core.ModifierType.Percent, Value = .1f }]
        }) == "气血 +2，体魄 +10%", "同一节点按配置顺序列出多项属性和百分比");
        Click(tree.Root, At(1));
        Click(tree.Root, At(1));
        Check(book.GetRewards()!.GetSelected(1) == $"gongfa:{book.Id}:1" && actor.GetBaseManaDraw() > draw &&
            actor.GetAllCards().Count == held + 1, "属性节点不创建卡牌");
        Check(tip.Bind(overlay.Describe(overlay.FindCard(book.Id)!)) && tip.GetNode<Control>("%GongFaStats").Visible &&
            tip.GetNode<Label>("%GongFaStatsLabel").Text == "修炼加成" &&
            tip.GetNode<Label>("%GongFaStatsText").Text == "灵元抽取数 +1", "领取后进度不变，本册详情仍立即更新加成");
        var spell = CardDefineMgr.Instance.Get("card_ling_lun_zhuan_wan_yong");
        tip.Bind(CardTipData.Definition(spell, null, null, spell.GetShape(), null, PlayerLoadoutAttributes.RewardName));
        Check(tip.GetNode<Label>("%ShapeLabel").Text == "形状" && tip.GetNode<Label>("%ManaLabel").Text == "灵元" &&
            !tip.GetNode<Control>("%Counts").Visible && tip.GetNode<Label>("%Mana/Cost_None/Amount").Text.Contains("×1") &&
            !tip.GetNode<Control>("%GongFaStats").Visible && !tip.GetNode<Control>("%ProgressRow").Visible,
            "切换万用转化后保留一枚灵元的费用，不残留功法栏目");
        var stone = CardDefineMgr.Instance.Get("card_item_lingshi");
        var item = CardTipData.Definition(stone, null, null, stone.GetShape(), null, PlayerLoadoutAttributes.RewardName);
        tip.Bind(item with { Stack = 3, CanSplit = true });
        Check(tip.HasNode("%Details/Split") && tip.GetNode<Label>("%Counts/Quantity/Value").Text == "×3", "多件灵石可见数量和拆分操作");
        tip.Bind(item with { Stack = 1 });
        Check(!tip.GetNode<Control>("%Counts").Visible && !tip.HasNode("%Details/Split") &&
            tip.GetNode<Label>("%Mana/Cost_None/Amount").Text.Contains("×1"), "仅剩一件时隐藏数量和拆分，保留单枚灵元消耗");
        tip.Free();
    }

    private static async Task CheckVariableChoices(PlayerCardLoadout overlay, Npc actor)
    {
        var tree = overlay.GetTree();
        var picker = overlay.GetNode<CultivationRewardPicker>("%RewardPicker");
        var marks = overlay.GetNode<CultivationRewardMilestones>("%Milestones");
        actor.Stats.SetBase("GongFaDrawBase", 3);
        foreach (var (insight, count) in new[] { (7, 1), (10, 3), (13, 5), (7, 1) })
        {
            actor.Stats.SetBase("WuXing", insight);
            CultivationMgr.Instance.AddCultivation(actor, "test_reward_many", 50);
            var book = actor.GetAllSlots().Last();
            Check(actor.SelectMainGongFa(book.Id).Success, "切到本次抽选夹具");
            overlay.Open(actor);
            await Frames(tree, 3);
            var offer = book.GetRewards()!.GetCandidates(0);
            int held = actor.GetAllCards().Count;
            Vector2 Center() => marks.GetGlobalTransformWithCanvas() * new Vector2(marks.Size.X * .5f, 6);
            Click(tree.Root, Center());
            await Frames(tree, 3);
            Check(picker.Visible && offer.Count == count && actor.GetAllCards().Count == held &&
                book.GetRewards()!.IsPending(0), $"打开 {count} 选一，单候选也不提前发卡");
            picker.Dismiss();
            actor.Stats.SetBase("WuXing", 16);
            Click(tree.Root, Center());
            await Frames(tree, 3);
            var cards = picker.GetNode<HBoxContainer>("%Choices").GetChildren().OfType<CardTip>().ToArray();
            Check(cards.Length == count && cards.Select(card => card.GetNode<Label>("%Title").Text)
                .SequenceEqual(offer.Select(id => CardDefineMgr.Instance.Get(id).DisplayName)), "关闭后按原候选及顺序重开");
            var scroll = picker.GetNode<ScrollContainer>("%ChoiceScroll");
            scroll.ScrollHorizontal = (int)scroll.GetHScrollBar().MaxValue;
            await Frames(tree, 2);
            Click(tree.Root, cards[^1].GetGlobalRect().GetCenter());
            Check(book.GetRewards()!.GetSelected(0) == offer[^1] && actor.GetAllCards().Count == held + 1,
                $"选中 {count} 个选项的末张只增加一张卡");
            await tree.ToSignal(tree.CreateTimer(.26), SceneTreeTimer.SignalName.Timeout);
        }
    }

    private static void WritePickerFixture(string root)
    {
        string data = Path.Combine(root, "Data");
        string source = Path.Combine(GameBootstrap.ResolveDataRoot(), "Data");
        foreach (string path in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string destination = Path.Combine(data, Path.GetRelativePath(source, path));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(path, destination);
        }
        File.WriteAllText(Path.Combine(data, "Card", "reward-picker-fixture.json"), """
            [
              {"ID":"test_client_reward_picker","DisplayName":"试炼功法","SizeShape":"1","Keywords":["GongFa","Passive"]},
              {"ID":"test_client_reward_week","DisplayName":"周修试炼","SizeShape":"1","Keywords":["GongFa","Passive"]},
              {"ID":"test_client_reward_old_card","DisplayName":"旧牌","SizeShape":"1","Keywords":["FaShu","Passive"]},
              {"ID":"test_reward_many","DisplayName":"悟性选牌","SizeShape":"1","Keywords":["GongFa","Passive"]},
              {"ID":"test_choice_0","DisplayName":"试金诀","SizeShape":"1","Keywords":["FaShu","Passive"],"Tags":["多张候选验收"]},
              {"ID":"test_choice_1","DisplayName":"试木诀","SizeShape":"1","Keywords":["FaShu","Passive"],"Tags":["多张候选验收"]},
              {"ID":"test_choice_2","DisplayName":"试水诀","SizeShape":"1","Keywords":["FaShu","Passive"],"Tags":["多张候选验收"]},
              {"ID":"test_choice_3","DisplayName":"试火诀","SizeShape":"1","Keywords":["FaShu","Passive"],"Tags":["多张候选验收"]},
              {"ID":"test_choice_4","DisplayName":"试土诀","SizeShape":"1","Keywords":["FaShu","Passive"],"Tags":["多张候选验收"]},
              {"ID":"test_client_reward_a","DisplayName":"流金诀","Desc":"凝聚金灵，击破护盾。","SizeShape":"1","ManaCost":{"Jin":1},"Keywords":["FaShu","Passive"],"Tags":["客户端选牌验收"]},
              {"ID":"test_client_reward_b","DisplayName":"生木诀","Desc":"引木灵绕身，护持经脉。","SizeShape":"3","ManaCost":{"Mu":2},"Keywords":["FaShu","Passive"],"Tags":["客户端选牌验收"]}
            ]
            """);
        File.WriteAllText(Path.Combine(data, "Practice", "GongFa", "reward-picker-fixture.json"), """
            [
              {"ID":"test_client_reward_picker","DisplayName":"试炼功法","PathType":"Ling","RealmLevel":1,
               "ScanMode":"TopDown","BackpackShape":"Rect5","MaxPoint":100,"Points":[
                {"Threshold":25,"Type":"CardDraw","RequiredTags":["客户端选牌验收"]},
                {"Threshold":50,"Type":"CardDraw","RequiredTags":["客户端选牌验收"]},
                {"Threshold":75,"Type":"CardDraw","RequiredTags":["客户端选牌验收"]}
              ]},
              {"ID":"test_reward_many","DisplayName":"悟性选牌","PathType":"Ling","RealmLevel":1,
               "ScanMode":"TopDown","BackpackShape":"Rect5","MaxPoint":100,"Points":[{"Threshold":50,"Type":"CardDraw","RequiredTags":["多张候选验收"]}]},
              {"ID":"test_client_reward_week","DisplayName":"周修试炼","PathType":"Ling","RealmLevel":1,
               "ScanMode":"TopDown","BackpackShape":"Rect5","MaxPoint":100,"Points":[
                {"Threshold":50,"Type":"Card","RefId":"card_jin_needle"},
                {"Threshold":80,"Type":"CardDraw","RequiredTags":["客户端选牌验收"]}
              ]}
            ]
            """);
    }
}
