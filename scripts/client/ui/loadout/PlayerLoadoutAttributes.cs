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
    private static readonly Color Gold = UiPalette.Get("text.umber");
    private CultivationRewardMilestones marks = null!;
    private ProgressBar progress = null!;
    private Control spMeter = null!;
    private int usedSp, maxSp;

    public override void _Ready()
    {
        marks = GetNode<CultivationRewardMilestones>("%Milestones");
        progress = GetNode<ProgressBar>("%MethodBar");
        spMeter = GetNode<Control>("%SpMeter");
        spMeter.Draw += DrawSp;
        spMeter.Resized += spMeter.QueueRedraw;
    }

    // 装配可以预览不同道途，境界始终属于修士。
    internal static string RealmName(Npc actor) => actor.PracticeData.CurrentRealm?.DisplayName ?? "未入境";

    /// <summary>总修为读正式角色，功法进度读当前预览的那一册。</summary>
    internal void ShowCharacter(Npc actor, PlayerLoadoutView layout)
    {
        var gongfa = layout.MainCardId is int id ? GongFaMgr.Instance?.GetById(id) : null;
        var method = gongfa == null ? null : CultivationDefineMgr.Instance?.Get(gongfa.DefineId);
        int points = gongfa?.CurrentPoint ?? 0;
        // TODO：用按道途与境界配置的专属图标和艺术字替换文字印记。
        GetNode<Label>("%Path").Text = method?.PathType switch
        {
            PracticePath.Ling => "灵",
            PracticePath.Wu => "武",
            PracticePath.Hun => "魂",
            _ => "—"
        };
        GetNode<Label>("%Realm").Text = RealmName(actor);
        var total = GetNode<ProgressBar>("%CultivationBar");
        int target = actor.PracticeData.CurrentRealm?.ProgressRequired ?? 0;
        int totalCultivation = actor.PracticeData.RealmProgress;
        total.MaxValue = Math.Max(1, target);
        total.Value = totalCultivation;
        total.Visible = target > 0;
        var totalLabel = GetNode<Label>("%CultivationValue");
        totalLabel.Visible = total.Visible;
        totalLabel.Text = total.Visible ? $"总修为 {totalCultivation} / {target}" : "";
        GetNode<Label>("%MethodLabel").Text = method?.DisplayName ?? "未置入功法";
        GetNode<Label>("%MethodValue").Text = method == null ? "" : $"{points} / {method.MaxPoint}";
        progress.MaxValue = Math.Max(1, method?.MaxPoint ?? 1);
        progress.Value = points;
        progress.Visible = method != null;
        // 以本次摆放的功法实例绑定奖励，草稿未保存时也能领取同一册的 0 点奖励。
        marks.Bind(gongfa, method,
            NpcMgr.Instance?.CultivationSystem.GetCultivation(actor)?.ChoosesCultivationRewards == true);

        // HP 和 MP 的当前值由战斗实例持有。世界角色有明确的上限。
        GetNode<Label>("%Hp").Text = actor.GetHpMax().ToString(CultureInfo.InvariantCulture);
        GetNode<Label>("%Mp").Text = actor.GetMpMax().ToString(CultureInfo.InvariantCulture);
        GetNode<Label>("%BaseManaDraw").Text = $"基础补灵 {actor.GetBaseManaDraw()}";
        usedSp = layout.UsedSp;
        maxSp = layout.SpMax;
        var sp = GetNode<Label>("%Sp");
        sp.Text = $"{usedSp} / {maxSp}";
        sp.AddThemeColorOverride("font_color", usedSp > maxSp ? UiPalette.Get("status.error") : UiPalette.Get("text.primary"));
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
            spMeter.DrawRect(new Rect2(x, 0, width, 4), UiPalette.Get("loadout.track"));
            if (fill > x) spMeter.DrawRect(new Rect2(x, 0, Math.Min(width, fill - x), 4), Gold);
        }
    }

    internal static string RewardName(CultivationPointDefine node) => RewardName(node, null);

    internal static string RewardName(CultivationPointDefine node, string? cardId)
    {
        if (node.Type == CultivationPointType.Card)
        {
            string id = cardId ?? node.RefId;
            return CardDefineMgr.Instance?.Get(id)?.DisplayName ?? id;
        }
        if (node.Type == CultivationPointType.CardDraw)
            return cardId == null ? "抽取卡牌" : $"抽取卡牌（{CardDefineMgr.Instance?.Get(cardId)?.DisplayName ?? cardId}）";
        if (node.Type == CultivationPointType.Modifier)
            return string.Join("，", node.StatModifiers.Select(item =>
                DetailTips.StatAmount(item.StatId, item.Type, item.Value)));

        string type = node.Type switch
        {
            CultivationPointType.BehaviorCard => "行动",
            CultivationPointType.Story => "事件",
            _ => ""
        };
        return $"{type} {node.RefId}".Trim();
    }
}
