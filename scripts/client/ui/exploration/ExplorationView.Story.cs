using Godot;
using UnityWorld.Core;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI.Exploration;

public partial class ExplorationView
{
    private DelegateEventListener? storyListener;
    private StoryDialog? storyDialog;

    private StoryPrompt? CurrentStory() =>
        _session?.CurrentPlayer() is { } actor ? StoryMgr.Instance?.GetPending(actor) : null;

    private void ListenForStories()
    {
        storyListener = new DelegateEventListener((id, _, payload) =>
        {
            // 行动提交中会同步广播。等快照刷新完成，再以当前待答为准，不捕获旧窗口。
            if (payload is StoryPrompt prompt &&
                ReferenceEquals(id == "story.closed" ? storyDialog?.Prompt : CurrentStory(), prompt))
                Callable.From(ShowPendingStory).CallDeferred();
        });
        EventMgr.Instance.RegisterEvent("exploration-view", "story.show", ScopeKey.Global, storyListener);
        EventMgr.Instance.RegisterEvent("exploration-view", "story.closed", ScopeKey.Global, storyListener);
    }

    private void StopListeningForStories()
    {
        if (storyListener == null) return;
        EventMgr.Instance?.RemoveEvent("story.show", ScopeKey.Global, storyListener);
        EventMgr.Instance?.RemoveEvent("story.closed", ScopeKey.Global, storyListener);
        storyListener = null;
    }

    private void ShowPendingStory()
    {
        if (storyListener == null || _submitting) return;
        var current = CurrentStory();
        if (storyDialog != null && characterWindow == storyDialog && !ReferenceEquals(current, storyDialog.Prompt))
            CloseCharacterWindow();
        else if (characterWindow == null && current != null)
            OpenWindow("story", null, current);
    }

    private void DetachStoryDialog(StoryDialog dialog)
    {
        dialog.Chosen -= ChooseStory;
        dialog.PrepareRequested -= OpenPreparationLoadout;
        dialog.TreeExiting -= StoryDialogExiting;
        storyDialog = null;
    }

    // 正常提交和离开会话先解除订阅。仅窗口被重建时，从原世界重新读取尚未交付的答复。
    private void StoryDialogExiting()
    {
        if (storyDialog == null) return;
        bool onTop = characterWindow == storyDialog;
        DetachStoryDialog(storyDialog);
        if (!onTop) return;
        characterWindow = null;
        if (IsInsideTree() && !IsQueuedForDeletion()) Callable.From(ShowPendingStory).CallDeferred();
    }

    private void Explore(BehaviorCard card)
    {
        if (_session == null || _submitting) return;
        if (CurrentStory() != null)
        {
            ShowPendingStory();
            return;
        }

        _submitting = true;
        try
        {
            GetNode<Label>("%Diagnostic").Hide();
            string issue = _session.Explore(_session.Snapshot, card);
            Present(_session.Snapshot);
            if (issue.Length > 0) ShowCombatIssue(issue);
        }
        finally { _submitting = false; }
        ShowPendingStory();
    }

    private void ChooseStory(StoryPrompt prompt, string optionId)
    {
        if (_submitting || storyDialog == null || storyDialog != characterWindow ||
            _session?.CurrentPlayer() is not { } actor || _session.Training is not { } train ||
            !ReferenceEquals(storyDialog.Prompt, prompt)) return;
        _submitting = true;
        try
        {
            var result = _session.Choose(prompt, optionId);
            Present(_session.Snapshot);
            if (!result.Accepted && ReferenceEquals(CurrentStory(), prompt))
            {
                storyDialog.Open(prompt, _session.Snapshot.Date);
                storyDialog.ShowIssue(result.Issue);
                return;
            }
            if (result.Opponent is not { } opponent)
            {
                CloseCharacterWindow();
                if (result.Issue.Length > 0) ShowCombatIssue(result.Issue);
                return;
            }

            // 后端已接收。换页只绑定这次返回的对手，不能重新调用准备入口。
            ReleaseCharacterWindow();
            try
            {
                MountWindow("res://scenes/battle/combat_preparation.tscn");
                OpenCombat((CombatPreparation)characterWindow!, actor, opponent);
            }
            catch
            {
                train.CloseCombat(opponent);
                CloseCharacterWindow();
                throw;
            }
        }
        finally { _submitting = false; }
    }
}
