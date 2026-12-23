using System;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI.Exploration;

/// <summary>单张行为卡。卡面只展示当前选择，使用行为与推进周由游戏流程决定。</summary>
public partial class BehaviorCardView : Button
{
    internal BehaviorCard Card { get; private set; } = null!;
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
        Modulate = Disabled ? new Color(0.79f, 0.8f, 0.77f, 0.93f) : Colors.White;

        // 新局以周为行为卡的时间单位，直接读取定义，选牌本身不执行 Tick。
        string duration = definition == null ? "—" : $"{definition.BehaviorDuration:0.##} 周";
        string title = definition?.DisplayName ?? card.DefineId;
        string details = definition?.Explain ?? (definition == null ? "" : string.Join(" · ", definition.Tags));
        string status = Disabled ? (busy ? "忙碌中" : "不可用") : selected ? "已选择" : "可选择";
        GetNode<Label>("%Title").Text = title;
        GetNode<Label>("%Details").Text = details;
        GetNode<Label>("%Duration").Text = duration;
        GetNode<Label>("%Status").Text = status;
        GetNode<Control>("%Selected").Visible = selected && !Disabled;
        TooltipText = $"{title}　{duration}　{status}\n{details}".TrimEnd();
    }
}
