using Godot;
using System;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Templates;

/// <summary>角色模板编辑器和 TCA 工作台共用的功法属性与奖励表单。</summary>
internal static class CultivationAuthoringFields
{
    internal static CultivationDefine CreateDraft() => new() { PathType = PracticePath.Ling, RealmLevel = 1 };

    internal static void Add(VBoxContainer mount, TemplateCatalog catalog, CardDefine card, CultivationDefine cultivation,
        CultivationDefine? original, Action changed)
    {
        FlowText(mount, "功法数据", 21);
        var fields = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        fields.AddThemeConstantOverride("h_separation", 16);
        fields.AddThemeConstantOverride("v_separation", 6);
        mount.AddChild(fields);

        var path = new OptionButton { Name = "CultivationPath", FitToLongestItem = false };
        path.AddItem("灵修", (int)PracticePath.Ling);
        path.AddItem("武修", (int)PracticePath.Wu);
        path.AddItem("魂修", (int)PracticePath.Hun);
        if (original?.PathType == PracticePath.None) path.AddItem("无道途", (int)PracticePath.None);
        path.Select(path.GetItemIndex((int)cultivation.PathType));
        path.ItemSelected += index => { cultivation.PathType = (PracticePath)path.GetItemId((int)index); changed(); };
        CardAuthoringFields.Row(fields, "道途", path).CustomMinimumSize = new(196, 0);
        var realm = NumberField("境界等级", 0, int.MaxValue, 1, cultivation.RealmLevel, value => cultivation.RealmLevel = (int)value);
        realm.TooltipText = "0 表示通用，可跨境界修炼。";
        NumberField("修炼上限", 1, int.MaxValue, 1, cultivation.MaxPoint, value => cultivation.MaxPoint = (int)value);
        NumberField("完整度", 0, 1, 0.01, cultivation.Completeness, value => cultivation.Completeness = (float)value);
        var width = NumberField("背包宽", 1, 100, 1, cultivation.BackpackWidth, value => cultivation.BackpackWidth = (int)value);
        var height = NumberField("背包高", 1, 100, 1, cultivation.BackpackHeight, value => cultivation.BackpackHeight = (int)value);
        var scan = new OptionButton { Name = "CultivationScanMode", FitToLongestItem = false };
        scan.AddItem("请选择扫法", 0);
        scan.SetItemDisabled(0, true);
        scan.AddItem("从上到下", (int)BackpackScanMode.TopDown);
        scan.AddItem("从左到右", (int)BackpackScanMode.LeftToRight);
        scan.AddItem("从功法格扩圈", (int)BackpackScanMode.Outward);
        scan.Select(Math.Max(0, scan.GetItemIndex((int)cultivation.ScanMode)));
        CardAuthoringFields.Row(fields, "扫描方式", scan).CustomMinimumSize = new(238, 0);

        var preview = new VBoxContainer { Name = "CultivationLayout" };
        mount.AddChild(preview);
        void RefreshLayout()
        {
            Clear(preview);
            foreach (int level in cultivation.BackpackLevels.Select(l => l.Level).Append(1).Distinct().Order())
            {
                try
                {
                    var layout = TemplateCardStore.BuildCultivationLayout(card, cultivation, catalog, original, level, preview: true);
                    string title = $"{level} 级背包 {layout.Width}×{layout.Height} · 本体 {layout.MainCardCells.Count} 格";
                    if (cultivation.ScanMode != BackpackScanMode.Outward)
                    {
                        var anchor = new BackpackCell(layout.MainCardCells.Min(c => c.X), layout.MainCardCells.Min(c => c.Y));
                        FlowText(preview, $"{title} · 锚点 {BackpackCoordinates.ToPosition(anchor)}", 15);
                        continue;
                    }
                    AddScanCenter(preview, title, layout, cell =>
                    {
                        var draft = cultivation.BackpackLevels.FirstOrDefault(l => l.Level == level);
                        if (draft == null) cultivation.BackpackLevels.Add(draft = layout);
                        draft.ScanCenter = cell;
                        changed();
                    });
                }
                catch (Exception exception) when (exception is InvalidOperationException or System.IO.InvalidDataException)
                {
                    FlowText(preview, exception.Message, 15);
                }
            }
        }
        scan.ItemSelected += index =>
        {
            cultivation.ScanMode = (BackpackScanMode)scan.GetItemId((int)index);
            changed();
            RefreshLayout();
        };
        width.ValueChanged += _ => RefreshLayout();
        height.ValueChanged += _ => RefreshLayout();
        RefreshLayout();
        BuildCultivationRewards(mount, catalog, cultivation, changed);

        SpinBox NumberField(string label, double min, double max, double step, double value, Action<double> assign)
        {
            var input = new SpinBox { MinValue = min, MaxValue = max, Step = step, Value = value };
            CardAuthoringFields.Row(fields, label, input).CustomMinimumSize = new(196, 0);
            input.ValueChanged += newValue => { assign(newValue); changed(); };
            return input;
        }
    }

    /// <summary>本体整张先扫。只有本体上的六边形可以点选，外围数字表示离圆心的圈数。</summary>
    private static void AddScanCenter(VBoxContainer mount, string title, BackpackLevelDefine layout, Action<BackpackCell> select)
    {
        const float radius = 19;
        float width = Mathf.Sqrt(3) * radius;
        var body = layout.MainCardCells.ToHashSet();
        var info = FlowText(mount, "", 15);
        var scroll = new ScrollContainer { CustomMinimumSize = new(0, Math.Min(196, (layout.Height * 1.5f + 0.5f) * radius + 6)) };
        var board = new Control
        {
            Name = $"ScanCenterLevel{layout.Level}",
            CustomMinimumSize = new(width * (layout.Width + 0.5f), (layout.Height * 1.5f + 0.5f) * radius),
            TooltipText = "青色和金色格一同首扫，点击本体选圆心。外围数字为圈数。"
        };
        mount.AddChild(scroll);
        scroll.AddChild(board);
        var grid = new BackpackHexGrid(Vector2.Zero, width);
        BackpackCell? center = layout.ScanCenter is { } saved && body.Contains(saved) ? saved : null;
        void Refresh()
        {
            info.Text = title + (center is { } cell ? $" · 圆心 {BackpackCoordinates.ToPosition(cell)}"
                : layout.ScanCenter == null ? " · 点击青色格选圆心" : " · 原圆心失效，请重新点选");
            board.QueueRedraw();
        }
        board.Draw += () =>
        {
            var font = board.GetThemeDefaultFont();
            for (int y = 0; y < layout.Height; y++)
            for (int x = 0; x < layout.Width; x++)
            {
                var cell = new BackpackCell(x, y);
                var position = grid.Center(cell);
                bool first = body.Contains(cell);
                grid.Draw(board, cell, cell == center ? UiPalette.Get("shape.center") : first ? UiPalette.Get("shape.first") : UiPalette.Get("shape.cell"), inset: 1);
                if (cell == center)
                    board.DrawTextureRect(GameBootstrap.Assets.UiImage("scan.origin"),
                        new Rect2(position - Vector2.One * 7, Vector2.One * 14), false, UiPalette.Get("detail.value"));
                else if (!first && center is { } origin)
                    board.DrawString(font, position + new Vector2(-14, 5), BackpackCoordinates.Distance(origin, cell).ToString(),
                        HorizontalAlignment.Center, 28, UiPalette.FontSize("note"), UiPalette.Get("text.secondary"));
            }
        };
        board.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click) return;
            var cell = grid.Hit(click.Position);
            if (cell == center || !body.Contains(cell)) return;
            board.AcceptEvent();
            center = cell;
            select(cell);
            Refresh();
        };
        Refresh();
    }

    private static void BuildCultivationRewards(VBoxContainer mount, TemplateCatalog catalog, CultivationDefine cultivation, Action changed)
    {
        var header = new HBoxContainer();
        mount.AddChild(header);
        FlowText(header, "修炼奖励节点", 18, false);
        var scroll = new ScrollContainer
        {
            Name = "CultivationRewards",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        mount.AddChild(scroll);
        scroll.AddChild(rows);

        void RefreshRewards()
        {
            Clear(rows);
            var points = cultivation.Points ?? [];
            scroll.Visible = points.Length > 0;
            scroll.CustomMinimumSize = new Vector2(0, Math.Min(points.Length, 3) * 38);
            foreach (var point in points)
            {
                var row = new HBoxContainer();
                rows.AddChild(row);
                bool cardReward = point.Type == CultivationPointType.Card;
                var threshold = new SpinBox
                {
                    Name = "RewardThreshold",
                    MinValue = 0,
                    MaxValue = int.MaxValue,
                    Step = 1,
                    Value = point.Threshold,
                    Suffix = "点",
                    Editable = cardReward,
                    TooltipText = "修炼达到多少点时发放奖励"
                };
                row.AddChild(threshold);
                threshold.ValueChanged += value => { point.Threshold = (int)value; changed(); };

                string reward = point.Type switch
                {
                    CultivationPointType.Card => !string.IsNullOrEmpty(point.RefId) && catalog.GetCard(point.RefId) is { } definition
                        ? DefinitionName(definition) : "缺失 · " + point.RefId,
                    CultivationPointType.Modifier => string.Join("，", point.StatModifiers.Select(item =>
                        DetailTips.StatAmount(item.StatId, item.Type, item.Value, catalog.GetStat(item.StatId)?.DisplayName ?? item.StatId))),
                    _ => $"{point.Type} · {point.RefId}"
                };
                var choose = FlowButton(row, reward, () =>
                    ShowCultivationRewardPicker(mount, catalog, point.RefId, id =>
                    {
                        point.RefId = id;
                        changed();
                        RefreshRewards();
                    }), height: 32);
                choose.Name = "RewardCard";
                choose.TooltipText = cardReward ? $"更换奖励卡牌 [{point.RefId}]" : reward;
                choose.Disabled = !cardReward;
                var remove = new Button { Text = "×", TooltipText = "移除节点", CustomMinimumSize = new Vector2(32, 32) };
                row.AddChild(remove);
                remove.Pressed += () =>
                {
                    cultivation.Points = points.Where(existing => !ReferenceEquals(existing, point)).ToArray();
                    changed();
                    RefreshRewards();
                };
            }
        }

        var add = new Button { Text = "＋ 添加卡牌奖励", Name = "AddCultivationReward" };
        header.AddChild(add);
        add.Pressed += () => ShowCultivationRewardPicker(mount, catalog, "", id =>
        {
            var point = new CultivationPointDefine { Type = CultivationPointType.Card, RefId = id };
            cultivation.Points = [.. (cultivation.Points ?? []), point];
            changed();
            RefreshRewards();
            scroll.CallDeferred(ScrollContainer.MethodName.EnsureControlVisible, rows.GetChild<Control>(rows.GetChildCount() - 1));
        });
        RefreshRewards();
    }

    private static void ShowCultivationRewardPicker(Control owner, TemplateCatalog catalog, string current, Action<string> selected)
    {
        var dialog = new ConfirmationDialog
        {
            Title = "选择奖励卡牌",
            OkButtonText = "选定卡牌",
            CancelButtonText = "取消"
        };
        var body = new VBoxContainer();
        var search = new LineEdit { Name = "RewardSearch", PlaceholderText = "搜索卡牌名称或 ID" };
        var list = new ItemList { Name = "RewardCardList", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddChild(search);
        body.AddChild(list);
        dialog.AddChild(body);
        owner.AddChild(dialog);

        var cards = catalog.Cards.OrderBy(DefinitionName, StringComparer.Ordinal).ToArray();
        void RefreshResults(string text)
        {
            list.Clear();
            string query = text.Trim();
            foreach (var card in cards)
            {
                string name = DefinitionName(card);
                if (!name.Contains(query, StringComparison.OrdinalIgnoreCase) && !card.ID.Contains(query, StringComparison.OrdinalIgnoreCase))
                    continue;
                int index = list.AddItem($"{name}  [{card.ID}]");
                list.SetItemMetadata(index, card.ID);
                if (card.ID == current) list.Select(index);
            }
            if (list.ItemCount == 1) list.Select(0);
            dialog.GetOkButton().Disabled = list.GetSelectedItems().Length == 0;
        }
        void Confirm()
        {
            if (list.GetSelectedItems() is not [int index]) return;
            selected(list.GetItemMetadata(index).AsString());
            dialog.Hide();
            dialog.QueueFree();
        }
        search.TextChanged += RefreshResults;
        search.TextSubmitted += _ => Confirm();
        list.ItemSelected += _ => dialog.GetOkButton().Disabled = false;
        list.ItemActivated += _ => Confirm();
        dialog.Confirmed += Confirm;
        dialog.Canceled += dialog.QueueFree;
        RefreshResults("");
        TemplateDialogLayout.Show(dialog, new Vector2I(500, 430));
        search.GrabFocus();
    }
}
