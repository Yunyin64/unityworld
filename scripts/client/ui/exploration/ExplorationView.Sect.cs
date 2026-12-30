using System;
using Godot;
using UnityWorld.Game.Domain;
using Xianxia.Client.UI.SectWorld;

namespace Xianxia.Client.UI.Exploration;

public partial class ExplorationView
{
    private SectWorldView? sectWorld;
    private int? previousMemberId;
    private bool ShowingWorld => sectWorld?.Visible == true;

    private void ConnectSectWorld()
    {
        var button = GetNode<Button>("%OpenSectWorld");
        button.Pressed += OpenSectWorld;
        button.Show();
    }

    private void DisconnectSectWorld()
    {
        var button = GetNode<Button>("%OpenSectWorld");
        button.Pressed -= OpenSectWorld;
        button.Hide();
        if (sectWorld == null) return;
        sectWorld.TrainingRequested -= EnterMemberTraining;
        sectWorld.SaveRequested -= OpenSave;
        sectWorld.HomeRequested -= ReturnHomeFromWorld;
        sectWorld.Hide();
        sectWorld = null;
    }

    private void ReturnHomeFromWorld()
    {
        if (ShowingWorld && !saveOpen && !_submitting) GameBootstrap.OpenHome();
    }

    private void OpenSectWorld()
    {
        if (_session?.PlayerSect == null || characterCell == null || InputBlocked) return;
        if (_session.Training is { } training)
        {
            if (!CanLeavePersonalView || training.Opponent != null) return;
            var member = NpcMgr.Instance.GetById(training.NpcId);
            if (member.CurrentStory != null || member.PendingStories.Count != 0)
            {
                ShowPendingStory();
                return;
            }
        }

        // 天下留在本局内，回来仍是原来的镜头和图层。只解除个人绑定，不结束培养。
        if (sectWorld == null)
        {
            var scene = GD.Load<PackedScene>("res://scenes/sect/sect_world.tscn");
            sectWorld = scene.Instantiate<SectWorldView>();
            sectWorld.Hide();
            AddChild(sectWorld);
            sectWorld.TrainingRequested += EnterMemberTraining;
            sectWorld.SaveRequested += OpenSave;
            sectWorld.HomeRequested += ReturnHomeFromWorld;
        }
        _weekTimer.Stop();
        _scheduledWeek = pausedJourney = null;
        previousMemberId = _session.Training?.NpcId;
        if (previousMemberId != null) _session.LeaveTraining();
        GetViewport().GuiReleaseFocus();
        sectWorld.ProcessMode = ProcessModeEnum.Inherit;
        sectWorld.Show();
        try
        {
            sectWorld.Open(_session, previousMemberId);
        }
        catch (Exception error) when (previousMemberId.HasValue)
        {
            EnterMemberTraining(previousMemberId.Value, null);
            GD.PushError(error.ToString());
            ShowCombatIssue($"无法展开天下：{error.Message}");
            return;
        }
        characterCell.SetInteractive(false);
        characterCell.Hide();
        _map.Hide();
        GetNode<Control>("Hud").Hide();
        GetNode<Label>("%Diagnostic").Hide();
    }

    private void EnterMemberTraining(int npcId, TileId? target)
    {
        if (!ShowingWorld || saveOpen || _submitting || _session == null) return;
        if (!_session.TryEnterTraining(npcId))
        {
            sectWorld!.Notify("此人已无法进入培养，请重新选择门下修士。");
            return;
        }
        var state = _session.Snapshot;
        if (target is TileId destination && !state.Candidates.Contains(destination))
        {
            _session.LeaveTraining();
            sectWorld!.Notify("此地已不可前往，请重新选择可行的邻格。");
            return;
        }

        bool sameMember = previousMemberId == npcId;
        GetViewport().GuiReleaseFocus();
        sectWorld!.Hide();
        sectWorld.ProcessMode = ProcessModeEnum.Disabled;
        // 原行程只恢复进度。和读档一致，须明确点击继续或选择自动才再过周。
        if (state.CanContinueJourney) _automatic = false;
        _autoPaused = false;
        _selected = target ?? (sameMember ? _selected : state.Position);
        GetNode<Control>("Hud").Show();
        Present(state);
        if (!sameMember) ShowMemberLook();
        if (target.HasValue) _map.CenterOnLocalMap();
        else if (!sameMember || _map.InCharacterCell) _map.StartInCell();
        else ShowCellBlend(0f);
        ShowPendingStory();
    }

    private void ShowMemberLook()
    {
        // 开局修士保留原画，其他成员沿用收徒页的装束与地图棋子。
        if (_session?.Training?.DefineId == "opening")
        {
            if (recruitPortrait == null) return;
            _map.SetRecruit(null);
            recruitPortrait.SetLook(null);
            GetNode<TextureRect>("%Portrait").SelfModulate = Colors.White;
        }
        else if (_session?.CurrentPlayer() is { } actor)
            ShowActorLook(actor);
    }
}
