using Godot;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;
using Xianxia.Client.Battle;
using Xianxia.Client.Templates;

namespace Xianxia.Client.UI;

/// <summary>仅 F6：把纯值案例交给正式绘制和详情。没有角色、战斗会话、保存或回放文件。</summary>
public partial class UnifiedCardPreview : Control
{
    private readonly ObserverArtCatalog art = new();
    private ObserverBackpackView pack = null!;
    private Button[] steps = [];
    private Button overlay = null!, pair = null!;
    private NpcSnapshot initial = null!, shown = null!;
    private int? releasing;
    private event System.Action? StepChanged;
    private CombatPresentationCard first = null!;
    private float zoom = 1;

    public override void _Ready()
    {
        // 未注册的 F6 场景会启动默认 autoload。仅预览期间停住世界步和写偏好的快捷键。
        var host = GetNode<GameBootstrap>("/root/GameBootstrap");
        var scale = GetNode<ClientUiScale>("/root/ClientUiScale");
        bool running = host.IsPhysicsProcessing(), shortcuts = scale.IsProcessingInput();
        host.SetPhysicsProcess(false);
        scale.SetProcessInput(false);
        var window = GetWindow();
        var oldSize = window.Size;
        var oldCanvas = window.ContentScaleSize;
        var oldMode = window.ContentScaleMode;
        var oldAspect = window.ContentScaleAspect;
        float oldZoom = window.ContentScaleFactor;
        void ApplyZoom() => window.ContentScaleFactor = zoom;
        var size = GetNode<Button>("Page/Tools/Resolution");
        var factor = GetNode<Button>("Page/Tools/Zoom");
        overlay = GetNode<Button>("Page/Tools/Overlay");
        var tools = GetNode<Control>("Page/Tools");
        pair = new Button { Name = "Pair", Text = "木火对照 [M]", ToggleMode = true };
        tools.AddChild(pair);
        tools.MoveChild(pair, 1);
        ShortcutFor(pair, Key.M);
        // 无头和编辑器嵌入窗口可能不接受改窗；保持逻辑画布可测，明确标出非原生尺寸。
        var canvas = new Vector2I(1280, 720);
        void ReadSize() => size.Text = (window.Size == canvas ? "" : "画布 ") + $"{canvas.X} × {canvas.Y} [R]";
        void Resize()
        {
            window.Size = canvas;
            window.ContentScaleSize = canvas;
            ReadSize();
        }
        window.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        window.FocusEntered += ApplyZoom;
        window.SizeChanged += ReadSize;
        TreeExiting += () =>
        {
            window.FocusEntered -= ApplyZoom;
            window.SizeChanged -= ReadSize;
            window.ContentScaleMode = oldMode;
            window.ContentScaleAspect = oldAspect;
            window.ContentScaleSize = oldCanvas;
            window.ContentScaleFactor = oldZoom;
            window.Size = oldSize;
            host.SetPhysicsProcess(running);
            scale.SetProcessInput(shortcuts);
        };
        Resize();
        ApplyZoom();
        size.Pressed += () => { canvas = canvas.X == 1280 ? new(1920, 1080) : new(1280, 720); Resize(); };
        factor.Pressed += () => { zoom = zoom == 1 ? 1.25f : 1; ApplyZoom(); factor.Text = $"{zoom * 100:0}% [S]"; };
        ShortcutFor(size, Key.R); ShortcutFor(factor, Key.S); ShortcutFor(overlay, Key.C);

        var board = GetNode<Control>("Page/Compare/Board");
        foreach (var name in new[] { "Title", "Scan", "ScanState", "Grid/GridPreview" }) board.GetNode<Control>(name).Hide();
        board.GetNode<Control>("Scroll").SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        pack = board.GetNode<ObserverBackpackView>("Grid");
        pack.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, margin: 16);
        pack.Configure(art, board.GetThemeStylebox("panel", "CellPanel") as StyleBoxFlat);
        var catalog = TemplateCatalog.Load(GameBootstrap.ResolveDataRoot());
        MakePair(catalog);
        shown = initial;
        AddColumn("模板编辑器 · 需求", 0, catalog);
        AddColumn("玩家背包 · 需求", 1, catalog);
        AddColumn("战斗观察 · 充能", 2, catalog);
        steps = GetNode<Control>("Page/Steps").GetChildren().OfType<Button>().ToArray();
        foreach (int index in Enumerable.Range(0, steps.Length))
        {
            ShortcutFor(steps[index], Key.Key1 + index);
            steps[index].Pressed += () => ShowStep(index);
        }
        pair.Pressed += () => ShowStep(System.Array.FindIndex(steps, b => b.Disabled));
        ShowStep(0);
    }

    private static void ShortcutFor(Button button, Key key) =>
        button.Shortcut = new Shortcut { Events = [new InputEventKey { Keycode = key }] };

    // 对照的是各处的格内卡面，不启动或冒充三个业务宿主。
    private void AddColumn(string title, int column, TemplateCatalog catalog)
    {
        bool battle = column == 2;
        var panel = new PanelContainer { Name = new[] { "Template", "Loadout", "Observer" }[column], SizeFlagsHorizontal = SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", ObserverWidgets.Style(new Color(battle ? "163233" : "ebdbb7")));
        GetNode<Control>("Page/Samples").AddChild(panel);
        var stack = new VBoxContainer();
        panel.AddChild(stack);
        var heading = new Label { Text = title + "　/　纯值非实战", HorizontalAlignment = HorizontalAlignment.Center };
        heading.AddThemeFontSizeOverride("font_size", 16);
        heading.AddThemeColorOverride("font_color", new Color(battle ? "ffdc99" : "28483b"));
        stack.AddChild(heading);
        var row = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        stack.AddChild(row);
        foreach (var (id, slot) in new[] { ("card_fabao_jian", 0), ("bp_soul_reserve_pair", 1) })
        {
            var def = catalog.GetCard(id)!;
            var body = def.GetShape(catalog.GetShape);
            const BackpackRotation turn = BackpackRotation.Clockwise60;
            var shape = BackpackCoordinates.Rotate(body, body, turn);
            var stock = new CardSnapshot(11 + slot, id, def.DisplayName, shape.Count,
                "Waiting", false, 0, 0, false, false, shape.Select(BackpackHexGrid.Local).Select(c => new CellSnapshot(c.X, c.Y)).ToArray(),
                [], def.ManaCost.Select(p => new ElementAmount(p.Key, p.Value)).ToArray()) { Shape = shape, Rotation = (int)turn };
            var definition = CardTipData.Definition(def, art.Card(id), art, shape, null, PlayerLoadoutAttributes.RewardName) with { Rotation = turn };
            var view = new Control { Name = slot == 0 ? "First" : "Second", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddChild(view);
            CardSnapshot sample = stock;
            CardTipData tip = definition;
            BackpackCell[] cells = [];
            StepChanged += () =>
            {
                var next = pair.ButtonPressed ? shown.Cards[slot] : stock;
                if (next.Id != sample.Id) DetailTips.ClearPinnedCards(view);
                DetailTips.Hide(view);
                sample = next;
                cells = sample.Shape.Select(BackpackHexGrid.Local).ToArray();
                // 战前只列本定义所需份额，绝不把战斗实付数或冻结标记带回装配。
                tip = battle ? ObserverBackpackView.CardData(shown, sample, art) : !pair.ButtonPressed ? definition :
                    new CardTipData(sample.Name, "纯值样例 · 战前需求")
                    {
                        Shape = sample.Shape, Assets = art, Keywords = first.Keywords, Rotation = first.Rotation,
                        Mana = first.ManaCost.Select(m => System.Collections.Generic.KeyValuePair.Create(m.Element, m.Count)).ToArray()
                    };
                view.QueueRedraw();
            };
            BackpackHexGrid Grid() => BackpackHexGrid.FitCells(new Rect2(Vector2.Zero, view.Size).Grow(-8), cells, 136);
            view.Draw += () =>
            {
                var grid = Grid();
                var boxes = cells.Select(grid.Box).ToArray();
                var bounds = boxes.Aggregate((a, b) => a.Merge(b));
                if (battle)
                {
                    ObserverCardPainter.Draw(view, art, sample, bounds, boxes, 0, flash: releasing == sample.Id ? 1 : 0);
                    return;
                }
                SharedCardFace.Draw(view, bounds, boxes, sample.Name, tip.Art, sample.Rotation, art.CardTranspose(sample.DefineId),
                    tip.Mana.Select(p => new SharedCardFace.Cost(p.Key, p.Value)), dashed: column == 1 && slot == 1,
                    selected: overlay.ButtonPressed);
                if (overlay.ButtonPressed) SharedCardFace.Landing(view, grid, cells[^1], column == 1, column == 0 ? "重叠" : "");
            };
            view.Resized += view.QueueRedraw;
            overlay.Pressed += view.QueueRedraw;
            view.MouseExited += () => DetailTips.Hide(view);
            view.GuiInput += e =>
            {
                if (e is not InputEventMouse mouse) return;
                if (!cells.Contains(Grid().Hit(mouse.Position))) { DetailTips.Hide(view); return; }
                if (column == 1 && mouse is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
                    DetailTips.PinCard(view, sample.Id.ToString(), tip);
                else DetailTips.ShowCard(view, sample.Id.ToString(), tip);
            };
        }
    }

    private void MakePair(TemplateCatalog catalog)
    {
        var shape = catalog.GetShape("L3")!.Cells;
        CombatPresentationCard Card(int id, int x, string[] paid) => new(id, "preview_mu_huo", "木火引", shape.Count,
            ["Active"], [new("Mu", 2), new("Huo", 1)], paid,
            BackpackCoordinates.GetCells(new(x, 0), shape, shape, default).Select(c => new PresentationCell(c.X, c.Y)).ToArray(),
            shape.Select(c => new PresentationCell(c.X, c.Y)).ToArray()) { Rotation = BackpackRotation.None };
        first = Card(101, 0, ["Mu", "Mu"]);
        var second = Card(102, 3, ["Mu", "Mu", "Huo"]);
        var valid = Enumerable.Range(0, 15).Select(i => new CellSnapshot(i % 5, i / 5))
            .Where(c => c.Y != 2 || c.X is > 0 and < 4).ToArray();
        var bag = new BackpackSnapshot(5, 3, valid.Length, 0, 0, 1, 0, 0, 0, valid, [new(2, 1, "Huo")])
        {
            ScanBatches = valid.GroupBy(c => c.Y).Select(g => new BackpackScanBatch(BackpackScanMode.TopDown, g.Key,
                g.Select(c => new BackpackCell(c.X, c.Y)).ToArray())).ToArray()
        };
        initial = new NpcSnapshot(1, "纯值样例", "TeamA", "Active", 0, 0, 0, 0, null, null, null, bag,
            [BattlePresentationState.Copy(first, 0), BattlePresentationState.Copy(second, 0) with { IsFrozen = true }], [], null);
    }

    // 每次选步都从相同样本开始。明确的分配、使用事件只进前端归并器，不从扫光或足额推断使用。
    private void ShowStep(int index)
    {
        for (int i = 0; i < steps.Length; i++) steps[i].Disabled = i == index;
        var snapshot = new BattleSnapshot(0, 0, 10, false, [initial], null, null);
        releasing = null;
        void Project(CombatPresentationEvent fact, bool finish)
        {
            var cue = new PresentationCue(fact, snapshot, snapshot, 0, 1, 0, 1);
            snapshot = BattlePresentationState.Apply(snapshot, cue, false);
            if (finish) snapshot = BattlePresentationState.Apply(snapshot, cue, true);
            else if (fact.CardUsed != null) releasing = fact.Card!.Id; // 使用记录的峰值帧
        }
        if (index >= 2)
        {
            string[] full = ["Mu", "Mu", "Huo"];
            Project(new CombatPresentationEvent(1, 1, false, CombatPresentationKind.ManaAssigned, initial.Id,
                first with { AssignedElements = full }, 1, null, null, null,
                ManaAssigned: new(new(2, 1), "Huo", first.AssignedElements, full)), true);
            Project(new CombatPresentationEvent(1, 2, false, CombatPresentationKind.CardUsed, initial.Id,
                first with { AssignedElements = [] }, 1, null, null, null, CardUsed: new(full, [])), index == 3);
        }
        var npc = shown = snapshot.Participants[0];
        var scan = npc.Backpack with { BatchIndex = System.Math.Min(index, 2), ScanProgress = index == 1 ? 5 : 0 };
        pack.Submit(npc, snapshot.TicksPerBatch, false, scan);
        pack.SetEffects(releasing is int id ? [new(id, 1f)] : [], []);
        StepChanged?.Invoke();
        foreach (var card in npc.Cards)
        {
            var root = GetNode<Control>("Page/Compare/" + (card.Id == first.Id ? "First" : "Second"));
            root.GetNode<CardTip>("Detail").Bind(ObserverBackpackView.CardData(npc, card, art));
            string side = card.Id == first.Id ? "甲" : "乙";
            root.GetNode<Label>("Caption").Text = $"{side} #{card.Id}　纯值非实战 · 使用 {card.UseCount} 次";
        }
        string[] status = ["甲缺一火 · 乙足额冻结", "扫过两卡 · 未使用", "甲补火并收到使用记录", "甲充能复位 · 乙仍冻结"];
        string cases = pair.ButtonPressed ? "木火引 0° · 左甲右乙" : "长剑有图 / 双魂符缺图 · 60°";
        GetNode<Label>("Page/Hint").Text = $"5 × 3 缺角盘　/　{status[index]}　　{cases}　·　悬停查看，玩家栏右卡备战、单击固定";
    }
}
