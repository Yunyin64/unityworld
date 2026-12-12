using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI;

/// <summary>覆盖背包与固定详情，呈现一次功法节点的两张候选。</summary>
public partial class CultivationRewardPicker : CanvasLayer
{
    private Control modal = null!;
    private CardTip[] cards = [];
    private StyleBox normal = null!;
    private StyleBoxFlat highlighted = null!;
    private Control? previousFocus;
    private Control? pressedTarget;
    private (int GongFaId, int NodeIndex, string[] CardIds)? offer;
    private Tween? feedback;

    /// <summary>传回功法实例、节点序号和点中的卡牌定义。</summary>
    internal event Action<int, int, string>? CardChosen;

    public override void _Ready()
    {
        modal = GetNode<Control>("%Modal");
        modal.GuiInput += input =>
        {
            if (input is InputEventKey { Keycode: not Key.Escape }) modal.AcceptEvent();
        };
        var backdrop = GetNode<ColorRect>("%Backdrop");
        backdrop.GuiInput += input =>
        {
            if (ClickReleased(backdrop, input)) Dismiss();
        };
        cards = GetNode<HBoxContainer>("%Choices").GetChildren().OfType<CardTip>().ToArray();
        normal = cards[0].GetThemeStylebox("panel");
        highlighted = (StyleBoxFlat)normal.Duplicate();
        highlighted.BorderColor = new Color("#bb8733");
        highlighted.BgColor = new Color("#fff2cf");
        highlighted.ShadowColor = new Color("#493315");
        highlighted.ShadowSize = 9;
        foreach (var card in cards)
        {
            card.MouseFilter = Control.MouseFilterEnum.Stop;
            card.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            card.GetNode<Control>("%ImageSlot").CustomMinimumSize = new Vector2(64, 64);
            var body = card.GetNode<ScrollContainer>("%BodyScroll");
            body.VerticalScrollMode = ScrollContainer.ScrollMode.Auto;
            body.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            body.MouseFilter = Control.MouseFilterEnum.Pass;
            card.MouseEntered += () => Highlight(card, true);
            card.MouseExited += () => Highlight(card, false);
            card.GuiInput += input =>
            {
                if (!ClickReleased(card, input) || feedback != null || offer is not { } current) return;
                CardChosen?.Invoke(current.GongFaId, current.NodeIndex, current.CardIds[Array.IndexOf(cards, card)]);
            };
        }
        modal.Resized += FitCards;
        FitCards();
    }

    /// <summary>使用领域层锁定的候选顺序打开浮层。</summary>
    internal void OpenChoices(int gongFaId, int nodeIndex, IReadOnlyList<string> ids, ObserverArtCatalog art)
    {
        if (Visible) return;
        for (int i = 0; i < cards.Length; i++)
        {
            string id = ids[i];
            var definition = CardDefineMgr.Instance?.Get(id) ?? throw new InvalidOperationException($"候选卡牌 {id} 已不可用。");
            var method = CultivationDefineMgr.Instance?.Get(id);
            cards[i].Bind(CardTipData.Definition(definition, art.Card(id), art, definition.GetShape(), method,
                PlayerLoadoutAttributes.RewardName));
            cards[i].GetNode<ScrollContainer>("%BodyScroll").ScrollVertical = 0;
            cards[i].AddThemeStyleboxOverride("panel", normal);
            cards[i].Modulate = Colors.White;
        }
        offer = (gongFaId, nodeIndex, ids.ToArray());
        previousFocus = GetViewport().GuiGetFocusOwner();
        Show();
        modal.GrabFocus();
    }

    /// <summary>关闭选牌并恢复焦点，功法的候选继续保留在领域数据中。</summary>
    internal void Dismiss()
    {
        feedback?.Kill();
        feedback = null;
        offer = null;
        pressedTarget = null;
        Hide();
        if (IsInstanceValid(previousFocus) && previousFocus!.IsVisibleInTree()) previousFocus.GrabFocus();
        previousFocus = null;
    }

    /// <summary>短暂保留已领取卡的高亮，并在遮罩内消化快速连点。</summary>
    internal void ConfirmChoice(string cardId)
    {
        if (offer is not { } current || feedback != null) return;
        int index = Array.IndexOf(current.CardIds, cardId);
        if (index < 0) return;
        var selected = cards[index];
        var other = cards[1 - index];
        selected.AddThemeStyleboxOverride("panel", highlighted);
        other.AddThemeStyleboxOverride("panel", normal);
        feedback = CreateTween();
        feedback.TweenProperty(other, "modulate:a", 0.12f, 0.20);
        feedback.TweenCallback(Callable.From(Dismiss));
    }

    private void FitCards()
    {
        var size = new Vector2(Mathf.Clamp((modal.Size.X - 64) / 2, 220, 334),
            Mathf.Clamp(modal.Size.Y - 64, 220, 340));
        foreach (var card in cards) card.CustomMinimumSize = size;
    }

    private void Highlight(CardTip card, bool hovered)
    {
        if (Visible && feedback == null) card.AddThemeStyleboxOverride("panel", hovered ? highlighted : normal);
    }

    private bool ClickReleased(Control target, InputEvent input)
    {
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } click) return false;
        target.AcceptEvent();
        if (click.Pressed)
        {
            pressedTarget = target;
            return false;
        }
        bool clicked = pressedTarget == target && new Rect2(Vector2.Zero, target.Size).HasPoint(click.Position);
        pressedTarget = null;
        return clicked;
    }
}
