using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Battle;
using Xianxia.Client.Templates;
using Xianxia.Client.UI.Practice;

namespace Xianxia.Client.UI;

internal static partial class PlayerLoadoutHostCheck
{
    // 专项窗口检查直接使用正式功法，不依赖首页演示角色或改写项目模板。
    internal static async Task CheckHexBackpack(TestHome home)
    {
        var tree = home.GetTree();
        try
        {
            await Frames(tree, 2);
            var size = tree.Root.GetTexture().GetSize();
            GD.Print($"HEX_WINDOW size={size} driver={DisplayServer.GetName()}");
            Check(size == tree.Root.GetVisibleRect().Size && size.X >= 1280, "检查真实渲染尺寸");
            CheckHexProjection();
            string root = GameBootstrap.ResolveDataRoot();
            WorldMgr.Initialize(12345, root, preparedAssets: GameBootstrap.Assets.Catalog,
                preparedAppearance: GameBootstrap.Assets.Appearance(root));
            try
            {
                WorldMgr.Start();
                var actor = NpcMgr.Instance.AssembleGenerated(new NpcDefine
                {
                    ID = "hex_loadout", DisplayName = "顾长青",
                    InitStat = new() { ["QiXue"] = 10, ["TiPo"] = 10, ["QiGan"] = 10, ["LingJi"] = 10,
                        ["ShenShi"] = 16, ["WuXing"] = 10, ["JiYuan"] = 10, ["MeiLi"] = 10 }
                }, NpcAssemblySource.Player);
                Check(NpcMgr.Instance.Add(actor.Id, actor), "六边形背包用角色未成功登记。");
                if (OS.GetCmdlineUserArgs().Contains("--practice-playback-only"))
                {
                    // 单独回归两种舞台共享的播放器，直接用角色装配正式主功法。
                    CultivationMgr.Instance.AddCultivation(actor, "Ling_WuXinLunZhuan", 0);
                    var main = actor.GetAllCards().Single(c => c.DefineId == "Ling_WuXinLunZhuan");
                    Check(actor.SelectMainGongFa(main.Id).Success, "装配五行轮转功");
                    var transmute = actor.GainCard("card_ling_lun_zhuan_wan_yong");
                    Check(actor.PlaceBackpackCard(transmute.Id, 4, 3).Success, "把万用转化放在主功法右侧");
                    await CheckPracticePlayback(home, actor);
                    GD.Print("PRACTICE_PLAYBACK_WINDOW_OK");
                    tree.Quit();
                    return;
                }
                foreach (string id in new[] { "Ling_ZeYuan", "Ling_GuiYuan", "Ling_YuQi" })
                    CultivationMgr.Instance.AddCultivation(actor, id, 16);
                actor.GainCard("card_jin_heavy_slash");
                actor.GainCard("card_jin_heavy_slash");
                actor.GainCard("card_jin_slash");
                actor.GainCard("card_item_lingshi", 3);
                actor.GainEquip("card_fabao_jian", "long_sword");
                await CheckHexPlayer(home, actor);
                await CheckPracticePlayback(home, actor);
            }
            finally { WorldMgr.End(); }
            await CheckTemplateRotation(home);
            GD.Print("HEX_BACKPACK_WINDOW_OK");
            tree.Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"HEX_BACKPACK_WINDOW_FAILED {error}");
            tree.Quit(1);
        }
    }

    // 只写到本次模板检查创建的独立目录。样卡有自己的 ID，不向正式目录补旧功法。
    private static TemplateCatalog PrepareHexPaths(string sandbox)
    {
        var catalog = TemplateCatalog.Load(sandbox);
        foreach (var path in new[] { PracticePath.Wu, PracticePath.Hun })
        {
            bool wu = path == PracticePath.Wu;
            TemplateCardStore.Save(catalog, new CardDefine
            {
                ID = "hex_check_" + path, DisplayName = wu ? "试剑诀" : "试阵诀",
                SizeShape = wu ? "2" : "1", Keywords = ["Passive", "GongFa"]
            }, cultivation: new CultivationDefine
            {
                PathType = path, RealmLevel = 1, ScanMode = BackpackScanMode.Outward,
                BackpackShape = wu ? "Wu5" : "Rect5"
            });
            catalog = TemplateCatalog.Load(sandbox);
        }
        return catalog;
    }

    private static async Task CheckHexPaths(PlayerCardLoadout overlay, TemplateCatalog catalog)
    {
        var tree = overlay.GetTree();
        var draft = TemplateDraft.New(catalog, NpcTypes.NpcType.Human, "hex_path_player");
        draft.NpcFields.InitStat["ShenShi"] = 16;
        var actor = NpcMgr.Instance.AssembleGenerated(draft.NpcFields, NpcAssemblySource.Player);
        Check(NpcMgr.Instance.Add(actor.Id, actor), "道途切换用角色未成功登记。");
        CultivationMgr.Instance.AddCultivation(actor, "hex_check_Wu", 0);
        CultivationMgr.Instance.AddCultivation(actor, "hex_check_Hun", 0);
        actor.GainEquip("card_fabao_jian", "long_sword");
        actor.GainCard("bp_focus");
        var item = CardMgr.Instance.InstantiateFromDefine(new CardDefine
        {
            ID = "card_monster_shoupi", DisplayName = "试阵兽皮", SizeShape = "L3", Keywords = ["Passive", "Item"]
        });
        actor.GainCard(item);
        overlay.Open(actor);
        await Frames(tree, 2);
        var board = overlay.GetNode<PlayerLoadoutGrid>("%BoardGrid");
        var bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        PlayerLoadoutView View() => ReadView(overlay);
        PlayerLoadoutCardView Find(string id) => View().Cards.Single(c => c.DefineId == id);
        Vector2 At(PlayerLoadoutGrid grid, BackpackPosition? pos) => grid.GetGlobalTransformWithCanvas() * grid.GetCellCenter(pos!.Value);
        Vector2 Field(int x, int y) => At(board, new(x + View().MainOrigin.X + 1, y + View().MainOrigin.Y + 1));
        await Drag(tree, At(library, Find("hex_check_Wu").ShelfPosition), At(board, View().Dantian));
        var sword = Find("card_fabao_jian");
        int before = CardMgr.Instance.GetAll().Count();
        await Drag(tree, At(bag, sword.ShelfPosition), Field(3, 0), rotations: 1);
        Check(Find(sword.DefineId).IsEquipped && View().Cards.Count(c => c.IsEquipmentForm && c.Id < 0) == 3 &&
            before == CardMgr.Instance.GetAll().Count(), "斜剑盖住装备格，只创建草稿招式");
        SaveLoadout(overlay);
        Check(actor.GetBackpackSnapshot().GetRotation(sword.Id) == BackpackRotation.Clockwise60 &&
            View().Cards.Count(c => c.IsEquipmentForm && c.Id > 0) == 3, "保存装备朝向及三招");
        overlay.ShowDetails(board, Find("hex_check_Wu"), true);
        await Frames(tree, 3);
        var tip = tree.Root.GetNode<DetailTips>("ClientDetailTips").GetChildren().OfType<CardTip>().Single(t => t.Visible);
        Check(tip.GetNode<Control>("%Backpack").HasNode("Cell_2_2/Center") &&
            tip.GetNode<Polygon2D>("%Backpack/Cell_3_0").Color == UiPalette.Get("detail.equipment") &&
            tip.GetNode<Sprite2D>("%Backpack/Cell_2_2/Center").Texture == GameBootstrap.Assets.UiImage("scan.origin") &&
            tip.GetNode<Sprite2D>("%Backpack/Cell_2_2/Center").SelfModulate == UiPalette.Get("detail.value") &&
            UiPalette.Get("detail.value") != UiPalette.Get("detail.equipment"),
            "圆心和装备格可区分");
        await Capture(tree, "hex-equipment.png");
        var layout = actor.GetBackpackSnapshot().ToLevelDefinition(1, catalog.GetCultivation("hex_check_Wu"));
        var changed = new CardTipData("圆心检查", "") { Layout = layout, ScanMode = BackpackScanMode.Outward };
        tip.Bind(changed);
        layout.ScanCenter = null;
        bool HasScanLine(Vector2 axis)
        {
            var boardSize = tip.GetNode<Control>("%Backpack").CustomMinimumSize;
            var line = tip.GetNode<Line2D>("%Backpack/ScanLine");
            var points = line.Points;
            return line.DefaultColor == UiPalette.Get("sweep.direction") && line.GetChildCount() == 0 &&
                points.Length == 2 && (points[1] - points[0]).Normalized().IsEqualApprox(axis) &&
                (axis == Vector2.Right ? points[0].Y < boardSize.Y / 4 : points[0].X < boardSize.X / 4);
        }
        Check(tip.Bind(changed with { ScanMode = BackpackScanMode.TopDown }) &&
            !tip.GetNode<Control>("%Backpack").HasNode("Cell_2_2/Center") &&
            !tip.GetNode<Control>("%Backpack").HasNode("ScanRing") &&
            HasScanLine(Vector2.Right), "纵扫清除扩圈标记，在顶排画一条蓝色横线");
        Check(tip.Bind(changed with { ScanMode = BackpackScanMode.LeftToRight }) &&
            HasScanLine(Vector2.Down), "横扫在左列画一条蓝色竖线");
        DetailTips.ClearPinnedCards(overlay);
        await Drag(tree, Field(3, 0), Field(3, 3));
        Check(!Find(sword.DefineId).IsEquipped && !View().Cards.Any(c => c.IsEquipmentForm && c.IsField), "离开装备格收回招式");
        Click(tree.Root, At(board, Find("hex_check_Wu").BoardPosition), MouseButton.Right);
        await Frames(tree, 2);
        await Drag(tree, At(library, Find("hex_check_Hun").ShelfPosition), At(board, View().Dantian));
        await Drag(tree, At(bag, Find(item.DefineId).ShelfPosition), Field(1, -1), rotations: 6);
        Check(Find(item.DefineId).IsVital && View().FieldCells.Count == 31, "L3 连续六转后带三格扩展接合");
        SaveLoadout(overlay);
        Check(actor.GetBackpackSnapshot().MainOrigin.Y == 3, "向上扩包三行");
        overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 1;
        await Frames(tree, 2);
        await Drag(tree, At(library, Find("bp_focus").ShelfPosition), Field(1, -4));
        SaveLoadout(overlay);
        Check(actor.GetReserveIds().Contains(Find("bp_focus").Id), "仅贴扩展区斜边的备战卡可保存");
        await Capture(tree, "hex-expansion.png");
        Click(tree.Root, At(board, Find(item.DefineId).BoardPosition), MouseButton.Right);
        await Frames(tree, 2);
        SaveLoadout(overlay);
        Check(overlay.GetNode<Label>("%Notice").Text.Contains("共边") && actor.GetBackpackCardPosition(item.Id).HasValue,
            "拆除唯一扩展支撑时不能提交");
        overlay.Open(actor);
        Check(Find(item.DefineId).IsVital && Find("bp_focus").IsReserve, "重开恢复本命物和备战卡");
        var combat = StageNpc.CreateStageNpc(actor);
        combat.InitDeck();
        Check(combat.Backpack.ScanBatches.SelectMany(b => b.Cells).SequenceEqual(View().Scan!.Batches.SelectMany(b => b.Cells)),
            "扩展盘预览与战斗的起点、顺序相同");
        var snapshot = new BattleSnapshotProjector().CopyNpc(combat);
        var surface = GD.Load<PackedScene>("res://scenes/battle/observer_backpack.tscn").Instantiate<Control>();
        overlay.AddChild(surface);
        surface.Position = new Vector2(110, 180);
        var observer = surface.GetNode<ObserverBackpackView>("Grid");
        observer.GetNode<Control>("GridPreview").Hide();
        observer.Configure(new ObserverArtCatalog());
        Check(observer.Board.SceneFilePath == board.GetNode<BackpackView>("BoardSurface").SceneFilePath &&
            observer.Board.SceneFilePath == "res://scenes/ui/Backpack.tscn", "战斗和紫府必须使用同一个背包场景");
        observer.Submit(snapshot, 10, false);
        await Frames(tree, 2);
        var layer = tree.Root.GetNode<DetailTips>("ClientDetailTips");
        var first = snapshot.Cards.Single(c => c.Id == item.Id).Cells[0];
        foreach (var size in new[] { new Vector2(230, 223), new Vector2(310, 280) })
        {
            observer.Size = size;
            await Frames(tree, 1);
            Vector2 AtCell(int x, int y) => observer.GetGlobalTransformWithCanvas() * observer.CellCenter(x, y);
            bool Shown() => layer.GetChildren().OfType<CardTip>().Any(t => t.IsVisibleInTree());
            await HoverUntil(tree, () => AtCell(first.X, first.Y), Shown);
            Check(Shown(), "观战异形牌悬停命中");
            await HoverUntil(tree, () => AtCell(4, 0), () => !Shown());
            Check(!Shown() && observer.Board.TooltipText == "", "观战外框中的无效格不会命中卡牌或格子");
        }
        surface.QueueFree();
        GD.Print("HEX_PATH_OK equipment=3 center=changed expansion=31 reserve=restored observer=hover+hole");
    }

    private static void CheckHexProjection()
    {
        foreach (var size in new[] { new Vector2(312, 256), new Vector2(647, 420) })
        foreach (int row in new[] { 0, 1 })
        {
            var grid = BackpackHexGrid.Fit(new Rect2(11, 19, size.X, size.Y), 5, 5, row);
            foreach (var cell in new[] { new BackpackCell(2, 1), new BackpackCell(2, 2) })
            {
                var center = grid.Center(cell);
                var corners = BackpackHexGrid.Corners(grid.Box(cell));
                Check(grid.Hit(center) == cell && grid.Hit(grid.Box(cell).Position) != cell, "格心和空角分离");
                for (int i = 0; i < 6; i++)
                {
                    var other = BackpackCoordinates.Neighbor(cell, i, new(0, row));
                    var mid = (corners[i] + corners[(i + 1) % 6]) / 2;
                    var delta = (mid - center).Normalized();
                    Check(grid.Hit(mid - delta) == cell && grid.Hit(mid + delta) == other &&
                        (grid.Hit(mid) == cell || grid.Hit(mid) == other), "共边两侧与六邻一致");
                }
            }
        }
        GD.Print("HEX_HIT_OK centers=2 sides=6 origins=2 sizes=2");
    }

    private static async Task CheckHexPlayer(TestHome home, Npc actor)
    {
        var tree = home.GetTree();
        var scene = GD.Load<PackedScene>("res://scenes/loadout/player_card_loadout.tscn");
        PlayerCardLoadout Open()
        {
            var window = scene.Instantiate<PlayerCardLoadout>();
            home.AddChild(window);
            window.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            window.Open(actor);
            return window;
        }
        var overlay = Open();
        await Frames(tree, 3);
        var board = overlay.GetNode<PlayerLoadoutGrid>("%BoardGrid");
        var library = overlay.GetNode<PlayerLoadoutGrid>("%LibraryGrid");
        var bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        PlayerLoadoutView View() => ReadView(overlay);
        PlayerLoadoutCardView Find(string name) => View().Cards.Single(c => c.DefineId == name);
        Vector2 At(PlayerLoadoutGrid grid, BackpackPosition position) =>
            grid.GetGlobalTransformWithCanvas() * grid.GetCellCenter(position);
        Vector2 Field(int x, int y) => At(board, new(View().FieldOffset.X + x + 1, View().FieldOffset.Y + y + 1));
        var main = Find("Ling_ZeYuan");
        await Drag(tree, At(library, main.ShelfPosition!.Value), At(board, View().Dantian));
        Check(View().MainCardId == main.Id && View().Scan!.Batches.Count == 5, "逐行主功法预览");
        await Drag(tree, At(library, Find("Ling_GuiYuan").ShelfPosition!.Value), Field(2, 4));
        var sub = Find("Ling_GuiYuan");
        Check(sub.IsField && View().Scan!.Batches[0].Mode == BackpackScanMode.TopDown, "副功法不改扫法");
        await Drag(tree, Field(2, 4), Field(0, -1));
        Check(Find("Ling_GuiYuan").BoardPosition == sub.BoardPosition && Find("Ling_GuiYuan").IsField &&
            overlay.GetNode<Label>("%Notice").Text.Contains("功法不能放入备战区"), "副功法拖到备战区应留在原格并提示原因");
        overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 1;
        await Frames(tree, 2);
        var pair = View().Cards.Where(c => c.DefineId == "card_jin_heavy_slash").ToArray();
        await Drag(tree, At(library, pair[0].ShelfPosition!.Value), Field(0, 0), rotations: 1);
        await Drag(tree, At(library, pair[1].ShelfPosition!.Value), Field(3, 1), rotations: 5);
        Check(overlay.FindCard(pair[0].Id)!.Rotation == BackpackRotation.Clockwise60 &&
            overlay.FindCard(pair[1].Id)!.Rotation == BackpackRotation.Clockwise300, "同名卡的两个实例各自转向");
        await Drag(tree, Field(0, 1), Field(3, 3), rotations: 6, cancel: true, afterTurn: _ =>
            Check(LoadoutPreview(board).Contains(new Vector2I(View().FieldOffset.X + 3, View().FieldOffset.Y + 2)), "六转保持中心格"));
        await Drag(tree, Field(0, 1), Field(3, 1));
        Check(overlay.FindCard(pair[0].Id)!.LastCell == new BackpackCell(0, 1), "取消和重叠不改变原末格");
        await Drag(tree, At(library, Find("card_jin_slash").ShelfPosition!.Value), Field(0, -1));
        var reserve = Find("card_jin_slash");
        Check(reserve.IsReserve, "贴主包上斜边的备战卡");
        SaveLoadout(overlay);
        await Frames(tree, 2);
        Check(actor.GetReserveIds().Contains(reserve.Id), $"按实占格保存备战卡 {overlay.GetNode<Label>("%Notice").Text}");
        await Capture(tree, "player-hex.png");
        var layer = tree.Root.GetNode<DetailTips>("ClientDetailTips");
        foreach (var (x, id) in new[] { (0, pair[0].Id), (3, pair[1].Id) })
        {
            var cells = overlay.FindCard(id)!.Shape.Select(BackpackHexGrid.Local).ToArray();
            bool Matches() => layer.GetChildren().OfType<CardTip>().Any(t => t.IsVisibleInTree() &&
                t.GetNode<Label>("%ShapeLabel").Text == "形状" &&
                t.GetNode<Control>("%Shape").GetChildCount() == cells.Length &&
                cells.All(cell => t.HasNode($"%Shape/Cell_{cell.X}_{cell.Y}")) &&
                t.GetNodeOrNull<Label>("%Details/Hint/Value")?.Text is { } hint &&
                hint.Contains("同批争用") && !hint.Contains("末格") && !hint.Contains("功法区"));
            await HoverUntil(tree, () => Field(x, 1), Matches);
            Check(Matches(), $"同名异向实例按实际占格切换形状图和争用提示 {id}");
        }
        Move(tree.Root, Field(1, 2), Vector2.One);
        overlay.ShowDetails(board, Find("Ling_ZeYuan"), true);
        overlay.ShowDetails(board, Find("Ling_GuiYuan"), true);
        await Frames(tree, 4);
        var subTip = layer.GetChildren().OfType<CardTip>().Single(t => t.GetNode<Label>("%Title").Text == sub.Name && t.Visible);
        var ring = subTip.GetNode<Line2D>("%Backpack/ScanRing");
        var center = subTip.GetNode<Sprite2D>("%Backpack/Cell_2_2/Center");
        Check(ring.Closed && ring.Points.Length == 6 && ring.DefaultColor == UiPalette.Get("sweep.direction") &&
            ((ring.Points[0] + ring.Points[3]) / 2).IsEqualApprox(center.Position) &&
            !subTip.HasNode("%Backpack/ScanLine") && subTip.GetNode<Label>("%BackpackLabel").Text == "布局" &&
            subTip.GetNode<Label>("%Cultivation").Text == "16/150" && !subTip.GetNode<Label>("%Reward").Visible,
            "副功法用自己的蓝色六边框表示扩圈，保留进度，不显示扫法和下一节点文字");
        var wheel = CultivationDefineMgr.Instance.Get("Ling_WuXinLunZhuan");
        var wheelCard = CardDefineMgr.Instance.Get(wheel.ID);
        var wheelTip = CardTipData.Definition(wheelCard, null, null, wheelCard.GetShape(), wheel,
            PlayerLoadoutAttributes.RewardName, points: wheel.Points[1].Threshold);
        var preview = CardTipData.Definition(wheelCard, null, null, wheelCard.GetShape(), wheel, PlayerLoadoutAttributes.RewardName);
        Check(wheelTip.Reward.Length == 0 && preview.Reward.Split('\n').Any(line =>
            line.Contains("灵气射击") && line.Contains("灵盾术")), "持有的功法隐藏下一节点，未持有的预览仍按进度合并奖励");
        await Capture(tree, "hex-tips.png");
        DetailTips.ClearPinnedCards(overlay);
        overlay.GetNode<TabBar>("%LibraryTabs").CurrentTab = 0;
        await Frames(tree, 2);
        var columns = Find("Ling_YuQi");
        await Drag(tree, At(library, columns.ShelfPosition!.Value), Field(2, 2));
        Check(View().Scan!.Batches[0].Mode == BackpackScanMode.LeftToRight &&
            View().Scan!.Batches[0].Cells.Select(c => c.Y).SequenceEqual([0, 1, 2, 3, 4]), "逐列第一批从上往下");
        await Drag(tree, At(library, sub.ShelfPosition!.Value), Field(2, 2));
        Check(View().Scan!.Batches.Count == 4 && View().Scan!.Batches[0].Mode == BackpackScanMode.Outward, "换扩圈后预览更新");
        Move(tree.Root, Field(3, 2), Vector2.One);
        await Frames(tree, 2);
        await Capture(tree, "outward.png");
        overlay.Close();
        overlay.QueueFree();
        await Frames(tree, 2);
        overlay = Open();
        board = overlay.GetNode<PlayerLoadoutGrid>("%BoardGrid");
        await Frames(tree, 2);
        Check(View().MainCardId == main.Id && overlay.FindCard(pair[1].Id)!.Rotation == BackpackRotation.Clockwise300 &&
            Find("card_jin_slash").BoardPosition == reserve.BoardPosition, "未保存换功法撤销，保留备战和朝向");
        await Capture(tree, "reopened.png");
        await CheckPracticeBoard(home, actor, board, View(), reserve.Id);
        // 在可拆物品上旋转并取消拖动，右键仍属于拖动，空闲才拆分。
        bag = overlay.GetNode<PlayerLoadoutGrid>("%BagGrid");
        var stack = Find("card_item_lingshi");
        var sword = Find("card_fabao_jian");
        var stackPoint = At(bag, stack.ShelfPosition!.Value);
        await Drag(tree, At(bag, sword.ShelfPosition!.Value), stackPoint, rotations: 1, cancel: true);
        Check(Find(sword.DefineId).ShelfPosition == sword.ShelfPosition && Find(stack.DefineId).Stack == 3,
            "取消旋转保留持有栏位置和份数");
        Click(tree.Root, stackPoint, MouseButton.Right, shift: true);
        await Frames(tree, 2);
        var split = overlay.GetChildren().OfType<ConfirmationDialog>().Single(d => d.Visible);
        split.Hide();
        await Frames(tree, 1);
        Click(tree.Root, Field(0, -1), MouseButton.Right);
        Check(!Find("card_jin_slash").IsReserve, "空闲右键取下");
        overlay.Close();
        overlay.QueueFree();
        await Frames(tree, 2);
        GD.Print("HEX_PLAYER_OK rotation=60+300 turns=6 switched=true reopened=true");
    }
    // 装配专项的最后使用已保存的正式构筑，收功后的伤势与消耗不会影响其他摆位用例。
    private static async Task CheckPracticePlayback(TestHome home, Npc actor)
    {
        var tree = home.GetTree();
        var action = BehaviorMgr.Instance.GetCards(actor.Id).First(card => card.DefineId == "Behavior_practice");
        var page = GD.Load<PackedScene>("res://scenes/practice/practice_preparation.tscn").Instantiate<PracticePreparation>();
        home.AddChild(page);
        var definition = BehaviorCardDataMgr.Instance.Get(action.DefineId);
        var book = actor.GetMainGongFa()!;
        int points = book.CurrentPoint, realm = actor.PracticeData.RealmProgress, usage = action.UsageCount;
        var date = WorldTime.CurrentDate;
        PracticePlayback? playback = null;
        try
        {
            page.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            page.Open(actor, definition.DurationWeeks);
            var effect = page.GetNode<Label>("%PracticeEffect");
            Check(effect.Visible && effect.Text == CardDefineMgr.Instance.Get(book.DefineId).Desc,
                "修炼准备页展示主功法卡面上的完整效果说明");
            page.StartRequested += () =>
            {
                var (replay, issue) = PracticeReplay.Run(actor, action.Id);
                playback = new PracticePlayback(replay ?? throw new InvalidOperationException(issue));
                page.Begin(playback, null);
            };
            await Frames(tree, 3);
            var board = page.GetNode<BackpackView>("%Board");
            var arena = page.GetNode<ObserverArena>("%Arena");
            var start = page.GetNode<Button>("%StartButton");
            var before = board.GetGlobalRect().GetCenter();
            Check(!arena.Visible && !start.Disabled, "正式配装可开始，准备时未显示战斗舞台");
            Click(tree.Root, start.GetGlobalTransformWithCanvas() * (start.Size / 2));
            var run = playback ?? throw new InvalidOperationException("点击开始没有取得完整闭关回放");
            var result = run.Replay.Result;
            var last = run.Replay.Frames[^1];
            bool SettledOnce() => action.UsageCount == usage + 1 && book.CurrentPoint == points + result.MethodGain &&
                actor.PracticeData.RealmProgress == realm + result.RealmGain && WorldTime.CurrentDate == date;
            Check(SettledOnce() && run.Replay.Frames.Count == definition.RunTicks + 1 &&
                run.Snapshot.Tick == 0 && run.Current.CompletedWeeks == 0 && run.Current.BasePoints == 0 &&
                run.Current.OperationPoints == 0 && last.Presentation.Snapshot.IsFinished &&
                last.CompletedWeeks == result.DurationWeeks && last.BasePoints == result.BasePoints &&
                last.OperationPoints == result.OperationPoints, "进入舞台前已结算，回放仍停在开场且末帧收益完整");
            var timeout = Godot.Time.GetTicksMsec() + 5000;
            while (run.Snapshot.Tick == 0 && Godot.Time.GetTicksMsec() < timeout)
            {
                Check(board.IsVisibleInTree(), "背包在过场中消失");
                await Frames(tree, 1);
            }
            var at = board.GetGlobalRect().GetCenter();
            var target = page.GetNode<Control>("%StageSlot").GetGlobalRect().GetCenter();
            GD.Print($"PRACTICE_TRAVEL tick={run.Snapshot.Tick} start={before} end={at} target={target} " +
                $"arena={arena.IsVisibleInTree()} button={start.IsVisibleInTree()} seated={page.GetNode<Control>("%Seated").IsVisibleInTree()}");
            Check(run.Snapshot.Tick > 0 && ReferenceEquals(page.GetNode<ObserverBackpackView>("%Grid").Board, board) &&
                arena.IsVisibleInTree() && !start.IsVisibleInTree() && page.GetNode<Control>("%Seated").IsVisibleInTree() &&
                at.IsEqualApprox(target) && at.X > before.X && at.Y < before.Y, "同一块背包移到舞台中上方后开始回放");
            Press(page.GetNode<Button>("%Pause"));
            int heldTick = run.Snapshot.Tick;
            double speed = run.Speed;
            Press(page.GetNode<Button>("%Speed"));
            await tree.ToSignal(tree.CreateTimer(.25), SceneTreeTimer.SignalName.Timeout);
            Check(run.Paused && run.Speed != speed && run.Snapshot.Tick == heldTick && SettledOnce(),
                "暂停中换速不推进画面，不改已提交的闭关结果");
            await Capture(tree, "practice-stage.png");
            Press(page.GetNode<Button>("%Skip"));
            Check(run.Complete && run.Snapshot.Tick == definition.RunTicks && ReferenceEquals(run.Current, last) &&
                page.GetNode<Button>("%Leave").IsVisibleInTree() && SettledOnce(),
                "暂停后跳过当场显示原记录的末帧和收功结果，不补跑或重复提交");

            // 同一份记录从头播到尾，不重开闭关，也不依赖场景中仍有一个 Stage。
            var normal = new PracticePlayback(run.Replay);
            normal.Start();
            var gains = run.Replay.Frames.SelectMany(f => f.Presentation.Events)
                .Where(e => e.CultivationGain > 0).ToArray();
            var seen = new System.Collections.Generic.Dictionary<long, PresentationCue>();
            void CheckGains()
            {
                foreach (var cue in normal.Cues.Where(c => c.Event.CultivationGain > 0))
                {
                    if (!seen.TryAdd(cue.Event.Sequence, cue))
                        Check(ReferenceEquals(seen[cue.Event.Sequence], cue), "同一笔修为没有重启飘字");
                }
            }
            CheckGains();
            for (int i = 0; i < definition.RunTicks + 100 && !normal.Complete; i++)
            {
                normal.Advance(1 / BattleObserverSession.TicksPerSecond);
                CheckGains();
            }
            Check(gains.Length == seen.Count && gains.All(e => seen[e.Sequence].Event.Card?.Id == e.Card!.Id),
                "逐笔收益都显示在执行卡上，开场不会重复计数");
            if (book.DefineId == "Ling_WuXinLunZhuan")
            {
                // 基础补灵扣 MP。只有 GenerateMana 的实际落格触发五行轮转功。
                var opening = run.Replay.Frames[0].Presentation.Events;
                Check(opening.Count(e => e.ManaDrawMp > 0) == 1 && gains.Length > 0 &&
                    gains.All(e => e.Tick > 0 && e.Card?.Id == book.Id), "开场补灵仅扣蓝，生成灵元时收益归主功法");
                var actions = run.Replay.Frames.SelectMany(f => f.Presentation.Events)
                    .Where(e => e.CardUsed != null && e.Card?.DefineId == "card_ling_lun_zhuan_wan_yong")
                    .Select(e => e.ActionId).ToHashSet();
                Check(gains.Any(e => e.CultivationGain == 2 && actions.Contains(e.ActionId)),
                    "万用转化成功生成时，执行获得修为的是主功法");
            }
            GD.Print($"PRACTICE_GAINS total={gains.Length} opening={gains.Count(e => e.Tick == 0)} seen={seen.Count}");
            Check(normal.Complete && ReferenceEquals(normal.Current, last) && SettledOnce(),
                "完整回放和直接跳过到达同一末帧，使用次数、功法和境界均未重复写回");
        }
        finally
        {
            page.SetProcess(false);
            page.QueueFree();
            await Frames(tree, 1);
        }
    }

    // 同一套真实配装跨页面观察。两处可有不同的留白，比较相对于主包的占格与实例而非像素。
    private static async Task CheckPracticeBoard(TestHome home, Npc actor, PlayerLoadoutGrid editor,
        PlayerLoadoutView loadout, int reserveId)
    {
        var tree = home.GetTree();
        var page = GD.Load<PackedScene>("res://scenes/practice/practice_preparation.tscn").Instantiate<PracticePreparation>();
        home.AddChild(page);
        try
        {
            page.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            page.Open(actor, BehaviorCardDataMgr.Instance.Get("Behavior_practice").DurationWeeks);
            await Frames(tree, 2);
            var preview = page.GetNode<BackpackView>("%Board");
            var original = editor.GetNode<BackpackView>("BoardSurface");
            Check(preview.SceneFilePath == original.SceneFilePath && preview.SceneFilePath == "res://scenes/ui/Backpack.tscn",
                "修炼和紫府应使用同一个场景");
            var saved = actor.GetBackpackSnapshot();
            var main = PlayerLoadoutView.MainAnchor(saved);
            var previewMain = preview.FindByKey($"{actor.Id}/{loadout.MainCardId}")?.Cells
                ?? throw new InvalidOperationException("修炼准备没有显示已保存的主功法");
            var offset = new BackpackCell(previewMain.Min(c => c.X) - main.X, previewMain.Min(c => c.Y) - main.Y);
            foreach (var entry in saved.PlacedCards.Where(entry => entry.Position.HasValue))
            foreach (var cell in entry.OccupiedCells)
            {
                var at = new BackpackCell(cell.X + loadout.FieldOffset.X, cell.Y + loadout.FieldOffset.Y);
                var expected = original.Find(at);
                var displayed = preview.Find(new(offset.X + cell.X, offset.Y + cell.Y));
                Check(expected != null && expected.Key == $"{actor.Id}/{entry.CardId}" &&
                    displayed?.Key == expected.Key && displayed.Face.Rotation == expected.Face.Rotation,
                    "修炼预览与紫府保存的朝向和占格应一致");
            }
            string key = $"{actor.Id}/{reserveId}";
            var reserve = preview.FindByKey(key)?.Cells.First()
                ?? throw new InvalidOperationException("修炼准备没有显示已保存的备战卡");
            Vector2 Target() => preview.GetGlobalTransformWithCanvas() * preview.Grid.Center(reserve);
            await HoverUntil(tree, Target, () => preview.Hovered?.Key == key);
            Check(preview.Hovered?.Face.IsReserve == true && preview.Hovered.Key == key, "修炼可查看主包外的备战卡");
            Click(tree.Root, Target(), MouseButton.Right);
            Check(preview.Find(reserve)?.Key == key && actor.GetReserveIds().Contains(reserveId), "修炼右键不得卸下备战卡");
            Click(tree.Root, Target());
            await Frames(tree, 1);
            Check(DetailTips.IsPinned(preview, key), "修炼点击能固定详情");
            page.Hide();
            Check(!DetailTips.IsPinned(preview, key), "进入整备时不能残留修炼详情");
        }
        finally
        {
            page.QueueFree();
            await Frames(tree, 2);
        }
    }
}
