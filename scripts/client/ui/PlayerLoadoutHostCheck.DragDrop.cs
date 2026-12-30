using Godot;
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;
using Xianxia.Client.Templates;
using Xianxia.Client.UI.Templates;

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
        var gold = Card("Ling_XuanRui");
        var wood = Card("Ling_XuanSheng");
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
            $"悬停玄生诀未显示真实卡详情。窗口 {tree.Root.GetVisibleRect()}。卡格 {library.GetGlobalRect()}。目标 {Position(library, wood.ShelfPosition)}。实际命中 {tree.Root.GuiGetHoveredControl()?.GetPath()}。");
        Click(tree.Root, Position(library, wood.ShelfPosition));
        Click(tree.Root, Position(bag, sword.ShelfPosition));
        await Frames(tree, 2);
        Check(layer!.GetChildren().OfType<Control>().Count(panel => panel.IsVisibleInTree()) == 2, "未同时固定玄生诀与长剑详情。");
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
        // 领取入门法术会自动定位法术栏，须切回功法栏才能抓取下一本书。
        overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 0;
        await Frames(tree, 2);
        var latestWood = ReadView(overlay).Cards.Single(card => card.Id == wood.Id);
        await Drag(tree, Position(library, latestWood.ShelfPosition), Position(board, new BackpackPosition(5, 5)));
        Check(ReadView(overlay).Cards.Single(card => card.Id == wood.Id).IsField && actor.GetFieldIds().Count == 0,
            $"玄生诀应该只摆进草稿。实际格位 {overlay.FindCard(wood.Id)?.BoardPosition}，已保存 {actor.GetFieldIds().Count} 张。提示 {overlay.GetNode<Label>("%Notice").Text}");
        var outside = new BackpackPosition(4, 3);
        var isolated = new BackpackPosition(4, 2);
        await Drag(tree, Position(bag, sword.ShelfPosition), Position(board, isolated));
        Check(ReadView(overlay).Cards.Single(card => card.Id == sword.Id).BoardPosition == null &&
            overlay.GetNode<Label>("%Notice").Text.Contains("共边"), "与真实背包隔一格的长剑不能备战。");
        await Drag(tree, Position(bag, sword.ShelfPosition), Position(board, outside));
        SaveLoadout(overlay);
        Check(actor.GetFieldSize() == 2, "保存后，应只有玄锐诀和玄生诀上场。");
        Check(actor.GetMainGongFa()?.Id == gold.Id && actor.GetNowGongFaData() == null,
            "保存后练已装的主功法，不写独立选择记录。");
        await CheckPracticeSelection(overlay, actor, gold, wood);
        var swordTip = new BackpackPosition(5, 3);
        var verticalTip = new BackpackPosition(6, 3);
        var pointer = new BackpackPosition(7, 2);
        await Drag(tree, Position(board, swordTip), Position(board, pointer), rotations: 1, afterTurn: _ =>
            Check(LoadoutPreview(board).SequenceEqual([new Vector2I(5, 1), new(5, 2)]), "鼠标静止时立即刷新斜放长剑的预览。"));
        var turned = ReadView(overlay).Cards.Single(card => card.Id == sword.Id);
        Check(turned.Rotation == BackpackRotation.Clockwise60 && turned.BoardPosition == new BackpackPosition(6, 2) &&
            turned.Shape.SequenceEqual([new(0, 0), new(0, 1)]), "抓住剑尖右击后，剑柄固定，剑尖转离鼠标。");
        SaveLoadout(overlay);
        var prepared = actor.GetBackpackSnapshot().PlacedCards.Single(entry => entry.CardId == sword.Id);
        Check(actor.GetReserveIds().Contains(sword.Id) && prepared.Rotation == BackpackRotation.Clockwise60 &&
            prepared.OccupiedCells.Count == 2, "保存备战剑的分组、朝向和占格。");
        // 抓的是斜剑的末格。按原主包的错行计算目标末格，五次转向仍固定抓取偏移。
        var returnTip = BackpackCoordinates.GetCells(outside, turned.Shape, ReadView(overlay).MainOrigin)[1];
        await Drag(tree, Position(board, verticalTip), Position(board, BackpackCoordinates.ToPosition(returnTip)), rotations: 5);
        Check(ReadView(overlay).Cards.Single(card => card.Id == sword.Id) is { Rotation: BackpackRotation.None } restored &&
            restored.BoardPosition == outside, "六次旋转后恢复横剑。");
        SaveLoadout(overlay);
        await Drag(tree, Position(board, swordTip), Position(board, verticalTip), rotations: 6, cancel: true, afterTurn: turn =>
        {
            if (turn == 6)
                Check(LoadoutPreview(board).SequenceEqual([new Vector2I(4, 2), new(5, 2)]), "一次拖动中六次右键回到横形。");
        });
        Check(ReadView(overlay).Cards.Single(card => card.Id == sword.Id).BoardPosition == outside &&
            LoadoutPreview(board).Length == 0, "取消旋转后保留原摆放并清空预览。");
        var cross = new BackpackPosition(3, 4);
        await Drag(tree, Position(board, outside), Position(board, cross));
        Check(ReadView(overlay).Cards.Single(card => card.Id == sword.Id).BoardPosition == outside &&
            actor.GetBackpackCardPosition(sword.Id) == null && overlay.GetNode<Label>("%Notice").Text.Contains("重叠"),
            "跨区落点失败时保留原备战位置。");
        float originalSpBonus = actor.Stats.GetOrCreateEntry("SpMax").AddValue;
        actor.Stats.SetBase("SpMax", originalSpBonus + 3 - actor.GetSpMax());
        try
        {
            Check(actor.GetSpMax() == 3, "没有为超出 SP 测试设置到 3 点上限。");
            var inside = new BackpackPosition(4, 4);
            await Drag(tree, Position(board, outside), Position(board, inside));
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
        Check(!actor.GetFieldIds().Contains(slash.Id) && actor.GetFieldSize() == 4 &&
              overlay.GetNode<Label>("%Notice").Text.Contains("重叠"), "长剑末格发生碰撞时应阻止保存。");
        var freeSpell = new BackpackPosition(8, 8);
        await Drag(tree, Position(library, slash.ShelfPosition), Position(board, freeSpell));
        Click(tree.Root, Position(board, freeSpell), MouseButton.Right);
        SaveLoadout(overlay);
        libraryTabs.CurrentTab = 0;
        await Frames(tree, 1);

        var incompatible = AddShortMethod(actor);
        await Frames(tree, 3);
        var beforeSwap = ReadView(overlay);
        var replacement = beforeSwap.Cards.Single(card => card.Id == incompatible.Id);
        await Drag(tree, Position(library, replacement.ShelfPosition), Position(board, beforeSwap.Dantian));
        Check(ReadView(overlay).MainCardId == incompatible.Id, $"更换主功法的草稿没有显示。{overlay.GetNode<Label>("%Notice").Text}");
        SaveLoadout(overlay);
        Check(actor.GetStageCardSnapshot().MainGongFaCardId == gold.Id &&
            actor.GetBackpackCardPosition(sword.Id) == new BackpackPosition(1, 1), "换主保存失败时改变了实际出战配置。");
        Check(actor.GetMainGongFa()?.Id == gold.Id, "换书草稿或保存失败不改变已保存的练功目标。");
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

    // 测试卡仍在卡表，8×3 的功法盘只登记在本次测试世界。左上角固定格会与已保存的长剑冲突。
    private static Card AddShortMethod(Npc actor)
    {
        const string id = "bp_main_8x3";
        const string shape = "loadout_test_8x3";
        if (!CultivationDefineMgr.Instance.Contains(id))
        {
            var board = new ShapeDefine
            {
                ID = shape, Type = ShapeType.Backpack, Cells = Enumerable.Range(0, 24)
                    .Select(i => new BackpackCell(i % 8 - ((i / 8) >> 1), i / 8)).ToList()
            };
            var method = new CultivationDefine
            {
                ID = id, DisplayName = "短周天功", BackpackShape = shape, ScanMode = BackpackScanMode.TopDown
            };
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(DefineMgrBase<ShapeDefine>).GetMethod("AddDefine", flags)!
                .Invoke(ShapeDefineMgr.Instance, [board, nameof(PlayerLoadoutHostCheck)]);
            typeof(DefineMgrBase<CultivationDefine>).GetMethod("AddDefine", flags)!
                .Invoke(CultivationDefineMgr.Instance, [method, nameof(PlayerLoadoutHostCheck)]);
        }
        var card = actor.GainCard(id);
        GongFaMgr.Instance.InstantiateFromDefine(card.Id, CultivationDefineMgr.Instance.Get(id));
        return card;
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
        Check(library.CurrentTab == 0 && Enumerable.Range(0, library.TabCount).Select(i => library.GetTabTitle(i))
            .SequenceEqual(["功法", "法术", "行为", "伤势", "其他"]), "左侧五个页签按固定顺序显示，默认打开功法。");
        Check(initial.Cards.Any(card => card.Category == PlayerLoadoutCategory.Behavior) &&
            initial.Cards.Where(card => card.Card?.IsBehavior == true).All(card => card.Category == PlayerLoadoutCategory.Behavior),
            "行为卡应归入行为页。");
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
            card.BoardPosition is not { } at || !BackpackCoordinates.GetCells(at, card.Shape, ReadView(overlay).MainOrigin).Contains(cell)));
        var formAt = BackpackCoordinates.ToPosition(open);
        await Drag(tree, At(board, forms[0].BoardPosition), At(board, formAt));
        Check(Card(forms[0].Id).BoardPosition == formAt, "装备招式未能单独换位。");
        SaveLoadout(overlay);
        forms = ReadView(overlay).Cards.Where(card => card.IsEquipmentForm && card.ParentCardId == swordId).ToArray();
        Check(forms.Length == 3 && forms.All(card => card.Id > 0) && forms.Any(card => card.BoardPosition == formAt),
            "保存未把预览招式转成正式实例，或丢失了调整后的位置。");
        CheckPathBattle(actor, swordId, false);
        await Capture(tree, "martial-equipment.png");
        var martialTop = ReadView(overlay).FieldCells.OrderBy(cell => cell.Y).ThenBy(cell => cell.X).First();
        await Drag(tree, At(board, equipAt), At(board, new BackpackPosition(martialTop.X + 1, martialTop.Y)));
        Check(!Card(swordId).IsEquipped && forms.All(card => Card(card.Id).BoardPosition == null), "移出装备格后招式仍在场。");
        Click(tree.Root, At(board, ReadView(overlay).Dantian), MouseButton.Right);
        await Frames(tree, 2);
        SaveLoadout(overlay);

        var soul = AddMethod("hun_frost_mind");
        var vital = Enumerable.Range(0, 2).Select(i =>
        {
            var card = CardMgr.Instance.InstantiateFromDefine(new CardDefine
            {
                ID = "card_monster_shoupi", DisplayName = $"本命试卡{i + 1}", SizeShape = "L3",
                Keywords = ["Passive", "Item"]
            });
            actor.GainCard(card);
            return card;
        }).ToArray();
        await Frames(tree, 2);
        await Drag(tree, At(library, Card(soul.Id).ShelfPosition), At(board, ReadView(overlay).Dantian));
        BackpackPosition RelativeToMain(int x, int y)
        {
            var origin = ReadView(overlay).MainOrigin;
            return new(origin.X + x + 1, origin.Y + y + 1);
        }
        // L3 的拐角是中心。右侧本体最上格在 (5,1)，它上方的扩展格在 (5,0)。
        var target = RelativeToMain(6, 2);
        var prep = RelativeToMain(5, 0);
        var dantian = ReadView(overlay).Dantian;
        var blocker = actor.GetAllCards().First(card => card.DefineId == "card_jin_slash");
        overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 1;
        await Frames(tree, 1);
        await Drag(tree, At(library, Card(blocker.Id).ShelfPosition), At(board, prep));
        await Drag(tree, At(bag, Card(vital[0].Id).ShelfPosition), At(board, target));
        Check(!Card(vital[0].Id).IsVital && Card(blocker.Id).BoardPosition == prep &&
            overlay.GetNode<Label>("%Notice").Text.Contains("重叠"), "扩展格压住备战卡时摆放失败，保留原草稿。");
        Click(tree.Root, At(board, prep), MouseButton.Right);
        await Frames(tree, 2);
        await Drag(tree, At(bag, Card(vital[0].Id).ShelfPosition), At(board, target));
        Check(Card(vital[0].Id).IsVital && ReadView(overlay).FieldCells.Count == 31,
            $"右侧本命物没有拼入 6 格。{overlay.GetNode<Label>("%Notice").Text}");
        await Drag(tree, At(bag, Card(vital[1].Id).ShelfPosition), At(board, RelativeToMain(1, -1)));
        Check(vital.All(card => Card(card.Id).IsVital) && ReadView(overlay).FieldCells.Count == 37,
            $"两件本命物未分别拼接到原包。{overlay.GetNode<Label>("%Notice").Text}");
        SaveLoadout(overlay);
        CheckPathBattle(actor, vital[0].Id, true);
        await Capture(tree, "soul-expansion.png");
        var expandedCenter = ReadView(overlay).Dantian;
        prep = new(prep.X + expandedCenter.X - dantian.X, prep.Y + expandedCenter.Y - dantian.Y);
        await Drag(tree, At(library, Card(blocker.Id).ShelfPosition), At(board, prep));
        Click(tree.Root, At(board, Card(vital[0].Id).BoardPosition), MouseButton.Right);
        await Frames(tree, 2);
        SaveLoadout(overlay);
        Check(!Card(vital[0].Id).IsVital && actor.GetBackpackCardPosition(vital[0].Id).HasValue &&
            overlay.GetNode<Label>("%Notice").Text.Contains("越出"), "拔掉有卡的扩展区应使保存失败。");
        Click(tree.Root, At(board, Card(blocker.Id).BoardPosition), MouseButton.Right);
        await Frames(tree, 2);
        var currentCenter = ReadView(overlay).Dantian;
        target = new(target.X + currentCenter.X - dantian.X, target.Y + currentCenter.Y - dantian.Y);
        await Drag(tree, At(bag, Card(vital[0].Id).ShelfPosition), At(board, target));
        var expansionEdge = ReadView(overlay).SpecialCells.Where(pair => pair.Value.IsExpansionCell)
            .Select(pair => pair.Key).OrderByDescending(cell => cell.X).First();
        await Drag(tree, At(library, Card(blocker.Id).ShelfPosition),
            At(board, new BackpackPosition(expansionEdge.X + 2, expansionEdge.Y + 1)));
        SaveLoadout(overlay);
        var savedPlacement = actor.GetBackpackSnapshot().PlacedCards.Single(entry => entry.CardId == blocker.Id);
        Check(actor.GetReserveIds().Contains(blocker.Id), "贴在本命扩展格外的卡应保存为备战。");
        await CheckSoulReserveBattle(overlay, actor, blocker);
        Click(tree.Root, At(board, Card(vital[0].Id).BoardPosition), MouseButton.Right);
        await Frames(tree, 2);
        Check(!Card(vital[0].Id).IsVital && Card(vital[1].Id).IsVital, "拖离接缝后没有单独解除本命。");
        SaveLoadout(overlay);
        var afterFailure = actor.GetBackpackSnapshot().PlacedCards.Single(entry => entry.CardId == blocker.Id);
        Check(actor.GetReserveIds().Contains(blocker.Id) && afterFailure.Position == savedPlacement.Position &&
            afterFailure.Rotation == savedPlacement.Rotation &&
            actor.GetBackpackCardPosition(vital[0].Id).HasValue && !Card(vital[0].Id).IsVital &&
            overlay.GetNode<Label>("%Notice").Text.Contains("共边"), "失去扩展格共边时保留原配装和拆本命草稿。");
        Click(tree.Root, At(board, Card(blocker.Id).BoardPosition), MouseButton.Right);
        await Frames(tree, 2);
        SaveLoadout(overlay);
        Check(actor.GetBackpackCardPosition(vital[0].Id) == null && actor.GetBackpackCardPosition(vital[1].Id).HasValue,
            "保存解除本命后，世界卡位更新错误。");
        Click(tree.Root, At(board, ReadView(overlay).Dantian), MouseButton.Right);
        overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 0;
        await Frames(tree, 2);
        SaveLoadout(overlay);
        GD.Print("PLAYER_LOADOUT_PATH_DROPS_OK");
    }

    private static async Task CheckWidePreparation(Control home)
    {
        var tree = home.GetTree();
        var manager = NpcMgr.Instance;
        var actor = manager.AssembleGenerated(new NpcDefine
        {
            ID = "loadout-wide-preparation",
            InitStat = new()
            {
                ["QiXue"] = 10, ["TiPo"] = 10, ["QiGan"] = 10, ["LingJi"] = 10,
                ["ShenShi"] = 10, ["WuXing"] = 10, ["JiYuan"] = 10, ["MeiLi"] = 10
            }
        }, NpcAssemblySource.Player);
        Check(manager.Add(actor.Id, actor), "卡牌拖放用角色未成功登记。");
        PlayerCardLoadout? overlay = null;
        try
        {
            var main = AddShortMethod(actor);
            Check(actor.SelectMainGongFa(main.Id).Success, "狭长配装须先装好 8×3 测试主功法。");
            var spell = actor.GainCard("card_jin_heavy_slash");
            var scene = GD.Load<PackedScene>("res://scenes/loadout/player_card_loadout.tscn");
            PlayerCardLoadout Open()
            {
                var window = scene.Instantiate<PlayerCardLoadout>();
                window.Closed += window.QueueFree;
                home.AddChild(window);
                window.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                window.Open(actor);
                return window;
            }

            overlay = Open();
            await Frames(tree, 2);
            overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 1;
            await Frames(tree, 1);
            var view = ReadView(overlay);
            var board = overlay.GetNode<PlayerLoadoutGrid>("%BoardGrid");
            var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
            Vector2 At(PlayerLoadoutGrid grid, BackpackPosition cell) =>
                grid.GetGlobalTransformWithCanvas() * grid.GetCellCenter(cell);
            var edge = view.FieldCells.OrderByDescending(cell => cell.Y).ThenByDescending(cell => cell.X).First();
            var outside = new BackpackPosition(edge.X + 1, edge.Y + 2);
            var held = view.Cards.Single(card => card.Id == spell.Id);
            Check(view.FieldCells.Count == 24, "狭长配装应显示 8×3 个有效格。");
            await Drag(tree, At(library, held.ShelfPosition!.Value), At(board, outside), rotations: 1, afterTurn: _ =>
                Check(LoadoutPreview(board).SequenceEqual([new Vector2I(edge.X, edge.Y + 1),
                        new(edge.X + ((edge.Y + 1 - view.MainOrigin.Y) & 1), edge.Y + 2)]),
                    "斜放两格牌只用一格贴边，另一格能伸到外沿第二格。"));
            SaveLoadout(overlay);
            var saved = actor.GetBackpackSnapshot().PlacedCards.Single(entry => entry.CardId == spell.Id);
            Check(actor.GetReserveIds().Contains(spell.Id) && saved.Position == view.ToBackpackPosition(outside) &&
                saved.Rotation == BackpackRotation.Clockwise60, "保存应保留备战分组、背包坐标和斜放朝向。");

            await Drag(tree, At(board, outside), At(board, new BackpackPosition(outside.X - 1, outside.Y)));
            Check(ReadView(overlay).Cards.Single(card => card.Id == spell.Id).BoardPosition != outside,
                "重开前应存在一次未保存的备战移动。");
            overlay.Close();
            await Frames(tree, 2);
            overlay = Open();
            await Frames(tree, 2);
            var reopened = ReadView(overlay);
            var restored = reopened.Cards.Single(card => card.Id == spell.Id);
            Check(restored.BoardPosition is { } position && reopened.ToBackpackPosition(position) == saved.Position &&
                restored.Rotation == saved.Rotation && restored.Shape.SequenceEqual([new BackpackCell(0, 0), new(0, 1)]),
                "重新打开配装应还原备战卡保存时的位置和朝向。");
        }
        finally
        {
            if (overlay != null && GodotObject.IsInstanceValid(overlay)) overlay.Close();
            manager.Remove(actor.Id);
        }
    }

    private static async Task CheckShelfShapes(TestHome home, Button entry, Npc actor)
    {
        var tree = home.GetTree();
        // 专项输入只进当前测试会话，正式配表继续使用已有物件。
        var shaped = CardMgr.Instance.InstantiateFromDefine(new CardDefine
        {
            ID = "card_monster_niaoyu", DisplayName = "验收异形材料", SizeShape = "L3",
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
        // 当前储物袋每行四格。L3 以左下拐角为中心，右上缺角单独放灵石。
        var shapedAt = new BackpackPosition(2, 6);
        var stackAt = new BackpackPosition(3, 5);
        var tail = new BackpackPosition(3, 6);
        await Drag(tree, At(PositionOf(shaped)), At(shapedAt));
        await Drag(tree, At(PositionOf(stack)), At(stackAt));
        Check(PositionOf(shaped) == shapedAt && PositionOf(stack) == stackAt,
            $"储物袋拖放目标不符：L 形 {PositionOf(shaped)}、灵石 {PositionOf(stack)}。{overlay.GetNode<Label>("%Notice").Text}");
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
        await HoverUntil(tree, () => At(tail),
            () => Hovered()?.GetNode<Label>("%Title").Text == shaped.DisplayName);
        Check(Hovered()?.GetNode<Label>("%Title").Text == shaped.DisplayName, "L 形材料末格未命中同一物件。");
        await HoverUntil(tree, () => At(stackAt), () => Hovered()?.GetNode<Label>("%Title").Text == stack.DisplayName);
        Check(Hovered()?.GetNode<Label>("%Title").Text == stack.DisplayName &&
            Hovered()?.GetNode<Label>("%Counts/Quantity/Caption").Text == "数量" &&
            Hovered()?.GetNode<Label>("%Counts/Quantity/Value").Text == "×3",
            "L 形缺角未命中单独放置的三层物件。");
        await Capture(tree, "shelf-shapes.png");
        var tabs = overlay.GetNode<TabBar>("%BagTabs");
        foreach (var category in new[] { "材料", "灵石" })
        {
            tabs.CurrentTab = Enumerable.Range(0, tabs.TabCount).Single(index => tabs.GetTabTitle(index) == category);
            await HoverUntil(tree, () => At(tail),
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

    private static async Task CheckTemplateRotation(Control home)
    {
        var tree = home.GetTree();
        string sandbox = Directory.CreateTempSubdirectory("unityworld-card-rotation-").FullName;
        string data = Path.Combine(sandbox, "Data");
        string personal = Path.Combine(sandbox, "Personal");
        string source = Path.Combine(GameBootstrap.ResolveDataRoot(), "Data");
        foreach (string path in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string destination = Path.Combine(data, Path.GetRelativePath(source, path));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(path, destination);
        }

        var catalog = PrepareHexPaths(sandbox);
        var draft = TemplateDraft.New(catalog, NpcTypes.NpcType.Human, "rotation_test_actor");
        draft.NpcFields.DisplayName = "旋转验收人物";
        draft.NpcFields.InitStat["ShenShi"] = 8;
        Check(draft.TryPlaceMainCard(catalog, "Ling_ZeYuan", true, out var error), error);
        var store = new TemplateDraftStore(personal, data);
        store.Save(draft);

        var editor = GD.Load<PackedScene>(GameBootstrap.TemplateScene).Instantiate<TemplateEditorView>();
        home.AddChild(editor);
        editor.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        editor.InitializeEditor(sandbox, personal);
        await Frames(tree, 3);
        var personalButton = editor.FindChildren("*", "Button", true, false).OfType<Button>()
            .First(button => button.Text.Contains(draft.NpcFields.DisplayName, StringComparison.Ordinal));
        Press(personalButton);
        await Frames(tree, 2);
        var cardLibrary = editor.GetNode<TemplateCardLibraryPanel>("%CardLibrary");
        var pack = editor.GetNode<TemplateLoadoutPanel>("%BackpackPanel").Backpack;
        Vector2 At(BackpackPosition point) => pack.GetGlobalTransformWithCanvas() * pack.GetCellCenter(point);

        var authoring = cardLibrary.GetNode<Button>("%ToggleAuthoring");
        Press(authoring);
        await Frames(tree, 2);
        var horizontal = cardLibrary.GetNode<HFlowContainer>("%ShapeList").GetChildren().OfType<Button>()
            .Single(button => button.TooltipText == "2");
        await Drag(tree, horizontal.GetGlobalRect().Position + new Vector2(68, 33), At(new(2, 1)),
            rotations: 1, rotateBeforeTarget: true);
        var tabs = editor.GetNode<TabContainer>("%DetailsTabs");
        tabs.CurrentTab = 0;
        await Frames(tree, 1);
        tabs.CurrentTab = 1;
        await Frames(tree, 1);
        var lShape = cardLibrary.GetNode<HFlowContainer>("%ShapeList").GetChildren().OfType<Button>()
            .Single(button => button.TooltipText == "L3");
        await Drag(tree, lShape.GetGlobalRect().Position + new Vector2(55, 77), At(new(2, 1)), rotations: 2, cancel: true);
        var details = editor.GetNode<VBoxContainer>("%CardDetailsMount");
        var fields = details.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().ToArray();
        fields[0].Text = "rotation_authored_card";
        fields[0].EmitSignal(LineEdit.SignalName.TextChanged, fields[0].Text);
        fields[1].Text = "旋转验收卡";
        fields[1].EmitSignal(LineEdit.SignalName.TextChanged, fields[1].Text);
        Press(details.FindChildren("*", "Button", true, false).OfType<Button>().Single(button => button.Text == "保存卡牌"));
        await Frames(tree, 2);
        catalog = TemplateCatalog.Load(sandbox);
        const string cardId = "rotation_authored_card";
        Check(EditorDraft(editor)!.Entries.Single(item => item.CardDefineId == cardId) is
            { Position: { X: 1, Y: 1 }, Rotation: BackpackRotation.Clockwise60 }, "首次制卡应按抓取偏移旋转后从左上角落位。");
        Check(catalog.GetCard(cardId) is { SizeShape: "2" } saved &&
            saved.GetShape(catalog.GetShape).SequenceEqual([new(0, 0), new(1, 0)]),
            "旋转制卡后再次取卡，仍从横两格的原始形状起手。");

        horizontal = cardLibrary.GetNode<HFlowContainer>("%ShapeList").GetChildren().OfType<Button>()
            .Single(button => button.TooltipText == "2");
        await Drag(tree, horizontal.GetGlobalRect().Position + new Vector2(55, 77), At(new(3, 3)), rotations: 1);
        fields = details.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().ToArray();
        fields[0].Text = "rotation_conflict_card";
        fields[0].EmitSignal(LineEdit.SignalName.TextChanged, fields[0].Text);
        fields[1].Text = "落点冲突验收卡";
        fields[1].EmitSignal(LineEdit.SignalName.TextChanged, fields[1].Text);
        Press(details.FindChildren("*", "Button", true, false).OfType<Button>().Single(button => button.Text == "保存卡牌"));
        await Frames(tree, 2);
        catalog = TemplateCatalog.Load(sandbox);
        Check(catalog.GetCard("rotation_conflict_card")?.SizeShape == "2" &&
            editor.GetNode<Label>("%Status").Text.Contains("未装配"), "与固定格冲突时仍可保存原始形状入库。");

        Press(authoring);
        var search = cardLibrary.GetNode<LineEdit>("%CardSearch");
        search.Text = cardId;
        search.EmitSignal(LineEdit.SignalName.TextChanged, search.Text);
        await tree.ToSignal(tree.CreateTimer(.25), SceneTreeTimer.SignalName.Timeout);
        var tile = cardLibrary.GetNode<HFlowContainer>("%CardList").GetChildren().OfType<TemplateCardTile>().Single();
        // 横两格中线是两格分界。明确抓标题，使用卡形首格作为拖动基准。
        await Drag(tree, tile.GetGlobalRect().Position + new Vector2(25, 14), At(new(4, 1)));
        Check(EditorDraft(editor)!.Entries.Last().Position == new BackpackPosition(4, 1),
            $"第二张横牌未从第 4 列开始。实际 {EditorDraft(editor)!.Entries.Last().Position}，{editor.GetNode<Label>("%Status").Text}");
        await Drag(tree, At(new(5, 1)), At(new(5, 3)), rotations: 1);
        Check(EditorDraft(editor)!.Entries.Last() is { Rotation: BackpackRotation.Clockwise60, Position: { X: 4, Y: 3 } },
            $"模板斜牌中心应在第 4 列第 3 行。{editor.GetNode<Label>("%Status").Text}");
        // 起拖偏移随本次抓取确定。斜牌的末格在下一行，横牌末格在右边一列。
        await Drag(tree, At(new(4, 4)), At(new(4, 2)), rotations: 5);
        await Drag(tree, At(new(5, 1)), At(new(4, 3)), rotations: 1);
        Check(EditorDraft(editor)!.Entries.Last().Rotation == BackpackRotation.None &&
            EditorDraft(editor)!.Entries.Last().Position == new BackpackPosition(4, 1), "模板冲突不改变原位置和朝向。");
        await Capture(tree, "template-hex.png");
        Press(editor.GetNode<Button>("%SaveDraft"));
        await Frames(tree, 2);
        var reloaded = store.LoadAll().Drafts.Single();
        Check(reloaded.Entries.Where(entry => entry.CardDefineId == cardId)
            .Select(entry => (entry.Position, entry.Rotation))
            .SequenceEqual([(new BackpackPosition(1, 1), BackpackRotation.Clockwise60), (new BackpackPosition(4, 1), BackpackRotation.None)]),
            "编辑器重开后还原第一张的斜放和第二张的原始横放。");
        var exported = TemplateDocumentConverter.ToDefinition(reloaded);
        var imported = TemplateDocumentConverter.FromDefinition(exported);
        Check(imported.Entries.Select(e => (e.CardDefineId, e.Position, e.Rotation)).SequenceEqual(
            reloaded.Entries.Select(e => (e.CardDefineId, e.Position, e.Rotation))), "同名异向卡在导出导入后保持独立。");
        var current = EditorDraft(editor)!;
        PendingCardPlacement(editor) = (current, "rotation_conflict_card", new(1, 4), BackpackRotation.Clockwise300);
        var refresh = cardLibrary.GetNode<Button>("%RefreshLibrary");
        Press(refresh);
        Press(refresh);
        Check(current.Entries.Where(entry => entry.CardDefineId == "rotation_conflict_card").Single().Rotation == BackpackRotation.Clockwise300,
            "成功刷新后按待装配的最终朝向加入一次。");
        editor.QueueFree();
        await Frames(tree, 2);

        WorldMgr.Initialize(12345, sandbox);
        try
        {
            WorldMgr.Start();
            var actor = NpcMgr.Instance.Assemble(exported);
            Check(NpcMgr.Instance.Add(actor.Id, actor), "模板回读用角色未成功登记。");
            var instances = actor.GetAllCards().Where(card => card.DefineId == cardId).ToArray();
            Check(actor.GetBackpackPlacements()[instances[0].Id].SequenceEqual([new(0, 0), new(0, 1)]) &&
                actor.GetBackpackPlacements()[instances[1].Id].SequenceEqual([new(3, 0), new(4, 0)]),
                "NPC 装配按各自朝向还原画面所见格子。");
            var overlay = GD.Load<PackedScene>("res://scenes/loadout/player_card_loadout.tscn").Instantiate<PlayerCardLoadout>();
            home.AddChild(overlay);
            overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            overlay.Open(actor);
            await Frames(tree, 2);
            var board = overlay.GetNode<PlayerLoadoutGrid>("%BoardGrid");
            var drawn = ReadView(overlay).Cards.Single(card => card.Id == instances[1].Id).BoardPosition!.Value;
            var tip = new BackpackPosition(drawn.X + 1, drawn.Y);
            var destination = new BackpackPosition(tip.X, tip.Y + 1);
            await Drag(tree, board.GetGlobalTransformWithCanvas() * board.GetCellCenter(tip),
                board.GetGlobalTransformWithCanvas() * board.GetCellCenter(destination), rotations: 1);
            SaveLoadout(overlay);
            Check(actor.GetBackpackSnapshot().GetRotation(instances[1].Id) == BackpackRotation.Clockwise60 &&
                actor.GetBackpackPlacements()[instances[0].Id].SequenceEqual([new(0, 0), new(0, 1)]),
                "玩家转动第二张同名卡，不影响第一张。");
            await CheckHexPaths(overlay, catalog);
            overlay.QueueFree();
            await Frames(tree, 2);

            var combat = StageNpc.CreateStageNpc(actor);
            combat.InitDeck();
            var cells = combat.Backpack.GetCardCells(instances[1].Id);
            Check(cells.SequenceEqual([new(3, 1), new(4, 2)]) &&
                !combat.Backpack.IsCardCompleteAt(instances[1].Id, cells[0]) &&
                combat.Backpack.IsCardCompleteAt(instances[1].Id, cells[1]), "战斗扫描以转后的下一行末格为准。");
        }
        finally { WorldMgr.End(); }

        using var trial = new BattleObserverSession();
        var opponent = TemplateDraft.New(catalog, NpcTypes.NpcType.Human, "hex_trial_opponent");
        opponent.NpcFields.DisplayName = "逐列对手";
        opponent.NpcFields.InitStat["ShenShi"] = 8;
        Check(opponent.TryPlaceMainCard(catalog, "Ling_YuQi", true, out error), error);
        trial.Initialize(TemplateTrialService.Freeze(catalog, exported,
            BattleParticipant.FromSnapshot(TemplateDocumentConverter.ToDefinition(opponent), "TeamB"),
            new TemplateTrialSettings(MaxTicks: 25)), sandbox);
        Check(trial.CurrentSnapshot.Error == null, trial.CurrentSnapshot.Error ?? "");
        var trialCards = trial.CurrentSnapshot.Participants.Single(npc => npc.Id == trial.CurrentSnapshot.MainPlayerId)
            .Cards.Where(card => card.DefineId == cardId).ToArray();
        Check(trialCards.Length == 2 && trialCards.Any(card => card.Rotation == 1 && card.Cells.SequenceEqual([new(0, 0), new(0, 1)])) &&
            trialCards.Any(card => card.Rotation == 0 && card.Cells.SequenceEqual([new(3, 0), new(4, 0)])),
            "试战快照完整还原两张新卡各自的朝向和实际格。");
        Check(trial.Step(), "模板旋转布局应能推进试战。");
        GD.Print("BACKPACK_ROTATION_END_TO_END_OK authoring_shape=0 template=1+0 player=1 trial=1+0");
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_draft")]
    private static extern ref TemplateDraft? EditorDraft(TemplateEditorView editor);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "pendingAuthoredPlacement")]
    private static extern ref (TemplateDraft Draft, string CardId, BackpackPosition Position, BackpackRotation Rotation)? PendingCardPlacement(TemplateEditorView editor);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "preview")]
    private static extern ref Vector2I[] LoadoutPreview(PlayerLoadoutGrid grid);

    private static async Task Drag(SceneTree scene, Vector2 source, Vector2 destination, int rotations = 0,
        bool rotateBeforeTarget = false, bool cancel = false, Action<int>? afterTurn = null, Viewport? surface = null)
    {
        var viewport = surface ?? InputSurface(scene.Root);
        Move(viewport, source, Vector2.Zero);
        Mouse(viewport, source, MouseButton.Left, true);
        var movement = (destination - source).Normalized() * 12;
        Move(viewport, source + movement, movement, MouseButtonMask.Left);
        if (!rotateBeforeTarget)
            Move(viewport, destination, destination - source - movement, MouseButtonMask.Left);
        await Frames(scene, 1);
        Check(viewport.GuiIsDragging(), $"未开始拖放 {source} → {destination}。");
        var turnAt = rotateBeforeTarget ? source + movement : destination;
        Move(viewport, turnAt, Vector2.One, MouseButtonMask.Left);
        for (int turn = 0; turn < rotations; turn++)
        {
            Mouse(viewport, turnAt, MouseButton.Right, true);
            Mouse(viewport, turnAt, MouseButton.Right, false);
            await Frames(scene, 1);
            Check(viewport.GuiIsDragging(), "右击应旋转并让左键继续抓住卡牌。");
            afterTurn?.Invoke(turn + 1);
        }
        if (rotateBeforeTarget) Move(viewport, destination, destination - turnAt, MouseButtonMask.Left);
        if (cancel) viewport.GuiCancelDrag();
        Mouse(viewport, destination, MouseButton.Left, false);
        await Frames(scene, 2);
    }
}
