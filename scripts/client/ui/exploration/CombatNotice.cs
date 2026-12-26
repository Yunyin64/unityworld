using Godot;
using System;
using System.Linq;
using UnityWorld.Game.Data;
using Xianxia.Client.Battle;
using Xianxia.Client.Exploration;

namespace Xianxia.Client.UI.Exploration;

/// <summary>跟随人物的战后短句。仅新伤名称接受悬停，不阻断安排行动。</summary>
public partial class CombatNotice : PanelContainer
{
    private ExplorationMap map = null!;
    private Control seat = null!;
    private double left = 7;
    private bool reading;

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
        wounds.Visible = outcome.Wounds.Count > 0;
        if (wounds.Visible)
        {
            var art = new ObserverArtCatalog();
            wounds.AddChild(new Label { Text = "新伤", ThemeTypeVariation = "InverseBody", MouseFilter = MouseFilterEnum.Ignore });
            foreach (var group in outcome.Wounds.GroupBy(w => w.DefineId))
            {
                var card = CardDefineMgr.Instance.Get(group.Key);
                var tip = CardTipData.Definition(card, art.Card(card.ID), art, card.GetShape(), null, PlayerLoadoutAttributes.RewardName);
                int count = group.Count();
                var name = new Label
                {
                    Text = count == 1 ? tip.Title : $"{tip.Title} ×{count}",
                    ThemeTypeVariation = "AccentReading", MouseFilter = MouseFilterEnum.Pass,
                    MouseDefaultCursorShape = CursorShape.Help
                };
                name.MouseEntered += () =>
                {
                    reading = true;
                    DetailTips.ShowCard(name, $"wound/{card.ID}", tip);
                };
                name.MouseExited += () =>
                {
                    reading = false;
                    DetailTips.Hide(name);
                };
                wounds.AddChild(name);
            }
        }
        FollowActor();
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
        Position = new Vector2(Math.Clamp(anchor.X - Size.X / 2, 12, Math.Max(12, area.X - Size.X - 12)),
            Math.Clamp(anchor.Y - Size.Y, 12, Math.Max(12, area.Y - Size.Y - 12)));
    }
}
