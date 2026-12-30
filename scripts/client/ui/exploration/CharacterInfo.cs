using System;
using System.Linq;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.Exploration;

/// <summary>只读取当前修士。词条说明与最终属性分开展示，不在窗口里重新计算加值。</summary>
public partial class CharacterInfo : Control
{
    /// <summary>由探索页关闭窗口并恢复原视角。</summary>
    public event Action? Closed;

    /// <summary>在小窗口或大倍率下保留标题与关闭按钮，正文可以滚动。</summary>
    public override void _Ready()
    {
        GetNode<Button>("%CloseButton").Pressed += Close;
        Resized += FitPaper;
        FitPaper();
    }

    private void FitPaper()
    {
        var paper = GetNode<PanelContainer>("%Paper");
        var available = UiPalette.FloatingArea(paper, new Rect2(Vector2.Zero, Size)).Size;
        paper.CustomMinimumSize = new Vector2(
            Mathf.Clamp(available.X, 0f, 544f), Mathf.Clamp(available.Y, 0f, 594f));
    }

    internal void Open(Npc actor, ExplorationArt art)
    {
        var traits = TraitMgr.Instance!.GetDefinitions(nameof(Npc), actor.Id);
        string Describe(string category)
        {
            var names = traits.Where(trait => string.Equals(trait.Category, category, StringComparison.OrdinalIgnoreCase))
                .Select(TraitText);
            string text = string.Join("、", names);
            return string.IsNullOrEmpty(text) ? "—" : text;
        }

        GetNode<TextureRect>("%Portrait").Texture = art.Portrait;
        var name = GetNode<Label>("%ActorName");
        name.Text = name.TooltipText = actor.GetName();
        GetNode<Label>("%Realm").Text = PlayerLoadoutAttributes.RealmName(actor);
        long health = actor.GetHealth();
        GetNode<Label>("%Age").Text = FormatWeeks(actor.AgeWeeks, "岁");
        GetNode<Label>("%Health").Text = $"{health} 点（余寿 {FormatWeeks(health, "年")}）";
        GetNode<Label>("%WeeklyLoss").Text = $"自然消耗 1 点，伤势额外消耗 {actor.GetWeeklyWoundLoss()} 点";
        GetNode<Label>("%Origin").Text = Describe("origin");
        GetNode<Label>("%Personality").Text = Describe("personality");
        GetNode<Label>("%SpiritRoot").Text = Describe("spirit_root");

        GetNode<Label>("%QiXue").Text = $"气血　{actor.GetQiXue()}";
        GetNode<Label>("%TiPo").Text = $"体魄　{actor.GetTiPo()}";
        GetNode<Label>("%QiGan").Text = $"气感　{actor.GetQiGan()}";
        GetNode<Label>("%LingJi").Text = $"灵机　{actor.GetLingJi()}";
        GetNode<Label>("%ShenShi").Text = $"神识　{actor.GetShenShi()}";
        GetNode<Label>("%WuXing").Text = $"悟性　{actor.GetWuXing()}";
        GetNode<Label>("%JiYuan").Text = $"机缘　{actor.GetJiYuan()}";
        GetNode<Label>("%MeiLi").Text = $"魅力　{actor.GetMeiLi()}";

        var affinity = actor.GetAffinity();
        GetNode<Label>("%Jin").Text = $"金\n{affinity.Jin}";
        GetNode<Label>("%Mu").Text = $"木\n{affinity.Mu}";
        GetNode<Label>("%Shui").Text = $"水\n{affinity.Shui}";
        GetNode<Label>("%Huo").Text = $"火\n{affinity.Huo}";
        GetNode<Label>("%Tu").Text = $"土\n{affinity.Tu}";
        GetNode<Button>("%CloseButton").GrabFocus();
    }

    private static string FormatWeeks(long weeks, string unit)
    {
        long years = weeks / WorldDate.WeeksPerYear;
        long remainder = weeks % WorldDate.WeeksPerYear;
        return remainder == 0 ? $"{years} {unit}" : $"{years} {unit} {remainder} 周";
    }

    private static string TraitText(TraitDefine trait)
    {
        string text = trait.DisplayName;
        foreach (var modifier in trait.StatModifiers)
            text += " · " + DetailTips.TraitAmount(modifier);
        if (trait.Numbers.TryGetValue("CultivationSpeedPercent", out float speed))
            text += $" · 修炼速度 {speed:+0.##;-0.##;0}%";
        return text;
    }

    private void Close() => Closed?.Invoke();

    /// <summary>关闭信息窗时拦截 Esc，避免同一次按键触发宿主操作。</summary>
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!IsVisibleInTree() || input is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        GetViewport().SetInputAsHandled();
        Close();
    }
}
