using Godot;
using System;
using System.Linq;
using UnityWorld.Game.Domain;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI.Exploration;

public partial class ExplorationView
{
    private CombatPreparation? combatPage;
    private Npc? combatOpponent;
    private BattleOutcome? combatOutcome;

    private void OpenCombat(CombatPreparation page, Npc actor, Npc opponent)
    {
        combatPage = page;
        combatOpponent = opponent;
        page.PrepareRequested += OpenPreparationLoadout;
        page.StartRequested += StartCombat;
        page.InvalidLoadoutClosed += CloseCharacterWindow;
        page.Open(actor, opponent);
    }

    private void ReleaseCombatPreparation(CombatPreparation page)
    {
        page.PrepareRequested -= OpenPreparationLoadout;
        page.StartRequested -= StartCombat;
        page.InvalidLoadoutClosed -= CloseCharacterWindow;
        if (combatOpponent != null) _session?.Training?.CloseCombat(combatOpponent);
        combatPage = null;
        combatOpponent = null;
    }

    private void StartCombat()
    {
        if (_submitting || combatPage == null || combatPage != characterWindow || combatOpponent == null) return;
        if (_session?.CurrentPlayer() is not { } actor || _session.Training is not { } train)
        {
            CloseCharacterWindow();
            ShowCombatIssue("本轮培养已结束。");
            return;
        }

        _submitting = true;
        try
        {
            var (recording, issue) = BattleReplay.Run(train, combatOpponent);
            if (recording == null)
            {
                if (ReferenceEquals(train.Opponent, combatOpponent))
                {
                    combatPage.RefreshSides(actor, combatOpponent);
                    combatPage.ShowMessage(issue);
                }
                else
                {
                    CloseCharacterWindow();
                    ShowCombatIssue(issue);
                }
                return;
            }

            // 只移交两块盘面和本次记录。临时对手已经注销，不再通过它读取战斗信息。
            combatOpponent = null;
            combatOutcome = recording.Outcome;
            var preparation = combatPage;
            ReleaseCombatPreparation(preparation);
            MountWindow("res://scenes/battle/combat_replay.tscn");
            var view = (CombatReplayView)characterWindow!;
            view.Finished += FinishCombat;
            view.Begin(recording, preparation);
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            if (combatOutcome != null) FinishCombat();
            else
            {
                CloseCharacterWindow();
                ShowCombatIssue(error.Message);
            }
        }
        finally { _submitting = false; }
    }

    private void FinishCombat()
    {
        if (combatOutcome is not { } outcome) return;
        combatOutcome = null;
        CloseCharacterWindow();
        if (_session == null || characterCell == null) return;
        NewActorNotice().Open(outcome, _map, characterCell);
    }

    private CombatNotice NewActorNotice()
    {
        var hud = GetNode<Control>("Hud");
        foreach (var old in hud.GetChildren().OfType<CombatNotice>()) old.QueueFree();
        var notice = GD.Load<PackedScene>("res://scenes/exploration/combat_notice.tscn").Instantiate<CombatNotice>();
        hud.AddChild(notice);
        return notice;
    }

    private void ShowCombatIssue(string issue)
    {
        var label = GetNode<Label>("%Diagnostic");
        label.Text = issue;
        label.Show();
    }
}
