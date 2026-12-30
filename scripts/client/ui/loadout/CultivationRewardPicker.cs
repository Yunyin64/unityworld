using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;

namespace Xianxia.Client.UI;

/// <summary>覆盖背包与固定详情，按节点解锁时的顺序展示所有候选。</summary>
public partial class CultivationRewardPicker : CanvasLayer
{
    /// <summary>选牌沿用普通卡片详情的场景和美术资源。</summary>
    [Export] public PackedScene ChoiceCard { get; set; } = null!;
    private Control modal = null!;
    private ScrollContainer scroll = null!;
    private HBoxContainer choices = null!;
    private readonly List<CardTip> cards = [];
    private StyleBox normal = null!;
    private StyleBox highlighted = null!;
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
        scroll = GetNode<ScrollContainer>("%ChoiceScroll");
        choices = GetNode<HBoxContainer>("%Choices");
        modal.Resized += FitCards;
    }

    private void SetCardCount(int count)
    {
        while (cards.Count > count)
        {
            var last = cards[^1];
            cards.RemoveAt(cards.Count - 1);
            choices.RemoveChild(last);
            last.QueueFree();
        }
        while (cards.Count < count)
        {
            int index = cards.Count;
            var card = ChoiceCard.Instantiate<CardTip>();
            cards.Add(card);
            choices.AddChild(card);
            if (index == 0)
            {
                // 候选卡嵌在可横滚的列表里，使用不向外扩展的常态底板。
                normal = GameBootstrap.Assets.UiStyle("tip_dark");
                highlighted = card.GetThemeStylebox("panel", "CardDetails");
            }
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
                CardChosen?.Invoke(current.GongFaId, current.NodeIndex, current.CardIds[index]);
            };
        }
    }

    /// <summary>使用领域层锁定的候选顺序打开浮层。</summary>
    internal void OpenChoices(int gongFaId, int nodeIndex, IReadOnlyList<string> ids, ObserverArtCatalog art)
    {
        if (Visible || ids.Count == 0) return;
        SetCardCount(ids.Count);
        for (int i = 0; i < cards.Count; i++)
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
        FitCards();
        scroll.ScrollHorizontal = 0;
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
        cards[index].AddThemeStyleboxOverride("panel", highlighted);
        feedback = CreateTween();
        feedback.TweenInterval(0.20);
        for (int i = 0; i < cards.Count; i++)
        {
            if (i == index) continue;
            cards[i].AddThemeStyleboxOverride("panel", normal);
            feedback.Parallel().TweenProperty(cards[i], "modulate:a", 0.12f, 0.20);
        }
        feedback.TweenCallback(Callable.From(Dismiss));
    }

    private void FitCards()
    {
        if (cards.Count == 0) return;
        float available = Math.Max(1, modal.Size.X - 48);
        float gaps = (cards.Count - 1) * choices.GetThemeConstant("separation");
        var size = new Vector2(Mathf.Clamp((available - gaps) / cards.Count, 240, 334),
            Mathf.Clamp(modal.Size.Y - 80, 220, 340));
        foreach (var card in cards) card.CustomMinimumSize = size;
        // 屏幕放不下时保留卡面可读宽度，允许横向滚动到末张。
        scroll.CustomMinimumSize = new Vector2(Math.Min(available, size.X * cards.Count + gaps), size.Y + 20);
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
