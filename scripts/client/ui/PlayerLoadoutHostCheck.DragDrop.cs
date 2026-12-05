using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

internal static partial class PlayerLoadoutHostCheck
{
    // 验证拖放、右键收回和保存后的格位。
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
        await CheckPracticeSelection(overlay, actor, gold, wood);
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
            !card.IsZhaoShi), "灵修功法区的长剑提前发放了招式。");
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
        Check(library.TabCount == 3 && library.GetTabTitle(library.CurrentTab) == "功法", "卡栏应默认展示功法页。");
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

    private static async Task CheckMainRemoval(PlayerCardLoadout overlay, Npc actor)
    {
        var tree = overlay.GetTree();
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
        CheckPathBattle(actor, swordId, false);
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
                ID = "card_monster_shoupi", DisplayName = $"本命试卡{i + 1}", Size = 3, SizeShape = "L3",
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
        CheckPathBattle(actor, vital[0].Id, true);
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
            ID = "card_monster_niaoyu", DisplayName = "验收异形材料", Size = 3, SizeShape = "L3",
            Keywords = ["Passive", "Item", "Material", "SpiritStone"]
        });
        actor.GainCard(shaped);
        var stack = actor.GainCard("card_item_lingshi", 3);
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
        var tabs = overlay.GetNode<TabBar>("%BagTabs");
        foreach (var category in new[] { "材料", "灵石" })
        {
            tabs.CurrentTab = Enumerable.Range(0, tabs.TabCount).Single(index => tabs.GetTabTitle(index) == category);
            await HoverUntil(tree, () => At(new BackpackPosition(6, 4)),
                () => Hovered()?.GetNode<Label>("%Title").Text == shaped.DisplayName);
            Check(Hovered()?.GetNode<Label>("%Title").Text == shaped.DisplayName,
                $"带两个物品词的卡应出现在{category}页。");
        }
        tabs.CurrentTab = 0;

        Click(tree.Root, At(stackAt), MouseButton.Right, shift: true);
        await Frames(tree, 2);
        var dialog = overlay.GetChildren().OfType<ConfirmationDialog>().Single();
        Check(dialog.Visible, "Shift + 右键应打开拆分对话框。");
        dialog.EmitSignal(ConfirmationDialog.SignalName.Confirmed);
        dialog.Hide();
        var preview = ReadView(overlay).Cards.Single(card => card.Id < 0 && card.DefineId == stack.DefineId);
        Check(preview.Stack == 1 && stack.GetStack() == 3, "预览拆出的堆独立显示，原库存尚未扣数。");
        Press(overlay.GetNode<Button>("%CloseButton"));
        await Frames(tree, 2);
        Check(actor.GetAllCards().Count(card => card.DefineId == stack.DefineId) == 1 && stack.GetStack() == 3,
            "关窗丢弃拆分草稿。");

        Press(entry);
        await Frames(tree, 2);
        overlay = home.GetChildren().OfType<PlayerCardLoadout>().Single();
        RejectSplit(0);
        RejectSplit(3);
        RejectSplit(4);
        overlay.SplitStack(stack.Id, 1);
        stack.BaseData.Stack = 2;
        SaveLoadout(overlay);
        Check(actor.GetAllCards().Count(card => card.DefineId == stack.DefineId) == 1 && stack.GetStack() == 2,
            "来源发生变化时保存应拒绝过期拆分。");
        stack.BaseData.Stack = 3;
        SaveLoadout(overlay);
        Check(actor.GetAllCards().Where(card => card.DefineId == stack.DefineId).Select(card => card.GetStack())
            .Order().SequenceEqual([1, 2]), "重试合法草稿时只生成一张真实物品。");
        GD.Print("PLAYER_LOADOUT_SPLIT_OK filters=2 cancel=true stale=true saved=1+2");

        void RejectSplit(int count)
        {
            try { overlay.SplitStack(stack.Id, count); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"不该允许从 3 份中拆出 {count} 份。");
        }

        Press(overlay.GetNode<Button>("%CloseButton"));
        await Frames(tree, 2);
        GD.Print("PLAYER_LOADOUT_SHELF_SHAPE_OK L_tail=material notch=stacked_item stack=3 reopened=true");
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
}
