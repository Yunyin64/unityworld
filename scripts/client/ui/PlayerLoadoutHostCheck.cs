using Godot;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>通过首页和另一个宿主验证配装窗口的角色、输入和世界边界。</summary>
internal static class PlayerLoadoutHostCheck
{
    internal static async Task Run(TestHome home)
    {
        var tree = home.GetTree();
        try
        {
            if (DisplayServer.GetName() == "headless") tree.Root.Size = new Vector2I(1920, 1080);
            await Frames(tree, 2);
            Check(tree.Root.GetVisibleRect().Size == new Vector2(1920, 1080), "配装检查需要 1920×1080 的视口。");
            Check(WorldMgr._domains.Count == 0, "首页空闲时已有世界。");
            string source = Path.Combine(GameBootstrap.ResolveDataRoot(), "Data", "Npc", "Test.json");
            byte[] before = SHA256.HashData(File.ReadAllBytes(source));
            var entry = home.GetNode<Button>("%CardLoadout");
            Press(entry);
            await Frames(tree, 2);
            var overlay = home.GetChildren().OfType<PlayerCardLoadout>().Single();
            var actor = NpcMgr.Instance.GetAll().Single(npc =>
                npc.GetAllCards().Count(card => card.DefineId == "card_jin_slash") == 2);
            int actorId = actor.Id, held = actor.GetAllCards().Count;
            Check(held > 5 && overlay.IsVisibleInTree(), "未打开真实角色配装。");
            if (DisplayServer.GetName() == "headless") tree.Root.NotifyMouseEntered();
            await Capture(tree, "empty-dantian.png");
            var sword = await CheckGrid(overlay, actor);

            Press(overlay.GetNode<Button>("%CloseButton"));
            await Frames(tree, 2);
            Check(!home.GetChildren().OfType<PlayerCardLoadout>().Any(), "首页子窗口未释放。");
            Press(entry);
            await Frames(tree, 2);
            overlay = home.GetChildren().OfType<PlayerCardLoadout>().Single();
            Check(ReferenceEquals(NpcMgr.Instance.GetById(actorId), actor) &&
                actor.GetAllCards().Count == held, "重开后更换了角色或重复发卡。");
            Check(ReadView(overlay).Cards.Single(card => card.Id == sword).BoardPosition == new BackpackPosition(1, 1),
                "重开后备战长剑的位置丢失。");
            CheckCombat(actor, sword);
            var board = overlay.GetNode<PlayerLoadoutGrid>("%BoardGrid");
            var dantian = ReadView(overlay).Dantian;
            Click(tree.Root, board.GetGlobalTransformWithCanvas() * board.GetCellCenter(dantian), MouseButton.Right);
            await Frames(tree, 2);
            var cleared = ReadView(overlay);
            Check(cleared.MainCardId == null && cleared.Cards.All(card => card.BoardPosition == null &&
                    (card.IsEquipmentForm ? card.ShelfPosition == null : card.ShelfPosition.HasValue)),
                "右键取下主功法后，仍有卡留在功法盘。");
            Check(actor.GetFieldIds().Count == 2, "取下主功法的草稿提前影响了角色。");
            SaveLoadout(overlay);
            Check(actor.GetFieldIds().Count == 0, "保存后主功法仍在角色的配装中。");
            GD.Print("PLAYER_LOADOUT_MAIN_REMOVAL_OK board=empty cards=returned");
            await CheckEquipmentForms(overlay, actor, sword);
            await CheckPathDrops(overlay, actor, sword);
            Press(overlay.GetNode<Button>("%CloseButton"));
            await Frames(tree, 2);

            await CheckShelfShapes(home, entry, actor);
            await CheckEmbeddedHost(home, actor);
            Press(home.GetNode<Button>("%LeaveLoadoutSession"));
            Check(WorldMgr._domains.Count == 0, "结束配装测试后世界仍存活。");
            Check(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source))), "配装编辑写入了源模板。");
            GD.Print($"PLAYER_LOADOUT_HOME_OK actor={actorId} cards={held} world=disposed");
            Press(home.GetNode<Button>("%MapTest"));
            for (int frame = 0; frame < 12 && tree.CurrentScene?.SceneFilePath != GameBootstrap.ExplorationScene; frame++)
                await Frames(tree, 1);
            Check(tree.CurrentScene?.SceneFilePath == GameBootstrap.ExplorationScene && WorldMgr._domains.Count > 0,
                "既有地图工具没有正常打开。");
            GD.Print("PLAYER_LOADOUT_HOME_MAP_REGRESSION_OK");
            tree.Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"PLAYER_LOADOUT_HOST_FAILED {error}");
            tree.Quit(1);
        }
    }

    private static async Task<int> CheckGrid(PlayerCardLoadout overlay, Npc actor)
    {
        var tree = overlay.GetTree();
        var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        var board = overlay.GetNode<PlayerLoadoutGrid>("%BoardGrid");
        var bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        var original = ReadView(overlay);
        PlayerLoadoutCardView Card(string id) => original.Cards.Single(card => card.DefineId == id);
        var gold = Card("jin_fa");
        var wood = Card("mu_fa");
        var sword = Card("card_fabao_jian");
        var slash = original.Cards.First(card => card.DefineId == "card_jin_slash");
        Vector2 Position(PlayerLoadoutGrid grid, BackpackPosition? spot) =>
            grid.GetGlobalTransformWithCanvas() * grid.GetCellCenter(spot ?? throw new InvalidOperationException("测试卡缺少格位。"));
        await CheckFilters(overlay, original);

        Vector2 woodCenter = Position(library, wood.ShelfPosition);
        Move(tree.Root, woodCenter - Vector2.One, Vector2.One);
        await Frames(tree, 1);
        Move(tree.Root, woodCenter, Vector2.One);
        await Frames(tree, 3);
        var layer = tree.Root.GetNodeOrNull<DetailTips>("ClientDetailTips");
        Check(layer?.GetChildren().OfType<Control>().Any(panel => panel.GetNodeOrNull<Label>("%Title")?.Text == wood.Name) == true,
            $"悬停木法未显示真实卡详情。窗口 {tree.Root.GetVisibleRect()}。卡格 {library.GetGlobalRect()}。目标 {Position(library, wood.ShelfPosition)}。实际命中 {tree.Root.GuiGetHoveredControl()?.GetPath()}。");
        Click(tree.Root, Position(library, wood.ShelfPosition));
        Click(tree.Root, Position(bag, sword.ShelfPosition));
        await Frames(tree, 2);
        Check(layer!.GetChildren().OfType<Control>().Count(panel => panel.IsVisibleInTree()) == 2, "未同时固定木法与长剑详情。");
        await Capture(tree, "pinned-cards.png");
        DetailTips.ClearPinnedCards(overlay);
        await Frames(tree, 1);

        Check(original.MainCardId == null && original.BoardWidth == 11 && original.BoardHeight == 11 &&
            original.Dantian == new BackpackPosition(6, 6), "空丹田应使用居中的 11×11 展示盘。");
        Move(tree.Root, Position(board, original.Dantian), Vector2.Zero);
        var beforeDrag = tree.Root.GuiGetHoveredControl()?.GetPath();
        await Drag(tree, Position(library, gold.ShelfPosition), Position(board, original.Dantian));
        Check(ReadView(overlay).MainCardId == gold.Id,
            $"未通过格盘拖动立主功法。中盘 {board.GetGlobalRect()} 目标 {Position(board, original.Dantian)}。拖动前后命中 {beforeDrag} / {tree.Root.GuiGetHoveredControl()?.GetPath()}。界面提示 {overlay.GetNode<Label>("%Notice").Text}");
        await Capture(tree, "placed-shelf-card.png");
        await CheckAttributes(overlay, actor);
        await Drag(tree, Position(library, wood.ShelfPosition), Position(board, new BackpackPosition(5, 5)));
        Check(ReadView(overlay).Cards.Single(card => card.Id == wood.Id).IsField && actor.GetFieldIds().Count == 0,
            "木法应该只摆进草稿。");
        var outside = new BackpackPosition(1, 1);
        await Drag(tree, Position(bag, sword.ShelfPosition), Position(board, outside));
        SaveLoadout(overlay);
        Check(actor.GetFieldSize() == 2, "保存后，应只有金法和木法上场。");
        Check(actor.GetNowGongFaData()?.Id == gold.Id, "保存首本主功法后自动选为当前修炼功法。");
        overlay.ShowDetails(library, gold, true);
        overlay.ShowDetails(library, wood, true);
        await Frames(tree, 3);
        CheckButton Practice(string name) => layer!.GetChildren().OfType<Control>()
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
        var cross = new BackpackPosition(3, 4);
        await Drag(tree, Position(board, outside), Position(board, cross));
        SaveLoadout(overlay);
        Check(ReadView(overlay).Cards.Single(card => card.Id == sword.Id).BoardPosition == cross &&
            actor.GetBackpackCardPosition(sword.Id) == null && overlay.GetNode<Label>("%Notice").Text.Contains("重叠"),
            "跨区草稿应留在窗口，保存时才报告冲突。");
        float originalSpBonus = actor.Stats.GetOrCreateEntry("SpMax").AddValue;
        actor.Stats.SetBase("SpMax", originalSpBonus + 3 - actor.GetSpMax());
        try
        {
            Check(actor.GetSpMax() == 3, "没有为超出 SP 测试设置到 3 点上限。");
            var inside = new BackpackPosition(4, 4);
            await Drag(tree, Position(board, cross), Position(board, inside));
            Check(ReadView(overlay).Cards.Single(card => card.Id == sword.Id).BoardPosition == inside,
                "超出 SP 的改动应该仍在草稿中。");
            SaveLoadout(overlay);
            Check(actor.GetFieldSize() == 2 && overlay.GetNode<Label>("%Notice").Text.Contains("SP"),
                "超出 SP 时保存应失败，角色仍使用旧配装。");
            await Capture(tree, "save-rejected.png");
        }
        finally { actor.Stats.SetBase("SpMax", originalSpBonus); }
        SaveLoadout(overlay);
        Check(actor.GetFieldSize() == 4, "容量恢复后应能保存原草稿。");
        var libraryTabs = overlay.GetNode<TabBar>("%LibraryTabs");
        libraryTabs.CurrentTab = 1;
        await Frames(tree, 1);
        await Drag(tree, Position(library, slash.ShelfPosition), Position(board, new BackpackPosition(5, 4)));
        SaveLoadout(overlay);
        Check(!actor.GetFieldIds().Contains(slash.Id) && actor.GetFieldSize() == 4 &&
              overlay.GetNode<Label>("%Notice").Text.Contains("重叠"), "长剑末格发生碰撞时应阻止保存。");
        var freeSpell = new BackpackPosition(8, 8);
        await Drag(tree, Position(library, slash.ShelfPosition), Position(board, freeSpell));
        Click(tree.Root, Position(board, freeSpell), MouseButton.Right);
        SaveLoadout(overlay);
        libraryTabs.CurrentTab = 0;
        await Frames(tree, 1);

        var incompatible = actor.GainCard("bp_main_8x3");
        GongFaMgr.Instance.InstantiateFromDefine(incompatible.Id, CultivationDefineMgr.Instance.Get(incompatible.DefineId));
        await Frames(tree, 3);
        var beforeSwap = ReadView(overlay);
        var replacement = beforeSwap.Cards.Single(card => card.Id == incompatible.Id);
        await Drag(tree, Position(library, replacement.ShelfPosition), Position(board, beforeSwap.Dantian));
        Check(ReadView(overlay).MainCardId == incompatible.Id, "更换主功法的草稿没有显示。");
        SaveLoadout(overlay);
        Check(actor.GetCombatCardSnapshot().MainGongFaCardId == gold.Id &&
            actor.GetBackpackCardPosition(sword.Id) == new BackpackPosition(1, 1), "换主保存失败时改变了实际出战配置。");
        Check(actor.GetNowGongFaData() == null, "普通保存、获得新书与失败的换主保存都保留停练状态。");
        await Drag(tree, Position(library, gold.ShelfPosition), Position(board, ReadView(overlay).Dantian));
        SaveLoadout(overlay);
        actor.RemoveCard(incompatible);
        await Frames(tree, 1);

        Check(actor.GetAllCards().All(card => card.ParentCardId != sword.Id ||
            card.BaseData.MainKeyword != CardMainKeyword.ZhaoShi), "灵修功法区的长剑提前发放了招式。");
        Click(tree.Root, Position(board, new BackpackPosition(5, 4)), MouseButton.Right);
        await Frames(tree, 1);
        var returned = ReadView(overlay).Cards.Single(card => card.Id == sword.Id);
        Check(returned.BoardPosition == null && returned.ShelfPosition != null && actor.GetFieldSize() == 4,
            "右键长剑末格应只收回草稿中的整张卡。");
        await Drag(tree, Position(bag, returned.ShelfPosition), Position(board, outside));
        SaveLoadout(overlay);
        Check(actor.GetFieldSize() == 2, "保存后长剑仍占出战 SP。");
        await Capture(tree, "equipped.png");
        Click(tree.Root, Position(board, outside), MouseButton.Right); // 关闭前的未保存改动应丢弃。
        GD.Print("PLAYER_LOADOUT_GRID_OK hover=wood compare=two main=gold secondary=wood sp=2,4,2 right_click=sword_tail cross_zone=rejected collision=rejected over_sp=rejected swap=preserved");
        return sword.Id;
    }

    private static async Task CheckFilters(PlayerCardLoadout overlay, PlayerLoadoutView initial)
    {
        var tree = overlay.GetTree();
        var library = overlay.GetNode<TabBar>("%LibraryTabs");
        var bag = overlay.GetNode<TabBar>("%BagTabs");
        void Select(TabBar tabs, int index)
        {
            tabs.EnsureTabVisible(index);
            Click(tree.Root, tabs.GetGlobalTransformWithCanvas() * tabs.GetTabRect(index).GetCenter());
        }
        Check(library.TabCount == 2 && library.GetTabTitle(library.CurrentTab) == "功法", "卡栏应默认展示功法页。");
        Select(library, 1);
        Select(bag, 3);
        await Frames(tree, 1);
        Check(library.GetTabTitle(library.CurrentTab) == "法术" && bag.GetTabTitle(bag.CurrentTab) == "法宝",
            "两侧卡牌分类未独立切换。");
        var filtered = ReadView(overlay);
        Check(initial.Cards.All(card => filtered.Cards.Single(item => item.Id == card.Id).ShelfPosition == card.ShelfPosition),
            "分类切换改写了卡栏位置。");
        await Capture(tree, "filtered-shelf.png");
        Select(library, 0);
        Select(bag, 0);
        await Frames(tree, 1);
        GD.Print("PLAYER_LOADOUT_FILTERS_OK library=法术 bag=法宝 anchors=unchanged");
    }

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
        Check(tabs.TabCount == 2 && forms.Length == 0,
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

    private static async Task CheckPathDrops(PlayerCardLoadout overlay, Npc actor, int swordId)
    {
        var tree = overlay.GetTree();
        var board = overlay.GetNode<PlayerLoadoutGrid>("%BoardGrid");
        var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        var bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        PlayerLoadoutCardView Card(int id) => ReadView(overlay).Cards.Single(card => card.Id == id);
        Vector2 At(PlayerLoadoutGrid grid, BackpackPosition? spot) =>
            grid.GetGlobalTransformWithCanvas() * grid.GetCellCenter(spot!.Value);
        Card AddMethod(string id)
        {
            var card = actor.GainCard(id);
            GongFaMgr.Instance.InstantiateFromDefine(card.Id, CultivationDefineMgr.Instance.Get(id));
            return card;
        }
        void CheckBattle(int cardId, bool vital)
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

        var martial = AddMethod("wu_stone_body");
        await Frames(tree, 2);
        await Drag(tree, At(library, Card(martial.Id).ShelfPosition), At(board, ReadView(overlay).Dantian));
        var slot = ReadView(overlay).SpecialCells.Single(cell => cell.Value.IsEquipCell).Key;
        var equipAt = new BackpackPosition(slot.X, slot.Y + 1); // 让长剑的末格命中装备位。
        int registeredCards = CardMgr.Instance.GetAll().Count();
        var mark = actor.Stats.GetOrCreateEntry("SpMax").AddValue;
        actor.Stats.SetBase("SpMax", mark + 5 - actor.GetSpMax());
        try
        {
            await Drag(tree, At(bag, Card(swordId).ShelfPosition), At(board, equipAt));
            Check(Card(swordId).IsEquipped && ReadView(overlay).Cards.Count(card => card.IsEquipmentForm && card.Id < 0) == 3 &&
                actor.GetBackpackCardPosition(swordId) == null && CardMgr.Instance.GetAll().Count() == registeredCards,
                "拖放只应生成三张本地招式预览。");
            SaveLoadout(overlay);
            Check(actor.GetBackpackCardPosition(swordId) == null && CardMgr.Instance.GetAll().Count() == registeredCards &&
                overlay.GetNode<Label>("%Notice").Text.Contains("SP"), "装备保存失败时留下了卡位或招式。");
        }
        finally { actor.Stats.SetBase("SpMax", mark); }
        var forms = ReadView(overlay).Cards.Where(card => card.IsEquipmentForm && card.ParentCardId == swordId).ToArray();
        Check(Card(swordId).IsEquipped && forms.Length == 3 && forms.All(card => card.BoardPosition.HasValue), "装备长剑后没有自动摆上三招。");
        var open = ReadView(overlay).FieldCells.First(cell => ReadView(overlay).Cards.All(card =>
            card.BoardPosition is not { } at || !BackpackCoordinates.GetCells(at, card.Shape).Contains(cell)));
        var formAt = BackpackCoordinates.ToPosition(open);
        await Drag(tree, At(board, forms[0].BoardPosition), At(board, formAt));
        Check(Card(forms[0].Id).BoardPosition == formAt, "装备招式未能单独换位。");
        SaveLoadout(overlay);
        forms = ReadView(overlay).Cards.Where(card => card.IsEquipmentForm && card.ParentCardId == swordId).ToArray();
        Check(forms.Length == 3 && forms.All(card => card.Id > 0) && forms.Any(card => card.BoardPosition == formAt),
            "保存未把预览招式转成正式实例，或丢失了调整后的位置。");
        CheckBattle(swordId, false);
        await Capture(tree, "martial-equipment.png");
        await Drag(tree, At(board, equipAt), At(board, new BackpackPosition(1, 1)));
        Check(!Card(swordId).IsEquipped && forms.All(card => Card(card.Id).BoardPosition == null), "移出装备格后招式仍在场。");
        Click(tree.Root, At(board, ReadView(overlay).Dantian), MouseButton.Right);
        await Frames(tree, 2);
        SaveLoadout(overlay);

        var soul = AddMethod("hun_frost_mind");
        var vital = Enumerable.Range(0, 2).Select(i =>
        {
            var card = CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = $"player-loadout-qa-vital-{i}", DisplayName = $"本命试卡{i + 1}", Size = 3, SizeShape = "VitalL3",
                Keywords = ["Passive", "Item"]
            });
            actor.GainCard(card);
            return card;
        }).ToArray();
        await Frames(tree, 2);
        await Drag(tree, At(library, Card(soul.Id).ShelfPosition), At(board, ReadView(overlay).Dantian));
        var target = new BackpackPosition(9, 5);
        var prep = new BackpackPosition(9, 4); // 右侧拼接的第一个扩展格。
        var blocker = actor.GetAllCards().First(card => card.DefineId == "card_jin_slash");
        overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 1;
        await Frames(tree, 1);
        await Drag(tree, At(library, Card(blocker.Id).ShelfPosition), At(board, prep));
        await Drag(tree, At(bag, Card(vital[0].Id).ShelfPosition), At(board, target));
        Check(Card(vital[0].Id).IsVital && Card(blocker.Id).BoardPosition == prep, "草稿应保留本命与冲突备战卡的位置。");
        SaveLoadout(overlay);
        Check(actor.GetBackpackCardPosition(vital[0].Id) == null &&
            overlay.GetNode<Label>("%Notice").Text.Contains("备战位置"), "本命扩格压住备战卡时保存应该失败。");
        Click(tree.Root, At(board, prep), MouseButton.Right);
        await Frames(tree, 2);
        await Drag(tree, At(bag, Card(vital[1].Id).ShelfPosition), At(board, new BackpackPosition(4, 2)));
        Check(vital.All(card => Card(card.Id).IsVital) && ReadView(overlay).FieldCells.Count == 37,
            "两件本命物未分别拼接到原包。");
        SaveLoadout(overlay);
        CheckBattle(vital[0].Id, true);
        await Capture(tree, "soul-expansion.png");
        await Drag(tree, At(library, Card(blocker.Id).ShelfPosition), At(board, prep));
        Click(tree.Root, At(board, Card(vital[0].Id).BoardPosition), MouseButton.Right);
        await Frames(tree, 2);
        SaveLoadout(overlay);
        Check(!Card(vital[0].Id).IsVital && actor.GetBackpackCardPosition(vital[0].Id).HasValue &&
            overlay.GetNode<Label>("%Notice").Text.Contains("越出"), "拔掉有卡的扩展区应使保存失败。");
        Click(tree.Root, At(board, prep), MouseButton.Right);
        await Frames(tree, 2);
        await Drag(tree, At(bag, Card(vital[0].Id).ShelfPosition), At(board, target));
        await Drag(tree, At(board, Card(vital[0].Id).BoardPosition), At(board, new BackpackPosition(1, 1)));
        Check(!Card(vital[0].Id).IsVital && Card(vital[1].Id).IsVital, "拖离接缝后没有单独解除本命。");
        SaveLoadout(overlay);
        Check(actor.GetBackpackCardPosition(vital[0].Id) == null && actor.GetBackpackCardPosition(vital[1].Id).HasValue,
            "保存解除本命后，世界卡位更新错误。");
        Click(tree.Root, At(board, ReadView(overlay).Dantian), MouseButton.Right);
        overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 0;
        await Frames(tree, 2);
        SaveLoadout(overlay);
        GD.Print("PLAYER_LOADOUT_PATH_DROPS_OK");
    }

    private static async Task CheckShelfShapes(TestHome home, Button entry, Npc actor)
    {
        var tree = home.GetTree();
        // 专项输入只进当前测试会话，正式配表继续使用已有物件。
        var shaped = CardMgr.Instance.InstantiateFromDefine(new CardDefine
        {
            ID = "player-loadout-qa-material", DisplayName = "验收异形材料", Size = 3, SizeShape = "L3",
            Keywords = ["Passive", "Item"], Tags = ["材料"]
        });
        var stack = CardMgr.Instance.InstantiateFromDefine(new CardDefine
        {
            ID = "player-loadout-qa-stack", DisplayName = "验收消耗物", StackMax = 3,
            ManaCost = new() { ["Jin"] = 1 }, Keywords = ["FaShu", "Item", "Consume"]
        });
        actor.GainCard(shaped);
        actor.GainCard(stack);
        Press(entry);
        await Frames(tree, 2);
        var overlay = home.GetChildren().OfType<PlayerCardLoadout>().Single();
        var bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        Vector2 At(BackpackPosition spot) => bag.GetGlobalTransformWithCanvas() * bag.GetCellCenter(spot);
        BackpackPosition PositionOf(Card card) => ReadView(overlay).Cards.Single(item => item.Id == card.Id).ShelfPosition ??
            throw new InvalidOperationException($"{card.DisplayName} 未进入储物袋。");
        var shapedAt = new BackpackPosition(5, 3);
        var stackAt = new BackpackPosition(6, 3);
        await Drag(tree, At(PositionOf(shaped)), At(shapedAt));
        await Drag(tree, At(PositionOf(stack)), At(stackAt));
        SaveLoadout(overlay);
        Press(overlay.GetNode<Button>("%CloseButton"));
        await Frames(tree, 2);
        Press(entry);
        await Frames(tree, 2);
        overlay = home.GetChildren().OfType<PlayerCardLoadout>().Single();
        bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        Check(PositionOf(shaped) == shapedAt && PositionOf(stack) == stackAt, "重新打开后未恢复玩家拖动的储物袋位置。");
        var layer = tree.Root.GetNode<DetailTips>("ClientDetailTips");
        Control? Hovered() => layer.GetChildren().OfType<Control>().SingleOrDefault(panel => panel.IsVisibleInTree());
        await HoverUntil(tree, () => At(new BackpackPosition(6, 4)),
            () => Hovered()?.GetNode<Label>("%Title").Text == shaped.DisplayName);
        Check(Hovered()?.GetNode<Label>("%Title").Text == shaped.DisplayName, "L 形材料末格未命中同一物件。");
        await HoverUntil(tree, () => At(stackAt), () => Hovered()?.GetNode<Label>("%Title").Text == stack.DisplayName);
        Check(Hovered()?.GetNode<Label>("%Title").Text == stack.DisplayName &&
            Hovered()?.GetNode<Label>("%Description").Text.Contains("3") == true,
            "L 形缺角未命中单独放置的三层物件。");
        await Capture(tree, "shelf-shapes.png");
        Press(overlay.GetNode<Button>("%CloseButton"));
        await Frames(tree, 2);
        GD.Print("PLAYER_LOADOUT_SHELF_SHAPE_OK L_tail=material notch=stacked_item stack=3 reopened=true");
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

    private static async Task CheckEmbeddedHost(Control home, Npc actor)
    {
        var game = home.GetTree();
        var host = new Control { Name = "LoadoutOverlayCheckHost" };
        home.AddChild(host);
        host.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var bottom = new Button { Text = "宿主动作", Position = new Vector2(4, 4), Size = new Vector2(120, 45) };
        host.AddChild(bottom);
        int pressed = 0;
        bottom.Pressed += () => pressed++;
        var scene = GD.Load<PackedScene>("res://scenes/loadout/player_card_loadout.tscn");
        var overlay = scene.Instantiate<PlayerCardLoadout>();
        overlay.Closed += overlay.QueueFree;
        host.AddChild(overlay);
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        overlay.Open(actor);
        await Frames(game, 2);
        Check(bottom.IsVisibleInTree(), "打开配装后宿主画面消失。");
        var eventPosition = bottom.GetGlobalRect().GetCenter();
        Click(game.Root, eventPosition);
        await Frames(game, 1);
        Check(pressed == 0, "配装打开时点击穿透到宿主。");
        await CheckCultivationWeek(overlay, actor);
        overlay.Close();
        await Frames(game, 2);
        Click(game.Root, eventPosition);
        await Frames(game, 1);
        Check(pressed == 1, $"关闭配装后宿主未恢复点击，触发次数 {pressed}。");
        Check(ReferenceEquals(NpcMgr.Instance.GetById(actor.Id), actor), "共享宿主丢失当前角色。");

        var second = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get("test_npc_a"));
        NpcMgr.Instance.Add(second.Id, second);
        var other = scene.Instantiate<PlayerCardLoadout>();
        other.Closed += other.QueueFree;
        host.AddChild(other);
        other.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        other.Open(second);
        await Frames(game, 2);
        var firstIds = actor.GetAllCardIds().ToHashSet();
        var secondIds = second.GetAllCardIds().ToHashSet();
        var cards = ReadView(other).Cards;
        Check(cards.Count > 0 && cards.All(card => secondIds.Contains(card.Id) && !firstIds.Contains(card.Id)),
            "从同一宿主打开另一个角色时沿用了上一位角色的卡。");
        CheckResidentWounds(other, second);
        other.Close();
        await Frames(game, 2);
        host.QueueFree();
        GD.Print($"PLAYER_LOADOUT_EMBEDDED_OK actor={actor.Id} other={second.Id} input=blocked_then_restored isolated=true");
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
        var tile = plane.Tiles.Keys.First(plane.TileSystem.CanWalk);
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

    private static void Click(Viewport viewport, Vector2 position, MouseButton button = MouseButton.Left)
    {
        Move(viewport, position, Vector2.Zero);
        Mouse(viewport, position, button, true);
        Mouse(viewport, position, button, false);
    }

    private static async Task HoverUntil(SceneTree scene, Func<Vector2> target, Func<bool> reached)
    {
        // 实窗的原生鼠标事件可能晚于布局更新，等实际命中后再断言。
        for (int frame = 0; frame < 8 && !reached(); frame++)
        {
            var position = target();
            Move(scene.Root, position - Vector2.One, -Vector2.One);
            Move(scene.Root, position, Vector2.One);
            await Frames(scene, 1);
        }
    }

    private static async Task Drag(SceneTree scene, Vector2 source, Vector2 destination)
    {
        var viewport = scene.Root;
        Move(viewport, source, Vector2.Zero);
        Mouse(viewport, source, MouseButton.Left, true);
        var movement = (destination - source).Normalized() * 12;
        Move(viewport, source + movement, movement, MouseButtonMask.Left);
        Move(viewport, destination, destination - source - movement, MouseButtonMask.Left);
        await Frames(scene, 1);
        Check(viewport.GuiIsDragging(), $"未开始拖放 {source} → {destination}。");
        Move(viewport, destination, Vector2.One, MouseButtonMask.Left);
        Mouse(viewport, destination, MouseButton.Left, false);
        await Frames(scene, 2);
    }

    private static void Move(Viewport viewport, Vector2 position, Vector2 delta, MouseButtonMask buttons = 0)
    {
        viewport.WarpMouse(position);
        var motion = new InputEventMouseMotion
        {
            Position = position, GlobalPosition = position, Relative = delta, ButtonMask = buttons
        };
        if (DisplayServer.GetName() == "headless")
        {
            // Godot 拖放使用全局鼠标位置。无头时由 Input 注入移动事件更新该坐标。
            Input.ParseInputEvent(motion);
            Input.FlushBufferedEvents();
        }
        else viewport.PushInput(motion, true);
    }

    private static void Mouse(Viewport viewport, Vector2 position, MouseButton button, bool down)
    {
        viewport.PushInput(new InputEventMouseButton
        {
            Position = position, GlobalPosition = position, ButtonIndex = button, Pressed = down,
            ButtonMask = down ? (button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right) : 0
        }, true);
    }

    private static void SaveLoadout(PlayerCardLoadout overlay)
    {
        var button = overlay.GetNode<Button>("%SaveButton");
        Check(!button.Disabled, "有未保存的草稿时保存按钮应可用。");
        Click(overlay.GetTree().Root, button.GetGlobalRect().GetCenter());
    }

    private static void Press(Button button) => button.EmitSignal(Button.SignalName.Pressed);

    private static PlayerLoadoutView ReadView(PlayerCardLoadout overlay) => overlay.View ??
        throw new InvalidOperationException("配装窗口尚未生成视图。");

    private static async Task Frames(SceneTree tree, int count)
    {
        for (int i = 0; i < count; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task Capture(SceneTree tree, string name)
    {
        if (DisplayServer.GetName() == "headless" ||
            ObserverSessionOutput.Argument("--player-loadout-captures=") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        await tree.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = tree.Root.GetTexture().GetImage();
        Check(image.SavePng(Path.Combine(directory, name)) == Error.Ok, $"无法保存截图 {name}。");
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
