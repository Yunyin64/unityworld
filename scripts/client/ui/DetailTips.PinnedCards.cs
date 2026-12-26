using System;
using System.Collections.Generic;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

public partial class DetailTips
{
    private readonly Dictionary<(Control Owner, string Key), PinnedCard> pinnedCards = new();

    // 实时背包每次提交都可能刷新卡面，已经关掉的详情不再构造展示数据。
    internal static bool IsPinned(Control owner, string key) => GetLayer(owner)?.pinnedCards.ContainsKey((owner, key)) == true;

    /// <summary>固定一张实例详情，重复打开时将原窗口置前。</summary>
    public static void PinCard(Control owner, string key, string title, string description, Texture2D? art = null,
        Action? togglePractice = null, bool practicing = false)
        => PinCard(owner, key, new CardTipData(title, description, art), togglePractice, practicing);

    internal static void PinCard(Control owner, string key, CardTipData card,
        Action? togglePractice = null, bool practicing = false,
        GongFa? rewardMethod = null, Action<int, int[]>? onRewardNode = null)
    {
        if (!owner.IsVisibleInTree() || owner.GetViewport().GuiIsDragging()) return;
        var layer = GetLayer(owner, true)!;
        if (!layer.pinnedCards.TryGetValue((owner, key), out var pin))
        {
            pin = new PinnedCard(Card.Instantiate<CardTip>(), layer.GetViewport().GetMousePosition());
            layer.AddChild(pin.Panel);
            layer.pinnedCards.Add((owner, key), pin);
            pin.CloseButton.Pressed += () => layer.ClosePin(owner, key);
            pin.Panel.GuiInput += input => layer.RaiseOnPress(pin, input);
            pin.Header.GuiInput += input => layer.MovePin(pin, input);
        }
        pin.Panel.Bind(card);
        pin.UpdatePractice(togglePractice, practicing);
        pin.UpdateRewards(rewardMethod, onRewardNode);
        if (layer._source != null && layer._key == key &&
            (layer._source == owner || owner.IsAncestorOf(layer._source)))
            layer.Clear();
        layer.RaisePin(pin);
        layer.SetProcess(true);
        layer.LayoutPin(pin);
    }

    /// <summary>刷新已经固定的卡详情，保留窗口位置。</summary>
    public static void UpdatePinnedCard(Control owner, string key, string title, string description, Texture2D? art = null,
        Action? togglePractice = null, bool practicing = false)
        => UpdatePinnedCard(owner, key, new CardTipData(title, description, art), togglePractice, practicing);

    internal static void UpdatePinnedCard(Control owner, string key, CardTipData card,
        Action? togglePractice = null, bool practicing = false,
        GongFa? rewardMethod = null, Action<int, int[]>? onRewardNode = null)
    {
        var layer = GetLayer(owner);
        if (layer != null && layer.pinnedCards.TryGetValue((owner, key), out var pin))
        {
            pin.Panel.Bind(card);
            pin.UpdatePractice(togglePractice, practicing);
            pin.UpdateRewards(rewardMethod, onRewardNode);
        }
    }

    /// <summary>回收一个已失效或不再需要的实例详情。</summary>
    public static void ClosePinnedCard(Control owner, string key) => GetLayer(owner)?.ClosePin(owner, key);

    /// <summary>关闭属于该宿主的全部固定卡详情。</summary>
    public static void ClearPinnedCards(Control owner)
    {
        var layer = GetLayer(owner);
        if (layer == null) return;
        var keys = new List<string>();
        foreach (var entry in layer.pinnedCards.Keys)
            if (entry.Owner == owner) keys.Add(entry.Key);
        foreach (var key in keys) layer.ClosePin(owner, key);
    }

    private bool HasPinnedCard(Control source, string key)
    {
        foreach (var entry in pinnedCards.Keys)
            if (entry.Key == key && IsInstanceValid(entry.Owner) &&
                (entry.Owner == source || entry.Owner.IsAncestorOf(source)))
                return true;
        return false;
    }

    private void ProcessPinnedCards()
    {
        List<(Control Owner, string Key)>? expired = null;
        foreach (var (entry, pin) in pinnedCards)
        {
            if (!IsInstanceValid(entry.Owner) || !entry.Owner.IsVisibleInTree() || entry.Owner.IsQueuedForDeletion())
                (expired ??= new()).Add(entry);
            else
                LayoutPin(pin);
        }
        if (expired != null)
            foreach (var (owner, key) in expired) ClosePin(owner, key);
    }

    private void ClosePin(Control owner, string key)
    {
        if (!pinnedCards.Remove((owner, key), out var pin)) return;
        pin.UpdateRewards(null, null);
        pin.Panel.Hide();
        pin.Panel.QueueFree();
        SetProcess(_panel != null || pinnedCards.Count != 0);
    }

    private void RaiseOnPress(PinnedCard pin, InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            RaisePin(pin);
    }

    private void RaisePin(PinnedCard pin)
    {
        MoveChild(pin.Panel, GetChildCount() - 1);
        // 临时浮层保持在比较窗上方，同时让指针能穿透。
        if (_panel != null) MoveChild(_panel, GetChildCount() - 1);
    }

    private void MovePin(PinnedCard pin, InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            pin.Dragging = button.Pressed;
            if (button.Pressed)
            {
                RaisePin(pin);
                pin.InitialMouse = button.GlobalPosition - pin.Panel.Position;
                Clear();
            }
            pin.Header.AcceptEvent();
        }
        else if (input is InputEventMouseMotion motion && pin.Dragging)
        {
            pin.Panel.Position = motion.GlobalPosition - pin.InitialMouse;
            LayoutPin(pin);
            pin.Header.AcceptEvent();
        }
    }

    private void LayoutPin(PinnedCard pin)
    {
        var area = GetViewport().GetVisibleRect().Grow(-6);
        if (!area.HasArea()) return;
        var minimum = pin.Panel.GetCombinedMinimumSize();
        float width = Mathf.Min(pin.DesignWidth, area.Size.X);
        // 说明区保留滚动能力，窄屏缩放优先保证窗头和关闭按钮可见。
        float chromeHeight = minimum.Y - pin.BodyScroll.GetCombinedMinimumSize().Y;
        float bodyHeight = pin.Body.GetCombinedMinimumSize().Y;
        float scrollHeight = Mathf.Min(bodyHeight, Mathf.Max(1, area.Size.Y - chromeHeight));
        pin.BodyScroll.CustomMinimumSize = new Vector2(0, scrollHeight);
        pin.Panel.Size = new Vector2(width, chromeHeight + scrollHeight);
        float scale = Mathf.Min(1, Mathf.Min(area.Size.X / Mathf.Max(1, pin.Panel.Size.X),
            area.Size.Y / Mathf.Max(1, pin.Panel.Size.Y)));
        pin.Panel.Scale = Vector2.One * scale;
        var extent = pin.Panel.Size * scale;
        var limit = (area.End - extent).Max(area.Position);
        if (!pin.Positioned && Engine.GetProcessFrames() >= pin.MeasureAfter)
        {
            pin.Panel.Position = FindPinPosition(pin, area, extent);
            pin.Positioned = true;
            pin.Panel.Show();
            pin.Panel.Modulate = pin.SceneTint;
        }
        pin.Panel.Position = pin.Panel.Position.Clamp(area.Position, limit).Round();
    }

    private Vector2 FindPinPosition(PinnedCard pin, Rect2 area, Vector2 size)
    {
        var mouse = pin.OpenAt;
        var candidatePositions = new List<Vector2>
        {
            mouse + new Vector2(16, 16),
            mouse + new Vector2(-size.X - 12, 16),
            mouse + new Vector2(16, -size.Y - 12),
            mouse - size - new Vector2(12, 12)
        };
        foreach (var other in pinnedCards.Values)
        {
            if (other == pin || !other.Positioned) continue;
            var rect = other.Panel.GetGlobalRect();
            candidatePositions.Add(new Vector2(rect.End.X + 8, rect.Position.Y));
            candidatePositions.Add(new Vector2(rect.Position.X - size.X - 8, rect.Position.Y));
            candidatePositions.Add(new Vector2(rect.Position.X, rect.End.Y + 8));
        }
        var limit = (area.End - size).Max(area.Position);
        Vector2 best = area.Position;
        float bestCost = float.MaxValue;
        foreach (var candidate in candidatePositions)
        {
            var position = candidate.Clamp(area.Position, limit);
            var rect = new Rect2(position, size);
            float cost = position.DistanceTo(mouse) * 0.05f;
            if (rect.HasPoint(mouse)) cost += size.X * size.Y;
            foreach (var other in pinnedCards.Values)
            {
                if (other == pin || !other.Positioned) continue;
                var overlap = rect.Intersection(other.Panel.GetGlobalRect());
                cost += overlap.Size.X * overlap.Size.Y;
            }
            if (cost >= bestCost) continue;
            best = position;
            bestCost = cost;
        }
        return best;
    }

    private sealed class PinnedCard
    {
        public readonly CardTip Panel;
        public readonly Control Header;
        public readonly Button CloseButton;
        public readonly Control Body;
        public readonly ScrollContainer BodyScroll;
        public readonly float DesignWidth;
        public readonly ulong MeasureAfter;
        public readonly Color SceneTint;
        public readonly Vector2 OpenAt;
        public bool Dragging;
        public bool Positioned;
        public Vector2 InitialMouse;
        private readonly CheckButton practice;
        private readonly CultivationRewardMilestones rewardMilestones;
        private Action? togglePractice;
        private Action<int, int[]>? rewardNodePressed;

        public PinnedCard(CardTip panel, Vector2 openAt)
        {
            Panel = panel;
            OpenAt = openAt;
            SceneTint = panel.Modulate;
            // 先参与 Godot 的排版测量，再显示在计算好的位置。
            panel.Modulate = new Color(SceneTint, 0);
            DesignWidth = Mathf.Max(panel.Size.X, panel.CustomMinimumSize.X);
            MeasureAfter = Engine.GetProcessFrames() + 2;
            panel.MouseFilter = Control.MouseFilterEnum.Stop;
            panel.MouseForcePassScrollEvents = false;
            Body = panel.GetNode<Control>("%Body");
            practice = panel.GetNode<CheckButton>("%Practice");
            practice.Pressed += () => togglePractice?.Invoke();
            rewardMilestones = panel.GetNode<CultivationRewardMilestones>("%RewardMilestones");
            rewardMilestones.RewardNodePressed += (id, entries) => rewardNodePressed?.Invoke(id, entries);
            Header = panel.GetNode<Control>("%Header");
            Header.MouseFilter = Control.MouseFilterEnum.Stop;
            Header.MouseDefaultCursorShape = Control.CursorShape.Move;
            CloseButton = new Button
            {
                Text = "×",
                TooltipText = "关闭卡牌详情",
                CustomMinimumSize = new Vector2(28, 28),
                SizeFlagsVertical = Control.SizeFlags.ShrinkBegin
            };
            Header.AddChild(CloseButton);
            BodyScroll = panel.GetNode<ScrollContainer>("%BodyScroll");
            BodyScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Auto;
            BodyScroll.MouseFilter = Control.MouseFilterEnum.Stop;
            BodyScroll.MouseForcePassScrollEvents = false;
        }

        /// <summary>绑定当前详情的修炼开关与选中状态。</summary>
        public void UpdatePractice(Action? action, bool practicing)
        {
            togglePractice = action;
            practice.Visible = action != null;
            practice.SetPressedNoSignal(practicing);
        }

        /// <summary>替换当前固定详情的功法奖励与点击回调。</summary>
        public void UpdateRewards(GongFa? method, Action<int, int[]>? action)
        {
            rewardNodePressed = method == null ? null : action;
            rewardMilestones.Bind(method, method == null ? null : CultivationDefineMgr.Instance?.Get(method.DefineId),
                rewardNodePressed != null);
        }
    }
}
