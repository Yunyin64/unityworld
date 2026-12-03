using System;
using System.Collections.Generic;
using Godot;

namespace Xianxia.Client.UI;

public partial class DetailTips
{
    private readonly Dictionary<(Control Owner, string Key), PinnedCard> pinnedCards = new();

    /// <summary>固定一张实例详情，重复打开时将原窗口置前。</summary>
    public static void PinCard(Control owner, string key, string title, string description, Texture2D? art = null,
        Action? togglePractice = null, bool practicing = false)
    {
        if (!owner.IsVisibleInTree() || owner.GetViewport().GuiIsDragging()) return;
        var layer = GetLayer(owner, true)!;
        if (!layer.pinnedCards.TryGetValue((owner, key), out var pin))
        {
            pin = new PinnedCard(Card.Instantiate<Control>(), layer.GetViewport().GetMousePosition());
            layer.AddChild(pin.Panel);
            layer.pinnedCards.Add((owner, key), pin);
            pin.CloseButton.Pressed += () => layer.ClosePin(owner, key);
            pin.Panel.GuiInput += input => layer.RaiseOnPress(pin, input);
            pin.Header.GuiInput += input => layer.MovePin(pin, input);
        }
        pin.UpdateContent(title, description, art);
        pin.UpdatePractice(togglePractice, practicing);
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
    {
        var layer = GetLayer(owner);
        if (layer != null && layer.pinnedCards.TryGetValue((owner, key), out var pin))
        {
            pin.UpdateContent(title, description, art);
            pin.UpdatePractice(togglePractice, practicing);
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
        float descriptionHeight = pin.Body.Visible ? pin.Body.GetCombinedMinimumSize().Y : 0;
        float scrollHeight = Mathf.Min(descriptionHeight, Mathf.Max(1, area.Size.Y - chromeHeight));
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
        public readonly Control Panel;
        public readonly Control Header;
        public readonly Button CloseButton;
        public readonly Label Body;
        public readonly ScrollContainer BodyScroll;
        public readonly float DesignWidth;
        public readonly ulong MeasureAfter;
        public readonly Color SceneTint;
        public readonly Vector2 OpenAt;
        public bool Dragging;
        public bool Positioned;
        public Vector2 InitialMouse;
        private readonly Label title;
        private readonly TextureRect image;
        private readonly CheckButton practice;
        private Action? togglePractice;

        public PinnedCard(Control panel, Vector2 openAt)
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
            title = panel.GetNode<Label>("%Title");
            Body = panel.GetNode<Label>("%Description");
            image = panel.GetNode<TextureRect>("%Image");
            practice = panel.GetNode<CheckButton>("%Practice");
            practice.Pressed += () => togglePractice?.Invoke();
            Header = title.GetParent<Control>();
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
            BodyScroll = new ScrollContainer
            {
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
                MouseForcePassScrollEvents = false,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            var content = Body.GetParent();
            content.AddChild(BodyScroll);
            Body.Owner = null;
            Body.Reparent(BodyScroll, false);
            content.MoveChild(BodyScroll, practice.GetIndex());
            Body.Owner = panel;
            Body.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }

        public void UpdateContent(string name, string description, Texture2D? art)
        {
            if (title.Text == name && Body.Text == description && image.Texture == art) return;
            SetCardContent(title, Body, image, name, description, art);
            BodyScroll.Visible = description.Length != 0;
        }

        /// <summary>绑定当前详情的修炼开关与选中状态。</summary>
        public void UpdatePractice(Action? action, bool practicing)
        {
            togglePractice = action;
            practice.Visible = action != null;
            practice.SetPressedNoSignal(practicing);
        }
    }
}
