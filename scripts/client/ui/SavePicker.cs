using Godot;
using System;
using UnityWorld.Game.Save;

namespace Xianxia.Client.UI;

/// <summary>首页的手动存档选择窗口。只有明确进入游戏时才交给首页切换世界。</summary>
public partial class SavePicker : Panel
{
    internal event Action<string>? LoadRequested;
    internal event Action? Closed;

    private Tree list = null!;
    private Label status = null!;
    private Button enter = null!;
    private Button delete = null!;
    private Button back = null!;
    private ConfirmationDialog confirm = null!;
    private SaveMgr.SlotInfo[] slots = [];
    private SaveMgr.SlotInfo? pendingDelete;
    private bool loading;

    private SaveMgr.SlotInfo? Selected => list.GetSelected() is { } row ? slots[row.GetIndex()] : null;

    /// <summary>绑定列表、键盘操作和删除确认，首页启动时不访问存档。</summary>
    public override void _Ready()
    {
        list = GetNode<Tree>("%Slots");
        status = GetNode<Label>("%Status");
        enter = GetNode<Button>("%LoadGame");
        delete = GetNode<Button>("%DeleteSlot");
        back = GetNode<Button>("%Back");
        confirm = GetNode<ConfirmationDialog>("%ConfirmDelete");
        confirm.GetLabel().AutowrapMode = TextServer.AutowrapMode.WordSmart;
        confirm.GetOkButton().ThemeTypeVariation = "DeleteAction";
        confirm.GetCancelButton().ThemeTypeVariation = "ActionReading";
        confirm.GetOkButton().CustomMinimumSize = confirm.GetCancelButton().CustomMinimumSize = new Vector2(128, 44);
        list.SetColumnTitle(0, "存档名称");
        list.SetColumnTitleAlignment(0, HorizontalAlignment.Left);
        list.SetColumnClipContent(0, true);
        list.SetColumnTitle(1, "保存时间");
        list.SetColumnExpand(1, false);
        // 时间列要容纳完整的年月日和时分秒，文字区之外给两侧的行装饰留空。
        int timeWidth = Mathf.CeilToInt(list.GetThemeFont("font")
            .GetStringSize("0000-00-00 00:00:00", fontSize: list.GetThemeFontSize("font_size")).X);
        list.SetColumnCustomMinimumWidth(1, timeWidth + list.GetThemeConstant("h_separation")
            + list.GetThemeConstant("inner_item_margin_left") + list.GetThemeConstant("inner_item_margin_right"));
        list.ItemSelected += UpdateSelection;
        list.NothingSelected += UpdateSelection;
        list.ItemActivated += EnterGame;
        enter.Pressed += EnterGame;
        back.Pressed += Close;
        delete.Pressed += AskDelete;
        confirm.Confirmed += DeleteSelected;
        confirm.Canceled += () => pendingDelete = null;
        Resized += FitPanel;
    }

    private void FitPanel()
    {
        var paper = GetNode<Control>("Paper");
        var available = UiPalette.FloatingArea(paper, new Rect2(Vector2.Zero, Size)).Size;
        float halfWidth = Mathf.Clamp(available.X / 2, 0, 390);
        float halfHeight = Mathf.Clamp(available.Y / 2, 0, 280);
        paper.OffsetLeft = -halfWidth;
        paper.OffsetRight = halfWidth;
        paper.OffsetTop = -halfHeight;
        paper.OffsetBottom = halfHeight;
    }

    internal void Open()
    {
        Show();
        FitPanel();
        RefreshList();
    }

    private void RefreshList(int? preferredIndex = null)
    {
        list.Clear();
        slots = [];
        string? error = null;
        try
        {
            slots = SaveMgr.ListSlotInfo(GameBootstrap.SaveDirectory);
        }
        catch (Exception exception)
        {
            error = $"无法查看存档：{exception.Message}";
            GD.PushError(exception.ToString());
        }

        GetNode<Label>("%Count").Text = $"共 {slots.Length} 份";
        GetNode<Control>("%Empty").Visible = slots.Length == 0 && error == null;
        list.Visible = slots.Length > 0;
        if (slots.Length == 0)
        {
            enter.Disabled = delete.Disabled = true;
            Message(error ?? "", error != null);
            back.GrabFocus();
            return;
        }

        var root = list.CreateItem();
        foreach (var slot in slots)
        {
            var row = list.CreateItem(root);
            row.CustomMinimumHeight = 48;
            row.SetText(0, slot.Name);
            row.SetTextOverrunBehavior(0, TextServer.OverrunBehavior.TrimEllipsis);
            row.SetTooltipText(0, slot.Name);
            row.SetText(1, slot.LastWriteUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
            row.SetTextAlignment(1, HorizontalAlignment.Center);
        }
        int index = preferredIndex ?? 0;
        var selected = root.GetChild(Math.Clamp(index, 0, slots.Length - 1));
        selected.Select(0);
        list.ScrollToItem(selected);
        list.GrabFocus();
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var slot = Selected;
        enter.Disabled = delete.Disabled = loading || slot == null;
        Message(slot == null ? "" : $"双击存档或按回车键进入游戏。    {slot.ByteCount / 1048576.0:0.##} MiB");
    }

    private void EnterGame()
    {
        if (!IsVisibleInTree() || loading || pendingDelete != null || Selected is not { } slot) return;
        loading = true;
        enter.Disabled = delete.Disabled = true;
        try
        {
            LoadRequested?.Invoke(slot.Name);
            // 切场景成功时首页已退出节点树。宿主未接收本次请求时仍允许选择和返回。
            if (IsInsideTree())
            {
                loading = false;
                UpdateSelection();
            }
        }
        catch (Exception error)
        {
            loading = false;
            UpdateSelection();
            Message($"读取「{slot.Name}」失败：{error.Message}", true);
            GD.PushError(error.ToString());
        }
    }

    private void AskDelete()
    {
        if (!IsVisibleInTree() || loading || pendingDelete != null || Selected is not { } slot) return;
        // 确认只对应弹窗中显示的这一份文件，不能在回调时再从当前行取档名。
        pendingDelete = slot;
        confirm.DialogText = $"确定删除「{slot.Name}」？\n保存时间  {slot.LastWriteUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}\n\n删除后无法恢复。";
        confirm.PopupCentered(new Vector2I(480, 220));
        confirm.GetCancelButton().GrabFocus();
    }

    private void DeleteSelected()
    {
        if (!IsVisibleInTree() || loading || pendingDelete is not { } slot) return;
        pendingDelete = null;
        try
        {
            SaveMgr.DeleteSlot(GameBootstrap.SaveDirectory, slot);
        }
        catch (Exception error)
        {
            RefreshList();
            Message($"删除失败：{error.Message}", true);
            GD.PushError(error.ToString());
            return;
        }
        RefreshList(Array.IndexOf(slots, slot));
    }

    private void Message(string text, bool error = false)
    {
        status.ThemeTypeVariation = error ? "InverseErrorReading" : "InverseSecondaryReading";
        status.Text = status.TooltipText = text;
        status.Visible = text.Length > 0;
    }

    private void Close()
    {
        if (!IsVisibleInTree() || loading || pendingDelete != null) return;
        Hide();
        Closed?.Invoke();
    }

    /// <summary>确认框自己处理 Esc，选择窗口只响应未被占用的返回操作。</summary>
    public override void _UnhandledInput(InputEvent input)
    {
        if (!IsVisibleInTree() || confirm.Visible || !input.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        Close();
    }
}
