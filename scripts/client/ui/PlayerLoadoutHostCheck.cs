using Godot;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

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
            GD.Print("PLAYER_LOADOUT_MAIN_REMOVAL_OK board=empty cards=returned");
            await CheckEquipmentForms(overlay, actor, sword);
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
        await CheckAttributes(overlay, actor);
        await Drag(tree, Position(library, wood.ShelfPosition), Position(board, new BackpackPosition(5, 5)));
        Check(actor.GetFieldIds().Contains(wood.Id), "木法未成为场上副功法。");
        var outside = new BackpackPosition(1, 1);
        await Drag(tree, Position(bag, sword.ShelfPosition), Position(board, outside));
        Check(actor.GetFieldSize() == 2, "外圈长剑计入了上场 SP。");
        await Drag(tree, Position(board, outside), Position(board, new BackpackPosition(3, 4)));
        Check(ReadView(overlay).Cards.Single(card => card.Id == sword.Id).BoardPosition == outside &&
            actor.GetFieldSize() == 2, "两格长剑跨区落下后改变了备战位置或上场集合。");
        float originalSpBonus = actor.Stats.GetOrCreateEntry("SpMax").AddValue;
        actor.Stats.SetBase("SpMax", originalSpBonus + 3 - actor.GetSpMax());
        try
        {
            Check(actor.GetSpMax() == 3, "没有为超出 SP 测试设置到 3 点上限。");
            await Drag(tree, Position(board, outside), Position(board, new BackpackPosition(4, 4)));
            Check(ReadView(overlay).Cards.Single(card => card.Id == sword.Id).BoardPosition == outside &&
                actor.GetFieldSize() == 2 && overlay.GetNode<Label>("%Notice").Text.Contains("SP"),
                "超出 SP 上限时没有在窗口拒绝摆放并保留备战位置。");
        }
        finally { actor.Stats.SetBase("SpMax", originalSpBonus); }
        await Drag(tree, Position(board, outside), Position(board, new BackpackPosition(4, 4)));
        Check(actor.GetFieldSize() == 4, "长剑移入功法区后上场 SP 不正确。");
        await Drag(tree, Position(library, slash.ShelfPosition), Position(board, new BackpackPosition(5, 4)));
        Check(!actor.GetFieldIds().Contains(slash.Id) && actor.GetFieldSize() == 4, "长剑末格允许另一张卡覆盖。");

        var incompatible = actor.GainCard("bp_main_8x3");
        GongFaMgr.Instance.InstantiateFromDefine(incompatible.Id, CultivationDefineMgr.Instance.Get(incompatible.DefineId));
        await Frames(tree, 3);
        var beforeSwap = ReadView(overlay);
        var replacement = beforeSwap.Cards.Single(card => card.Id == incompatible.Id);
        await Drag(tree, Position(library, replacement.ShelfPosition), Position(board, beforeSwap.Dantian));
        var afterSwap = ReadView(overlay);
        Check(afterSwap.MainCardId == gold.Id && afterSwap.UsedSp == beforeSwap.UsedSp &&
            afterSwap.Cards.Select(card => (card.Id, card.BoardPosition, card.ShelfPosition))
                .SequenceEqual(beforeSwap.Cards.Select(card => (card.Id, card.BoardPosition, card.ShelfPosition))),
            "换主发现布局冲突后改变了原配装。");
        Check(actor.GetCombatCardSnapshot().MainGongFaCardId == gold.Id &&
            actor.GetBackpackCardPosition(sword.Id) == new BackpackPosition(1, 1), "换主失败时改变了实际出战配置。");
        actor.RemoveCard(incompatible);

        await CheckFormPlacementRejected(overlay, actor, sword.Id);
        Click(tree.Root, Position(board, new BackpackPosition(5, 4)), MouseButton.Right);
        await Frames(tree, 1);
        var returned = ReadView(overlay).Cards.Single(card => card.Id == sword.Id);
        Check(returned.BoardPosition == null && returned.ShelfPosition != null && actor.GetFieldSize() == 2,
            "右键长剑末格没有收回整张卡。");
        await Drag(tree, Position(bag, returned.ShelfPosition), Position(board, outside));
        await Capture(tree, "equipped.png");
        GD.Print("PLAYER_LOADOUT_GRID_OK hover=wood compare=two main=gold secondary=wood sp=2,4,2 right_click=sword_tail cross_zone=rejected collision=rejected over_sp=rejected swap=preserved");
        return sword.Id;
    }

    private static async Task CheckFormPlacementRejected(PlayerCardLoadout overlay, Npc actor, int swordId)
    {
        actor.EquipFaBao(swordId);
        await Frames(overlay.GetTree(), 3);
        var form = actor.GetAllCards().First(card => card.ParentCardId == swordId &&
            card.BaseData.MainKeyword == CardMainKeyword.ZhaoShi);
        Check(!overlay.CanUsePayload(actor.Id, form.Id, "board"), "已装备招式被接受为独立拖放对象。");
        // 绕过输入层校验，直接调用窗口编辑入口，确认仍无法写入布局。
        overlay.Place(form.Id, new BackpackPosition(7, 6), "board");
        Check(!actor.GetFieldIds().Contains(form.Id) && actor.GetBackpackCardPosition(form.Id) == null,
            "客户端编辑入口允许在功法区手动放置招式。");
        overlay.Place(form.Id, new BackpackPosition(1, 1), "board");
        Check(ReadView(overlay).Cards.Where(card => card.Id == form.Id).All(card => card.BoardPosition == null),
            "客户端编辑入口允许在备战区手动放置招式。");
        actor.UnequipFaBao(swordId);
        await Frames(overlay.GetTree(), 3);
        GD.Print("PLAYER_LOADOUT_FORM_PLACEMENT_OK field=rejected preparation=rejected");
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
        Select(library, 2);
        Select(bag, 3);
        await Frames(tree, 1);
        Check(library.GetTabTitle(library.CurrentTab) == "法术" && bag.GetTabTitle(bag.CurrentTab) == "法宝",
            "两侧卡牌分类未独立切换。");
        var filtered = ReadView(overlay);
        Check(initial.Cards.All(card => filtered.Cards.Single(item => item.Id == card.Id).ShelfPosition == card.ShelfPosition),
            "分类切换改写了卡栏位置。");
        Select(library, 0);
        Select(bag, 0);
        await Frames(tree, 1);
        GD.Print("PLAYER_LOADOUT_FILTERS_OK library=法术 bag=法宝 anchors=unchanged");
    }

    private static async Task CheckAttributes(PlayerCardLoadout overlay, Npc actor)
    {
        var tree = overlay.GetTree();
        var stats = overlay.GetNode<PlayerLoadoutAttributes>("%Attributes");
        var attributes = overlay.GetNode<TabBar>("%AttributeTabs");
        var method = overlay.GetNode<Label>("%MethodValue");
        var total = overlay.GetNode<Label>("%CultivationValue");
        var marks = overlay.GetNode<Control>("%Milestones");
        var layout = ReadView(overlay);
        Check(overlay.GetNode<Label>("%Realm").Text == "练气期" && overlay.GetNode<Label>("%Path").Text == "灵" &&
            attributes.GetTabTitle(0) == "主要属性" && attributes.IsTabDisabled(1) && attributes.IsTabDisabled(2),
            "境界、道途或属性页签未按角色状态显示。");
        Check(total.Text.EndsWith("待接入", StringComparison.Ordinal) && method.Text.Contains("40 / 100"),
            "总修为缺失态或功法进度错误。");
        stats.ShowCharacter(actor, layout, 64, 100);
        Check(total.Text.Contains("64 / 100") && method.Text.Contains("40 / 100"), "总修为覆盖了主功法修行点。");
        stats.ShowCharacter(actor, layout);
        await Frames(tree, 1);
        var midpoint = marks.GetGlobalTransformWithCanvas() * new Vector2(marks.Size.X * .5f, 5);
        Move(tree.Root, midpoint - Vector2.One, Vector2.One);
        await Frames(tree, 1);
        Move(tree.Root, midpoint, Vector2.One);
        await Frames(tree, 2);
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
        Check(tabs.TabCount == 3 && forms.Length > 0 && forms.All(card => card.ShelfPosition == null),
            "装备招式仍被列为手动配装的卡。");
        var bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        var position = sword.ShelfPosition ?? throw new InvalidOperationException("长剑未收回储物袋。");
        Click(tree.Root, bag.GetGlobalTransformWithCanvas() * bag.GetCellCenter(position));
        await Frames(tree, 3);
        var tips = tree.Root.GetNode<DetailTips>("ClientDetailTips");
        var detail = tips.GetChildren().OfType<Control>()
            .Single(panel => panel.IsVisibleInTree() && panel.GetNode<Label>("%Title").Text == sword.Name)
            .GetNode<Label>("%Description");
        Check(!detail.Text.Contains("装备招式"), "未装备的剑显示了招式。");
        actor.EquipFaBao(swordId);
        await Frames(tree, 3);
        Check(detail.Text.Contains("装备招式") && forms.All(form => detail.Text.Contains(form.Name)),
            "装备后未在父装备详情自动显示招式。");
        actor.UnequipFaBao(swordId);
        await Frames(tree, 3);
        Check(!detail.Text.Contains("装备招式"), "卸装后招式仍在父装备详情显示。");
        DetailTips.ClearPinnedCards(overlay);
        GD.Print("PLAYER_LOADOUT_EQUIPMENT_FORMS_OK shelf=hidden equip=shown_in_parent unequip=hidden");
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
        Press(overlay.GetNode<Button>("%CloseButton"));
        await Frames(tree, 2);
        Press(entry);
        await Frames(tree, 2);
        overlay = home.GetChildren().OfType<PlayerCardLoadout>().Single();
        bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        Check(PositionOf(shaped) == shapedAt && PositionOf(stack) == stackAt, "重新打开后未恢复玩家拖动的储物袋位置。");
        Move(tree.Root, At(new BackpackPosition(6, 4)), Vector2.Zero);
        await Frames(tree, 3);
        var layer = tree.Root.GetNode<DetailTips>("ClientDetailTips");
        Control? Hovered() => layer.GetChildren().OfType<Control>().SingleOrDefault(panel => panel.IsVisibleInTree());
        Check(Hovered()?.GetNode<Label>("%Title").Text == shaped.DisplayName, "L 形材料末格未命中同一物件。");
        Move(tree.Root, At(stackAt), new Vector2(0, -30));
        await Frames(tree, 3);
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
        other.Close();
        await Frames(game, 2);
        host.QueueFree();
        GD.Print($"PLAYER_LOADOUT_EMBEDDED_OK actor={actor.Id} other={second.Id} input=blocked_then_restored isolated=true");
    }

    private static void Click(Viewport viewport, Vector2 position, MouseButton button = MouseButton.Left)
    {
        Move(viewport, position, Vector2.Zero);
        Mouse(viewport, position, button, true);
        Mouse(viewport, position, button, false);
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
