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
    private const float RowHeight = 62;
    private const float CenterY = 20;
    private int hovered = -1;
    private float markWidth;
    private static readonly Color Ink = UiPalette.Get("text.primary");
    private static readonly Color Lit = UiPalette.Get("reward.pulse");
    private readonly List<(int Index, Vector2 Center)> marks = new();
    private readonly HashSet<int> pending = new();
    private CultivationPointDefine[] points = [];
    // 进度条和固定详情都按阈值排布，组内保留原始序号供逐项领取。
    private IGrouping<int, int>[] groups = [];
    private GongFaRewardData? rewards;
    private int? gongFaId;
    private int currentPoint, maxPoint;
    private bool canClaim;
    internal bool HasPending => canClaim && pending.Count > 0;
    private float pulse;

    /// <summary>本册实例 ID 与同一进度位置的全部奖励序号。</summary>
    internal event Action<int, int[]>? RewardNodePressed;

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
        groups = Enumerable.Range(0, points.Length).GroupBy(i => points[i].Threshold).OrderBy(g => g.Key).ToArray();
        rewards = method?.GetRewards();
        pending.Clear();
        if (rewards != null)
            for (int index = 0; index < groups.Length; index++)
                if (groups[index].Any(rewards.IsPending))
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
        markWidth = Mathf.Clamp(Size.X / (groups.Length + 1), 44, 56);
        float inset = Math.Min(markWidth / 2, Size.X / 2);
        for (int index = 0; index < groups.Length; index++)
        {
            float x = Mathf.Clamp(groups[index].Key / (float)maxPoint * Size.X, inset, Size.X - inset);
            // 相邻阈值距离太近时才错行，保证点击区域不重叠。
            int row = rowEnds.FindIndex(end => x - end >= markWidth);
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
            int threshold = groups[index].Key;
            if (canClaim && pending.Contains(index))
                DrawGem(center, glow, hovered == index);
            else
            {
                var size = Vector2.One * (hovered == index ? 36 : 30);
                DrawTextureRect(GameBootstrap.Assets.UiImage(IconKey(index)), new Rect2(center - size / 2, size), false);
            }
            DrawString(font, new Vector2(center.X - markWidth / 2, center.Y + 35).Round(),
                threshold.ToString(CultureInfo.InvariantCulture), HorizontalAlignment.Center, markWidth, 18, Ink);
        }
    }

    private string IconKey(int index) => canClaim && pending.Contains(index) ? "reward.available"
        : groups[index].Key <= currentPoint ? "reward.reached" : "reward.pending";

    private void DrawGem(Vector2 center, float glow, bool hot)
    {
        float halo = 15 + 3 * glow + (hot ? 1 : 0);
        DrawCircle(center, halo, new Color(Lit, .2f + .48f * glow + (hot ? .2f : 0)), antialiased: true);
        DrawArc(center, halo, 0, Mathf.Tau, 40, new Color(UiPalette.Get("reward.halo"), .25f + .65f * glow), 1, true);
        float radius = (hot ? 18 : 15) + glow;
        var size = Vector2.One * radius * 2;
        DrawTextureRect(GameBootstrap.Assets.UiImage("reward.available"), new Rect2(center - size / 2, size),
            false, hot ? GetThemeColor("icon_hot", "TextureButton") : Colors.White);
    }

    private int HitMark(Vector2 position)
    {
        foreach (var (index, center) in marks)
            if (new Rect2(center.X - markWidth / 2, center.Y - CenterY, markWidth, RowHeight).HasPoint(position)) return index;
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
            DetailTips.Hide(this);
            return;
        }

        var group = groups[index];
        bool multiple = group.Count() > 1;
        string caption = group.Key > currentPoint ? $"还需 {group.Key - currentPoint} 点"
            : canClaim && pending.Contains(index) ? "点击领取" : "";
        string content = string.Join("\n", group.Select(i => Describe(i, multiple)));
        DetailTips.ShowInfo(this, $"{gongFaId}/{group.Key}", new InfoTipData(
            $"{group.Key} 点奖励", content, caption, Accent: UiPalette.Get("text.gold"),
            Art: GameBootstrap.Assets.UiImage(IconKey(index))));
    }

    private string Describe(int index, bool multiple)
    {
        var node = points[index];
        var candidates = rewards?.GetCandidates(index);
        string? selected = rewards?.GetSelected(index);
        string name = PlayerLoadoutAttributes.RewardName(node);
        if (selected != null) name = PlayerLoadoutAttributes.RewardName(node, selected);
        else if (node.Type == CultivationPointType.CardDraw && candidates?.Count == 1)
            name = PlayerLoadoutAttributes.RewardName(node, candidates[0]);
        else if (node.Type == CultivationPointType.CardDraw && candidates?.Count > 1)
            name = $"抽取卡牌（{candidates.Count} 选 1）";
        if (rewards?.IsPending(index) == true)
            return multiple || node.Type == CultivationPointType.Modifier ? $"{name} · 待领取" : name;
        string state = selected != null ? "已领取"
            : node.Threshold <= currentPoint ? "已解锁" : "待解锁";
        return $"{name} · {state}";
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
            RewardNodePressed?.Invoke(id, groups[index].ToArray());
        }
    }
}
