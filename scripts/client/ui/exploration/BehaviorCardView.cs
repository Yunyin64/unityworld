using System;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI.Exploration;

/// <summary>单张行为卡。卡面只展示当前选择，使用行为与推进周由游戏流程决定。</summary>
public partial class BehaviorCardView : Button
{
    internal BehaviorCard Card { get; private set; } = null!;
    internal (int Light, int Severe) HealWeeks { get; private set; }
    internal event Action<BehaviorCardView>? Chosen;

    /// <summary>将按钮的点击转成一次选牌请求。</summary>
    public override void _Pressed()
    {
        if (!Disabled && Card != null) Chosen?.Invoke(this);
    }

    internal void Bind(BehaviorCard card, bool canAct, bool idle, bool selected)
    {
        Card = card;
        var definition = BehaviorCardDataMgr.Instance.Get(card.DefineId);
        bool busy = definition?.BehaviorIsPrimary == true && !idle;
        Disabled = !canAct || definition == null || busy;
        MouseDefaultCursorShape = Disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        SelfModulate = Disabled ? UiPalette.Get("world.disabled") : Colors.White;

        // 基础行为的周数与其他行为的秒制计时分开，尚未开放的牌不虚构耗时。
        string duration = definition switch
        {
            null => "—",
            { DurationWeeks: > 0 } => $"{definition.DurationWeeks} 周",
            { IsBasicAction: true } => "待开放",
            { BehaviorDuration: > 0 } => $"{definition.BehaviorDuration:0.##} 秒",
            _ => "—"
        };
        string title = definition?.DisplayName ?? card.DefineId;
        string details = definition?.Explain ?? (definition == null ? "" : string.Join(" · ", definition.Tags));
        if (definition?.BehaviorId == BehaviorMgr.HealId && NpcMgr.Instance.GetById(card.OwnerId) is { } actor)
        {
            HealWeeks = HealthMgr.Instance.GetHealWeeks(actor);
            (duration, details) = HealWeeks switch
            {
                (0, 0) => ("—", "暂无可治伤势"),
                (var light, 0) => ($"{light} 周", "治疗一张一格伤"),
                (0, var severe) => ($"{severe} 周", "治疗一张两格伤"),
                var both => ($"{both.Light} / {both.Severe} 周", "选择一格或两格伤")
            };
        }
        string status = Disabled ? (busy ? "忙碌中" : "不可用") : selected ? "已选择" : "可选择";
        SetLabel("%Title", title);
        SetLabel("%Details", details);
        SetLabel("%Duration", duration);
        SetLabel("%Status", status);
        GetNode<Control>("%Selected").Visible = selected && !Disabled;
        TooltipText = $"{title}　{duration}　{status}\n{details}".TrimEnd();
    }

    private void SetLabel(string path, string text)
    {
        var label = GetNode<Label>(path);
        label.Text = text;
        if (Disabled) label.AddThemeColorOverride("font_color", GetThemeColor("font_disabled_color"));
        else label.RemoveThemeColorOverride("font_color");
    }
}
