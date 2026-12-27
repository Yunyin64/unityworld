using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI.Exploration;

/// <summary>地图与人物格共用的行为卡组。按持有实例复用控件，允许同名卡同时在手。</summary>
public partial class BehaviorCardGroup : Control
{
    /// <summary>在独立场景里指定单张行为卡的模板。</summary>
    [Export] public PackedScene CardScene { get; set; } = null!;

    /// <summary>按持有者和卡牌实例选牌。重排或重名都不会选中另一张牌。</summary>
    [Signal] public delegate void CardSelectedEventHandler(int npcId, int cardId);

    private readonly Dictionary<BehaviorCard, BehaviorCardView> views = new();
    private HBoxContainer row = null!;
    private ScrollContainer window = null!;
    private BehaviorCard? selection;
    internal (int Light, int Severe) SelectedHealWeeks { get; private set; }
    private float blend;
    private Vector2 mapOrigin;
    private Vector2 cellOrigin;

    /// <summary>空卡组不拦截鼠标，也不显示牌框。</summary>
    public override void _Ready()
    {
        row = GetNode<HBoxContainer>("%Row");
        window = GetNode<ScrollContainer>("%Window");
        Resized += Arrange;
        Hide();
    }

    internal void Bind(IReadOnlyList<BehaviorCard> cards, bool canAct, bool idle)
    {
        foreach (var removed in views.Keys.Where(card => !cards.Contains(card)).ToArray())
        {
            var view = views[removed];
            view.Chosen -= ForwardChoice;
            row.RemoveChild(view);
            view.QueueFree();
            views.Remove(removed);
            if (removed == selection) selection = null;
        }
        for (int i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            if (!views.TryGetValue(card, out var view))
            {
                view = CardScene.Instantiate<BehaviorCardView>();
                view.Chosen += ForwardChoice;
                views.Add(card, view);
                row.AddChild(view);
            }
            if (view.GetIndex() != i) row.MoveChild(view, i);
            view.Bind(card, canAct, idle, card == selection);
            if (view.Disabled && card == selection) selection = null;
        }
        Visible = cards.Count > 0;
        if (Visible) Arrange();
    }

    private void ForwardChoice(BehaviorCardView view) =>
        EmitSignal(SignalName.CardSelected, view.Card.OwnerId, view.Card.Id);

    internal bool Select(BehaviorCard card)
    {
        if (!views.TryGetValue(card, out var view) || view.Disabled) return false;
        // 选中后 HUD 会立刻刷新。保留玩家点击时看到的疗程，避免暗中换成另一档。
        SelectedHealWeeks = view.HealWeeks;
        selection = card;
        return true;
    }

    // 两端保持同一个横排和滚动位置，牌多时只在牌组范围内横向滚动。
    private void Arrange()
    {
        if (views.Count == 0 || Size.X <= 0f || Size.Y <= 0f) return;
        float width = Mathf.Clamp(Mathf.Min(Size.X * 0.12f, Size.Y * 0.17f), 128f, 182f);
        var cardSize = new Vector2(width, Mathf.Round(width * 1.36f));
        foreach (var view in views.Values)
            view.CustomMinimumSize = cardSize;
        float rowWidth = cardSize.X * views.Count + row.GetThemeConstant("separation") * (views.Count - 1);
        float limit = Size.X * 0.58f;
        window.Size = new Vector2(Mathf.Min(rowWidth, limit), cardSize.Y + (rowWidth > limit ? 22f : 0f));
        float margin = (Size.X - window.Size.X) / 2f;
        float bottom = margin < 330f ? 108f : 22f;
        mapOrigin = new Vector2(margin, Mathf.Max(0f, Size.Y - window.Size.Y - bottom));
        cellOrigin = new Vector2(Size.X * 0.67f, Size.Y * 0.52f) - window.Size * 0.5f;
        SetBlend(blend);
    }

    internal void SetBlend(float value)
    {
        blend = value;
        window.Position = mapOrigin.Lerp(cellOrigin, blend);
    }

    /// <summary>离开探索页后不再接收上一局的单卡事件。</summary>
    public override void _ExitTree()
    {
        Resized -= Arrange;
        foreach (var view in views.Values) view.Chosen -= ForwardChoice;
        views.Clear();
        selection = null;
    }
}
