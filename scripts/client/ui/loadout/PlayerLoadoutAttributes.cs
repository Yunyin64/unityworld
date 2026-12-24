using Godot;
using System;
using System.Globalization;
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

    // 信息窗和紫府共用同一读法。空丹田时只借唯一初始功法的道途查名称，不写入配装。
    internal static string RealmName(Npc actor, PracticePath path)
    {
        int level = actor.PracticeData.CurrentRealmLevel;
        if (path == PracticePath.None && actor.GetAllSlots() is [var initial])
            path = CultivationDefineMgr.Instance?.Get(initial.DefineId)?.PathType ?? PracticePath.None;
        return RealmDefineMgr.Instance?.GetByPathAndLevel(path, level)?.DisplayName
            ?? (level > 0 ? $"境界 {level}" : "未入境");
    }

    /// <summary>接收可用的角色总修为读数，缺值时保留占位。</summary>
    internal void ShowCharacter(Npc actor, PlayerLoadoutView layout, int? totalCultivation = null, int? target = null)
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
        GetNode<Label>("%Realm").Text = RealmName(actor, layout.Path);
        var total = GetNode<ProgressBar>("%CultivationBar");
        bool known = totalCultivation is >= 0 && target is > 0;
        total.MaxValue = known ? target!.Value : 1;
        total.Value = known ? totalCultivation!.Value : 0;
        total.Visible = known;
        var totalLabel = GetNode<Label>("%CultivationValue");
        totalLabel.Visible = known;
        totalLabel.Text = known ? $"总修为 {totalCultivation} / {target}" : "";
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

        string type = node.Type switch
        {
            CultivationPointType.Modifier => "属性",
            CultivationPointType.BehaviorCard => "行动",
            CultivationPointType.Story => "事件",
            _ => ""
        };
        return $"{type} {node.RefId}".Trim();
    }
}
