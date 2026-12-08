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
        var hint = FlowText(mount, "", 15);
        void RefreshLayoutHint()
        {
            try
            {
                var layout = TemplateCardStore.BuildCultivationLayout(card, cultivation, catalog, original);
                var first = BackpackCoordinates.ToPosition(new BackpackCell(
                    layout.MainCardCells.Min(cell => cell.X), layout.MainCardCells.Min(cell => cell.Y)));
                hint.Text = $"一级背包 {layout.Width}×{layout.Height} · 主功法从第 {first.X} 列、第 {first.Y} 行起占 {layout.MainCardCells.Count} 格";
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.IO.InvalidDataException)
            {
                hint.Text = exception.Message;
            }
        }
        width.ValueChanged += _ => RefreshLayoutHint();
        height.ValueChanged += _ => RefreshLayoutHint();
        RefreshLayoutHint();
        BuildCultivationRewards(mount, catalog, cultivation, changed);

        SpinBox NumberField(string label, double min, double max, double step, double value, Action<double> assign)
        {
            var input = new SpinBox { MinValue = min, MaxValue = max, Step = step, Value = value };
            CardAuthoringFields.Row(fields, label, input).CustomMinimumSize = new(196, 0);
            input.ValueChanged += newValue => { assign(newValue); changed(); };
            return input;
        }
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

                string reward = cardReward && !string.IsNullOrEmpty(point.RefId) && catalog.GetCard(point.RefId) is { } definition
                    ? DefinitionName(definition) : "缺失 · " + point.RefId;
                var choose = FlowButton(row, cardReward ? reward : $"{point.Type} · {point.RefId}", () =>
                    ShowCultivationRewardPicker(mount, catalog, point.RefId, id =>
                    {
                        point.RefId = id;
                        changed();
                        RefreshRewards();
                    }), height: 32);
                choose.Name = "RewardCard";
                choose.TooltipText = cardReward ? $"更换奖励卡牌 [{point.RefId}]" : point.RefId;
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
