using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>在功法进度条下绘制节点，并将点击回传到对应的功法实例。</summary>
public partial class CultivationRewardMilestones : Control
{
    private const float RowHeight = 40;
    private const float CenterY = 13;
    private int hovered = -1;
    private const float MarkWidth = 34;
    private static readonly Color Jade = new("#3d685d");
    private static readonly Color Gold = new("#926740");
    private static readonly Color Ink = new("#263d38");
    private static readonly Color Lit = new("#ffcb5b");
    private readonly List<(int Index, Vector2 Center)> marks = new();
    private readonly HashSet<int> pending = new();
    private CultivationPointDefine[] points = [];
    private GongFaRewardData? rewards;
    private int? gongFaId;
    private int currentPoint, maxPoint;
    private bool canClaim;
    internal bool HasPending => canClaim && pending.Count > 0;
    private float pulse;

    /// <summary>待领节点的功法实例 ID 和定义内原序号。</summary>
    internal event Action<int, int>? RewardNodePressed;

    public override void _Ready()
    {
        Resized += LayoutMarks;
        VisibilityChanged += UpdateAnimation;
        MouseExited += () => SetHoveredMark(-1);
        MouseFilter = MouseFilterEnum.Pass;
        UpdateAnimation();
    }

    /// <summary>刷新进度和奖励快照。绘制与输入共享同一份节点位置。</summary>
    internal void Bind(GongFa? method, CultivationDefine? definition, bool allowClaim)
    {
        gongFaId = method?.Id;
        currentPoint = method?.CurrentPoint ?? 0;
        maxPoint = Math.Max(1, definition?.MaxPoint ?? 1);
        points = definition?.Points ?? [];
        rewards = method?.GetRewards();
        pending.Clear();
        if (rewards != null)
            foreach (int index in rewards.Nodes)
                if (rewards.GetSelected(index) == null && rewards.GetCandidates(index).Count > 0)
                    pending.Add(index);
        canClaim = allowClaim;
        Visible = points.Length > 0;
        UpdateAnimation();
        LayoutMarks();
    }

    private void UpdateAnimation() => SetProcess(IsVisibleInTree() && HasPending);

    private void LayoutMarks()
    {
        marks.Clear();
        var rowEnds = new List<float>();
        // 首尾节点也要完整容纳数字，点击数字和菱形命中同一个节点。
        float inset = Math.Min(MarkWidth / 2, Size.X / 2);
        foreach (int index in Enumerable.Range(0, points.Length).OrderBy(i => points[i].Threshold))
        {
            float x = Mathf.Clamp(points[index].Threshold / (float)maxPoint * Size.X, inset, Size.X - inset);
            // 阈值相同或相邻时向下错开，让每个节点都有独立的命中区。
            int row = rowEnds.FindIndex(end => x - end >= MarkWidth);
            if (row == -1)
            {
                row = rowEnds.Count;
                rowEnds.Add(x);
            }
            else rowEnds[row] = x;
            marks.Add((index, new Vector2(x, row * RowHeight + CenterY)));
        }
        CustomMinimumSize = new Vector2(0, Math.Max(1, rowEnds.Count) * RowHeight);
        SetHoveredMark(GetViewport()?.GuiGetHoveredControl() == this ? HitMark(GetLocalMousePosition()) : -1);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        pulse = (pulse + (float)delta * 3.5f) % Mathf.Tau;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        float glow = (1 + Mathf.Sin(pulse)) / 2;
        foreach (var (index, center) in marks)
        {
            var node = points[index];
            if (canClaim && pending.Contains(index))
                DrawGem(center, glow, hovered == index);
            else
            {
                var diamond = Diamond(center, 5);
                DrawColoredPolygon(diamond, node.Threshold <= currentPoint ? Gold : new Color("#f6f1e6"));
                DrawPolyline([.. diamond, diamond[0]], Jade, 1, true);
            }
            DrawString(font, new Vector2(center.X - MarkWidth / 2, center.Y + 23),
                node.Threshold.ToString(CultureInfo.InvariantCulture), HorizontalAlignment.Center, MarkWidth, 12, Ink);
        }
    }

    private static Vector2[] Diamond(Vector2 c, float r) =>
        [c + Vector2.Up * r, c + Vector2.Right * r, c + Vector2.Down * r, c + Vector2.Left * r];

    private void DrawGem(Vector2 center, float glow, bool hot)
    {
        float halo = 9 + 3 * glow + (hot ? 1 : 0);
        DrawCircle(center, halo, new Color(Lit, .2f + .48f * glow + (hot ? .2f : 0)), antialiased: true);
        DrawArc(center, halo, 0, Mathf.Tau, 40, new Color("#ef9509", .25f + .65f * glow), 1, true);
        float radius = (hot ? 10 : 8) + glow;
        var gem = Diamond(center, radius);
        DrawColoredPolygon(gem, new Color("#ed8704"));
        DrawColoredPolygon([gem[0], gem[1], gem[3]], hot ? new Color("#fff58b") : Lit);
        DrawColoredPolygon([gem[0], center, gem[3]], new Color("#fff2a2"));
        DrawPolyline([.. gem, gem[0]], new Color("#502b10"), 2, true);
        DrawColoredPolygon(Diamond(center, radius * .44f), hot ? Colors.White : new Color("#fffbd6"));
    }

    private int HitMark(Vector2 position)
    {
        foreach (var (index, center) in marks)
            if (new Rect2(center.X - MarkWidth / 2, center.Y - CenterY, MarkWidth, RowHeight).HasPoint(position)) return index;
        return -1;
    }

    private void SetHoveredMark(int index)
    {
        if (hovered != index)
        {
            hovered = index;
            QueueRedraw();
        }
        MouseDefaultCursorShape = canClaim && pending.Contains(index) ? CursorShape.PointingHand : CursorShape.Arrow;
        if (index < 0)
        {
            TooltipText = "";
            return;
        }

        var node = points[index];
        var candidates = rewards?.GetCandidates(index);
        string? selected = rewards?.GetSelected(index);
        string name = PlayerLoadoutAttributes.RewardName(node);
        if (selected != null) name = PlayerLoadoutAttributes.RewardName(node, selected);
        else if (node.Type == CultivationPointType.CardDraw && candidates?.Count == 1)
            name = PlayerLoadoutAttributes.RewardName(node, candidates[0]);
        else if (node.Type == CultivationPointType.CardDraw && candidates?.Count == 2)
            name = "抽取卡牌（二选一）";
        string state = selected != null ? "已领取"
            : node.Threshold <= currentPoint ? "已解锁" : "待解锁";
        TooltipText = pending.Contains(index) ? $"{node.Threshold} 点 · {name}" : $"{node.Threshold} 点 · {name} · {state}";
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseMotion motion) SetHoveredMark(HitMark(motion.Position));
        else if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } button &&
            canClaim && gongFaId is int id && !GetViewport().GuiIsDragging())
        {
            int index = HitMark(button.Position);
            if (!pending.Contains(index)) return;
            AcceptEvent();
            RewardNodePressed?.Invoke(id, index);
        }
    }
}
