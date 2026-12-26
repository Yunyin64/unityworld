using Godot;
using System;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>战前只读双方的正式摆位。打开紫府不更换对手，也不触发战斗入场。</summary>
public partial class CombatPreparation : Control
{
    private readonly ObserverArtCatalog art = new();
    private Button prepare = null!, start = null!;
    private Label message = null!;
    internal event Action? PrepareRequested;
    internal event Action? StartRequested;
    internal event Action? InvalidLoadoutClosed;

    /// <summary>共用紫府的格盘和卡牌详情，双方都不能在这里直接拖牌。</summary>
    public override void _Ready()
    {
        prepare = GetNode<Button>("Body/Actions/PrepareButton");
        start = GetNode<Button>("Body/Actions/StartButton");
        message = GetNode<Label>("Body/Message");
        prepare.Pressed += () => PrepareRequested?.Invoke();
        start.Pressed += () => StartRequested?.Invoke();
    }

    internal void Open(Npc actor, Npc opponent)
    {
        ShowSide(GetNode<Control>("Body/Sides/Opponent"), opponent);
        RefreshPlayer(actor);
    }

    internal void RefreshPlayer(Npc actor)
    {
        ShowSide(GetNode<Control>("Body/Sides/Player"), actor);
        var validation = actor.ValidateBackpackLayout();
        start.Disabled = !validation.Success;
        string issue = actor.GetMainGongFa() == null ? "请在整备中将功法放入丹田并保存。" : string.Join("、", validation.Issues);
        ShowMessage(validation.Success ? "" : issue + "　Esc 返回");
        Show();
        (start.Disabled ? prepare : start).GrabFocus();
    }

    internal void ShowMessage(string text)
    {
        message.Text = message.TooltipText = text;
        message.Visible = text.Length > 0;
    }

    private void ShowSide(Control side, Npc actor)
    {
        var layout = actor.GetBackpackSnapshot();
        var cards = actor.GetStageCardSnapshot();
        var view = PlayerLoadoutView.Read(actor, cards, layout, [], null, null);
        var board = side.GetNode<BackpackView>("Board");
        var field = view.BoardField();
        var pieces = view.BoardPieces(actor.Id,
            card => view.Describe(card, layout, cards.MainGongFaLevel, art, editable: false));
        var cells = field.Concat(pieces.SelectMany(piece => piece.Cells)).ToArray();
        board.Configure(art, () => cells.Length == 0 || Math.Min(board.Size.X, board.Size.Y) <= 20
            ? new BackpackHexGrid(Vector2.Zero, 1)
            : BackpackHexGrid.FitCells(new Rect2(Vector2.Zero, board.Size).Grow(-10), cells, 136, view.MainOrigin.Y));
        board.ResetBoard();
        board.Present(field, pieces);
        board.GetNode<Label>("Empty").Visible = cards.MainGongFaCardId == null;

        var title = side.GetNode<Label>("Name");
        string realm = actor.PracticeData.CurrentRealm?.DisplayName ?? "";
        title.Text = title.TooltipText = realm.Length > 0 ? $"{actor.GetName()}　·　{realm}" : actor.GetName();
        var book = actor.GetMainGongFa();
        var method = side.GetNode<Label>("Method");
        method.Text = method.TooltipText = book == null ? "未装配主功法" :
            $"{CultivationDefineMgr.Instance.Get(book.DefineId).DisplayName}　·　{view.Scan!.Summary}";
        side.GetNode<Label>("Resources").Text =
            $"HP  {actor.GetHpMax()}　　 MP  {actor.GetMpMax()}　　 SP  {view.UsedSp} / {view.SpMax}　　 补灵  {actor.GetBaseManaDraw()}";
        var stats = side.GetNode<Label>("Attributes");
        stats.Text = $"气血 {actor.GetQiXue()}　体魄 {actor.GetTiPo()}　气感 {actor.GetQiGan()}　灵机 {actor.GetLingJi()}\n" +
            $"神识 {actor.GetShenShi()}　悟性 {actor.GetWuXing()}　机缘 {actor.GetJiYuan()}　魅力 {actor.GetMeiLi()}";
        stats.TooltipText = string.Join("、", TraitMgr.Instance!.GetDefinitions(nameof(Npc), actor.Id).Select(t => t.DisplayName));
        var affinity = actor.GetAffinity();
        side.GetNode<Label>("Affinity").Text =
            $"金 {affinity.Jin}　木 {affinity.Mu}　水 {affinity.Shui}　火 {affinity.Huo}　土 {affinity.Tu}";
    }

    /// <summary>无法开战时允许回到来源页，避免空丹田或无法安置的伤势让玩家困在准备页。</summary>
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!IsVisibleInTree() || input is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        GetViewport().SetInputAsHandled();
        if (start.Disabled) InvalidLoadoutClosed?.Invoke();
    }
}
