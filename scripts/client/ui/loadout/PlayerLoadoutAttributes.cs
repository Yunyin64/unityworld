using Godot;
using System;
using System.Globalization;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>角色境界、资源和单门功法的修行进度。</summary>
public partial class PlayerLoadoutAttributes : VBoxContainer
{
    private static readonly Color Jade = new("#3d685d");
    private static readonly Color Gold = new("#926740");
    private static readonly Color Ink = new("#263d38");
    private Control marks = null!;
    private ProgressBar progress = null!;
    private CultivationDefine? method;
    private int points;
    private Control spMeter = null!;
    private int usedSp, maxSp;

    public override void _Ready()
    {
        marks = GetNode<Control>("%Milestones");
        progress = GetNode<ProgressBar>("%MethodBar");
        marks.Draw += DrawMilestones;
        marks.Resized += marks.QueueRedraw;
        marks.GuiInput += OnMilestoneInput;
        spMeter = GetNode<Control>("%SpMeter");
        spMeter.Draw += DrawSp;
        spMeter.Resized += spMeter.QueueRedraw;
    }

    /// <summary>接收可用的角色总修为读数，缺值时保留占位。</summary>
    internal void ShowCharacter(Npc actor, PlayerLoadoutView layout, int? totalCultivation = null, int? target = null)
    {
        var gongfa = layout.MainCardId is int id ? GongFaMgr.Instance?.GetById(id) : null;
        method = gongfa == null ? null : CultivationDefineMgr.Instance?.Get(gongfa.DefineId);
        points = gongfa?.CurrentPoint ?? 0;
        var realmLevel = actor.PracticeData.CurrentRealmLevel;
        var realm = RealmDefineMgr.Instance?.GetByPathAndLevel(layout.Path, realmLevel);
        // TODO：用按道途与境界配置的专属图标和艺术字替换文字印记。
        GetNode<Label>("%Path").Text = method?.PathType switch
        {
            PracticePath.Ling => "灵",
            PracticePath.Wu => "武",
            PracticePath.Hun => "魂",
            _ => "—"
        };
        GetNode<Label>("%Realm").Text = realm?.DisplayName ?? (realmLevel > 0 ? $"境界 {realmLevel}" : "未入境");
        var total = GetNode<ProgressBar>("%CultivationBar");
        bool known = totalCultivation is >= 0 && target is > 0;
        total.MaxValue = known ? target!.Value : 1;
        total.Value = known ? totalCultivation!.Value : 0;
        total.Visible = known;
        var totalLabel = GetNode<Label>("%CultivationValue");
        totalLabel.Visible = known;
        totalLabel.Text = known ? $"总修为 {totalCultivation} / {target}" : "";
        GetNode<Label>("%MethodValue").Text = method == null ? "未置入功法" : $"{method.DisplayName}   {points} / {method.MaxPoint}";
        progress.MaxValue = Math.Max(1, method?.MaxPoint ?? 1);
        progress.Value = points;
        progress.Visible = marks.Visible = method != null;
        marks.TooltipText = "";
        marks.QueueRedraw();

        // HP 和 MP 的当前值由战斗实例持有。世界角色有明确的上限。
        GetNode<Label>("%Hp").Text = actor.GetHpMax().ToString(CultureInfo.InvariantCulture);
        GetNode<Label>("%Mp").Text = actor.GetMpMax().ToString(CultureInfo.InvariantCulture);
        GetNode<Label>("%BaseManaDraw").Text = $"基础补灵 {actor.GetBaseManaDraw()}";
        usedSp = layout.UsedSp;
        maxSp = layout.SpMax;
        var sp = GetNode<Label>("%Sp");
        sp.Text = $"{usedSp} / {maxSp}";
        sp.AddThemeColorOverride("font_color", usedSp > maxSp ? new Color("#a53d34") : new Color(0.14f, 0.24f, 0.21f));
        spMeter.QueueRedraw();
        int[] values = [actor.GetQiXue(), actor.GetTiPo(), actor.GetQiGan(), actor.GetLingJi(),
            actor.GetShenShi(), actor.GetWuXing(), actor.GetJiYuan(), actor.GetMeiLi()];
        for (int i = 0; i < values.Length; i++)
            GetNode<Label>($"%Value{i / 4 + 1}{i % 4 + 1}").Text = values[i].ToString(CultureInfo.InvariantCulture);
    }

    private void DrawSp()
    {
        int segments = Math.Clamp(maxSp, 1, Math.Max(1, (int)(spMeter.Size.X / 5)));
        float pitch = spMeter.Size.X / segments;
        float fill = maxSp > 0 ? spMeter.Size.X * Mathf.Clamp((float)usedSp / maxSp, 0, 1) : 0;
        for (int i = 0; i < segments; i++)
        {
            float x = i * pitch, width = Math.Max(1, pitch - 2);
            spMeter.DrawRect(new Rect2(x, 0, width, 4), new Color("#d9d0bb"));
            if (fill > x) spMeter.DrawRect(new Rect2(x, 0, Math.Min(width, fill - x), 4), Gold);
        }
    }

    internal static string RewardName(CultivationPointDefine node)
    {
        if (node.Type == CultivationPointType.Card)
            return CardDefineMgr.Instance?.Get(node.RefId)?.DisplayName ?? node.RefId;
        string type = node.Type switch
        {
            CultivationPointType.Modifier => "属性",
            CultivationPointType.BehaviorCard => "行动",
            CultivationPointType.Story => "事件",
            _ => ""
        };
        return $"{type} {node.RefId}".Trim();
    }

    private float NodeX(CultivationPointDefine node) =>
        Mathf.Clamp(node.Threshold / (float)Math.Max(1, method?.MaxPoint ?? 1), 0, 1) * marks.Size.X;

    private void DrawMilestones()
    {
        if (method == null) return;
        var font = marks.GetThemeDefaultFont();
        foreach (var node in method.Points)
        {
            float x = NodeX(node);
            var diamond = new Vector2[] { new(x, 0), new(x + 5, 5), new(x, 10), new(x - 5, 5) };
            marks.DrawColoredPolygon(diamond, node.Threshold <= points ? Gold : new Color("#f6f1e6"));
            marks.DrawPolyline([.. diamond, diamond[0]], Jade, 1, true);
            marks.DrawString(font, new Vector2(Mathf.Clamp(x - 17, 0, Math.Max(0, marks.Size.X - 34)), 24),
                node.Threshold.ToString(CultureInfo.InvariantCulture), HorizontalAlignment.Center, 34, 12, Ink);
        }
    }

    private void OnMilestoneInput(InputEvent input)
    {
        if (input is not InputEventMouseMotion motion || method == null) return;
        var node = method.Points.OrderBy(candidate => Math.Abs(NodeX(candidate) - motion.Position.X)).FirstOrDefault();
        marks.TooltipText = node != null && Math.Abs(NodeX(node) - motion.Position.X) < 12
            ? $"{node.Threshold} 点 · {RewardName(node)} · {(node.Threshold <= points ? "已解锁" : "待解锁")}" : "";
    }
}

