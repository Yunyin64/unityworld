using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnityWorld.Game.Domain;

namespace Xianxia.Client.UI;

/// <summary>山门收徒。名册只展示同一世界已经生成的仙苗，翻页不改变天道库存。</summary>
public partial class Recruitment : Control
{
    private enum Roster { Candidates, Pinned, Graduates }

    private const int MaxBatch = 6;
    private int batchSize = 3;
    private readonly RecruitmentSlot[] slots = new RecruitmentSlot[MaxBatch];
    private readonly ObserverArtCatalog art = new();
    private readonly List<(TalentCandidate Origin, Npc? Actor)> batch = new();
    private readonly List<TalentCandidate> pinned = new();
    private Font titleFace = null!;
    private Button accept = null!;
    private Action? pending;
    private Tween? reveal;
    private int page, selected, displayedEra;
    private Roster roster;
    private readonly Dictionary<Roster, (TalentCandidate Person, int Index)> positions = new();
    private bool Graduates => roster == Roster.Graduates;
    private bool PinnedOnly => roster == Roster.Pinned;
    private TalentMgr Pool => TalentMgr.Instance;

    /// <summary>关闭名册，或切换地图中观察和操作的对象。</summary>
    internal event Action<Npc?>? ReturnToMap;

    /// <summary>按测试种子替换整个地图会话，替换成功后再读取新名册。</summary>
    internal event Action<int>? ResetRequested;

    /// <summary>绑定名册和调试操作，只为本页显示的人选租用 Spine 角色。</summary>
    public override void _Ready()
    {
        titleFace = GetNode<Label>("%Title").GetThemeFont("font");
        var lineup = GetNode<GridContainer>("%Lineup");
        var size = GetNode<OptionButton>("%BatchSize");
        for (int i = 0; i < MaxBatch; i++)
        {
            size.AddItem($"每批 {i + 1} 人");
            int position = i;
            var slot = new RecruitmentSlot { Name = $"Candidate{i}" };
            lineup.AddChild(slot);
            slot.Setup(titleFace);
            slot.Pressed += () => SelectPerson(position);
            slots[i] = slot;
        }
        size.Select(batchSize - 1);
        size.ItemSelected += index =>
        {
            int current = page * batchSize + selected;
            batchSize = (int)index + 1;
            ChangePage(current / batchSize, current % batchSize);
        };
        GetNode<Button>("%PrevBatch").Pressed += () => ChangePage(page - 1);
        GetNode<Button>("%NextBatch").Pressed += () => ChangePage((page + 1) % PageCount);
        GetNode<Button>("%Recruits").Pressed += () => ChangeList(Graduates ? Roster.Candidates : Roster.Graduates);
        GetNode<Button>("%Shortlist").Pressed += () => ChangeList(PinnedOnly ? Roster.Candidates : Roster.Pinned);
        GetNode<Button>("%Keep").Pressed += TogglePin;
        GetNode<Button>("%Recruit").Pressed += AskToRecruit;
        GetNode<Button>("%InspectWorld").Pressed += () => ReturnToMap?.Invoke(batch[selected].Actor);
        GetNode<Button>("%CloseRecruitment").Pressed += () => ReturnToMap?.Invoke(null);
        accept = GetNode<Button>("%Accept");
        accept.Pressed += () =>
        {
            var choice = pending;
            DismissPrompt();
            choice?.Invoke();
        };
        GetNode<Button>("%Cancel").Pressed += DismissPrompt;
        SetupLedger();
    }

    private IReadOnlyList<TalentCandidate> Candidates => PinnedOnly ? pinned : Pool.Candidates;
    private int Count => Graduates ? Pool.Recruits.Count : Candidates.Count;
    private int PageCount => Math.Max(1, (Count + batchSize - 1) / batchSize);
    private bool InPrompt => GetNode<Control>("%Confirmation").Visible;
    private bool InLedger => GetNode<Control>("%Overlay").Visible;

    /// <summary>切换地图时保留已看到的位置。换代或重置时，旧榜单和待确认人选全部失效。</summary>
    internal void Open(bool reset = false)
    {
        DismissPrompt();
        CloseLedger();
        if (reset || displayedEra != Pool.Era)
        {
            roster = Roster.Candidates;
            positions.Clear();
            pinned.Clear();
        }
        else pinned.RemoveAll(person => !Pool.Candidates.Contains(person));
        displayedEra = Pool.Era;
        Show();
        ChangeList(roster);
    }

    private void ChangeList(Roster next)
    {
        roster = next;
        // 三本名册分别记人。翻页人数改变或有人入世后，先找原人，离榜才用邻近位置。
        int target = 0;
        if (positions.TryGetValue(roster, out var previous))
        {
            var ordered = Graduates ? Pool.Recruits.Select(Pool.OriginOf) : Candidates;
            int found = ordered.ToList().IndexOf(previous.Person);
            target = found >= 0 ? found : Math.Clamp(previous.Index, 0, Math.Max(0, Count - 1));
        }
        ChangePage(target / batchSize, target % batchSize);
    }

    private void TogglePin()
    {
        if (Graduates || batch.Count == 0) return;
        var chosen = batch[selected].Origin;
        if (!pinned.Remove(chosen)) pinned.Add(chosen);
        if (pinned.Count == 0) positions.Remove(Roster.Pinned);
        if (PinnedOnly && pinned.Count == 0) ChangeList(Roster.Candidates);
        else if (PinnedOnly) ChangeList(Roster.Pinned);
        else
        {
            slots[selected].Mark(pinned.Contains(chosen));
            UpdatePinButtons();
        }
    }

    private void UpdatePinButtons()
    {
        var shortlist = GetNode<Button>("%Shortlist");
        shortlist.Disabled = pinned.Count == 0 && !PinnedOnly;
        shortlist.Text = PinnedOnly ? "全部仙苗" : $"留意 {pinned.Count}";
        var keep = GetNode<Button>("%Keep");
        keep.Visible = !Graduates;
        keep.Text = batch.Count > 0 && pinned.Contains(batch[selected].Origin) ? "取消留意" : "留意";
    }

    private void ChangePage(int destination, int selection = 0)
    {
        page = Math.Clamp(destination, 0, PageCount - 1);
        batch.Clear();
        if (Graduates)
        {
            foreach (var npc in Pool.Recruits.Skip(page * batchSize).Take(batchSize))
                batch.Add((Pool.OriginOf(npc), npc));
        }
        else
        {
            foreach (var candidate in Candidates.Skip(page * batchSize).Take(batchSize))
                batch.Add((candidate, null));
        }
        GetNode<Label>("%Title").Text = Graduates ? "弟子名册" : PinnedOnly ? "留意名单" : "山门收徒";
        GetNode<Label>("%Era").Text = $"第 {Pool.Era} 代  ·  {Pool.EraName}";
        GetNode<Label>("%Count").Text = Graduates ? $"已入门  {Count} 人" : $"本代尚有  {Count} 名仙苗";
        if (PinnedOnly) GetNode<Label>("%Count").Text = $"已留意  {Count} 人";
        GetNode<Button>("%Recruits").Text = Graduates ? "继续收徒" : $"弟子名册  {Pool.Recruits.Count}";
        GetNode<Button>("%Recruits").Disabled = !Graduates && Pool.Recruits.Count == 0;
        GetNode<Button>("%PrevBatch").Disabled = page == 0;
        GetNode<Button>("%NextBatch").Disabled = PageCount < 2;
        GetNode<Button>("%NextBatch").Text = page + 1 == PageCount ? "从头再看" : "再看一批";
        GetNode<Label>("%Page").Text = $"{page + 1}  /  {PageCount}";
        GetNode<Control>("%Folio").Visible = batch.Count > 0;
        GetNode<Label>("%Empty").Visible = batch.Count == 0;
        GetNode<Label>("%Empty").Text = Graduates ? "门下暂无弟子" : "本代仙苗已尽，静候下一代。";
        GetNode<Control>("%Recruit").Visible = !Graduates;
        GetNode<Control>("%InspectWorld").Visible = Graduates;
        GetNode<GridContainer>("%Lineup").Columns = batch.Count == 4 ? 2 : Math.Clamp(batch.Count, 1, 3);
        reveal?.Kill();
        reveal = batch.Count > 0 ? CreateTween().SetParallel() : null;
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            slot.Bind(i < batch.Count ? batch[i].Origin : null, i < batch.Count ? batch[i].Actor : null, batch.Count > 3);
            if (i >= batch.Count) continue;
            slot.Mark(pinned.Contains(batch[i].Origin));
            slot.Modulate = new Color(Colors.White, .42f);
            reveal?.TweenProperty(slot, "modulate:a", 1f, .16).SetDelay(i * .038f);
        }
        if (batch.Count > 0) SelectPerson(Math.Clamp(selection, 0, batch.Count - 1));
        else
        {
            positions.Remove(roster);
            UpdatePinButtons();
        }
    }

    private void SelectPerson(int index)
    {
        if (index < 0 || index >= batch.Count) return;
        selected = index;
        UpdatePinButtons();
        for (int i = 0; i < slots.Length; i++) slots[i].Highlight(i == index);
        GetNode<Label>("%Notice").Hide();
        var chosen = batch[selected];
        positions[roster] = (chosen.Origin, page * batchSize + selected);
        Describe(chosen.Origin, chosen.Actor);
    }

    private void AskToRecruit()
    {
        if (Graduates || batch.Count == 0 || InPrompt) return;
        var chosen = batch[selected].Origin;
        Ask("ConfirmRecruit", $"收{chosen.Name}入门？", "确认收徒", () =>
        {
            try
            {
                var npc = Pool.Recruit(chosen);
                if (npc == null)
                {
                    Notice("仙苗已离榜或当前没有可用的出生地点，未完成招募。");
                    return;
                }
                pinned.Remove(chosen);
                if (pinned.Count == 0) positions.Remove(Roster.Pinned);
                roster = Roster.Graduates;
                int row = Pool.Recruits.ToList().IndexOf(npc);
                ChangePage(row / batchSize, row % batchSize);
                Notice($"{npc.GetName()}已拜入山门，可随行入世或继续收徒。");
            }
            catch (InvalidOperationException error)
            {
                Notice(error.Message);
            }
        });
    }

    private void Notice(string text)
    {
        var message = GetNode<Label>("%Notice");
        message.Text = text;
        message.Show();
    }

    // 两层弹窗分别隔离名册和调试栏的键盘焦点，防止快速按键误确认。
    private void Ask(string name, string prompt, string action, Action onAccept)
    {
        DetailTips.ClearPinnedCards(this);
        pending = onAccept;
        GetNode<Label>("%Prompt").Text = prompt;
        accept.Name = name;
        accept.Text = action;
        GetNode<Control>("%Confirmation").Show();
        GetNode<Control>("Bounds").ProcessMode = ProcessModeEnum.Disabled;
        GetNode<Control>("%Overlay").ProcessMode = ProcessModeEnum.Disabled;
        GetNode<Button>("%Cancel").GrabFocus();
    }

    private void DismissPrompt()
    {
        pending = null;
        GetNode<Control>("%Confirmation").Hide();
        GetNode<Control>("%Overlay").ProcessMode = ProcessModeEnum.Inherit;
        if (!InLedger) GetNode<Control>("Bounds").ProcessMode = ProcessModeEnum.Inherit;
    }

    /// <summary>翻页无需等动画结束，Esc 逐层退出。</summary>
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!IsVisibleInTree() || input is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.Escape)
        {
            if (InPrompt) DismissPrompt();
            else if (InLedger) CloseLedger();
            else ReturnToMap?.Invoke(null);
        }
        else if (!InPrompt && !InLedger && key.Keycode == Key.Pageup && page > 0) ChangePage(page - 1);
        else if (!InPrompt && !InLedger && key.Keycode == Key.Pagedown) ChangePage((page + 1) % PageCount);
        else return;
        GetViewport().SetInputAsHandled();
    }
}
