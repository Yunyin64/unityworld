using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using Xianxia.Client.Battle;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.Exploration;

/// <summary>跟随人物的行动短句。新伤和掉落可悬停读卡，不阻断安排行动。</summary>
public partial class CombatNotice : PanelContainer
{
    private ExplorationMap map = null!;
    private Control seat = null!;
    private double left = 7;
    private bool reading;

    internal void Open(string message, ExplorationMap localMap, CharacterCell cell)
    {
        map = localMap;
        seat = cell.GetNode<Control>("Seat");
        GetNode<Label>("Text/Story").Text = message;
        GetNode<Control>("Text/Wounds").Hide();
        GetNode<Control>("Text/Drops").Hide();
        FollowActor();
    }

    internal void Open(BattleOutcome outcome, ExplorationMap localMap, CharacterCell cell)
    {
        map = localMap;
        seat = cell.GetNode<Control>("Seat");
        string actor = outcome.PlayerName, opponent = outcome.OpponentName;
        GetNode<Label>("Text/Story").Text = outcome.Winner switch
        {
            CombatTeam.TeamA => $"{actor}击败了{opponent}。",
            CombatTeam.TeamB => $"{actor}不敌{opponent}，败退而回。",
            _ => $"{actor}与{opponent}交手，未分胜负。"
        };
        var wounds = GetNode<HFlowContainer>("Text/Wounds");
        var drops = GetNode<HFlowContainer>("Text/Drops");
        wounds.Visible = outcome.Wounds.Count > 0;
        drops.Visible = outcome.Drops.Count > 0;
        if (wounds.Visible || drops.Visible)
        {
            var art = new ObserverArtCatalog();
            if (wounds.Visible) ShowCards(wounds, "新增伤势", outcome.Wounds.Select(w => w.DefineId), art, value => reading = value);
            if (drops.Visible) ShowCards(drops, $"{opponent}掉落了", outcome.Drops, art, value => reading = value);
        }
        FollowActor();
    }

    internal static void ShowCards(HFlowContainer row, string prefix, IEnumerable<string> ids, ObserverArtCatalog art,
        Action<bool>? onHover = null)
    {
        row.AddChild(new Label { Text = prefix, ThemeTypeVariation = "InverseBody", MouseFilter = MouseFilterEnum.Ignore });
        foreach (var group in ids.GroupBy(id => id))
        {
            var card = CardDefineMgr.Instance.Get(group.Key);
            int count = group.Count();
            var tip = CardTipData.Definition(card, art.Card(card.ID), art, card.GetShape(),
                CultivationDefineMgr.Instance.Get(card.ID), PlayerLoadoutAttributes.RewardName) with { Stack = count };
            var name = new Label
            {
                Text = count == 1 ? tip.Title : $"{tip.Title} ×{count}",
                ThemeTypeVariation = "AccentReading", MouseFilter = MouseFilterEnum.Pass,
                MouseDefaultCursorShape = CursorShape.Help
            };
            name.MouseEntered += () =>
            {
                onHover?.Invoke(true);
                DetailTips.ShowCard(name, $"combat/{card.ID}", tip);
            };
            name.MouseExited += () =>
            {
                onHover?.Invoke(false);
                DetailTips.Hide(name);
            };
            row.AddChild(name);
        }
    }

    /// <summary>缩放地图时随人物重新定位，读卡时保留提示，打开下一项行动就让出画面。</summary>
    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || left <= 0)
        {
            QueueFree();
            return;
        }
        FollowActor();
        left = reading ? Math.Max(2, left) : left - delta;
        Modulate = new Color(Colors.White, Mathf.Clamp((float)left / .6f, 0, 1));
    }

    private void FollowActor()
    {
        var area = GetParent<Control>().Size;
        float width = Math.Min(430, area.X * .46f);
        if (Size.X != width) Size = new Vector2(width, 0);
        var anchor = map.InCharacterCell
            ? seat.Position + new Vector2(seat.Size.X / 2, -14)
            : map.Position + map.GetActorFootPoint() - new Vector2(0, Math.Max(80, map.GetMapEdgeLength() * 1.65f));
        var bounds = UiPalette.FloatingArea(this, new Rect2(Vector2.Zero, area));
        Position = (anchor - new Vector2(Size.X / 2, Size.Y))
            .Clamp(bounds.Position, (bounds.End - Size).Max(bounds.Position));
    }
}
