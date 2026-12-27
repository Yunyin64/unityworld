using Godot;
using System.Collections.Generic;
using System.Linq;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>绑定场景中的人物、属性与状态控件，只消费已提交的显示快照。</summary>
internal sealed class ObserverActorPanel
{
    private readonly Label _name, _actorName, _status;
    private readonly ObserverDuelActor _actor;
    private readonly float _buffTop, _statusTop;
    public float PreferredLeft { get; }
    public Vector2 ActorSize { get; }
    private readonly HBoxContainer _buffList;
    private readonly ScrollContainer _buffScroll;
    private readonly Label[] _values;
    private readonly TextureRect portrait;
    private readonly Texture2D? malePortrait, femalePortrait, fixturePortrait;
    // 部分真实战斗修正没有实例 ID，同一 ID 也可能出现多条；序号只用于本页命中，不写入快照。
    private readonly record struct BuffKey(string? Id, string? Definition, int Ordinal);
    private readonly Dictionary<BuffKey, (TextureRect Icon, Label Stacks, BuffSnapshot Buff)> _buffRows = new();
    private IReadOnlyList<BuffSnapshot> _buffs = System.Array.Empty<BuffSnapshot>();
    public Marker2D HeadAnchor { get; }
    internal TextureRect Image { get; }
    internal ObserverManaDrawText DrawCost { get; }

    public ObserverActorPanel(ObserverDuelActor actor, Control stats, Texture2D? malePortrait, Texture2D? femalePortrait)
    {
        _actor = actor;
        PreferredLeft = actor.OffsetLeft;
        ActorSize = actor.Size;
        _name = stats.GetNode<Label>("Name");
        DrawCost = stats.GetNode<ObserverManaDrawText>("Mp/DrawCost");
        portrait = stats.GetNode<TextureRect>("Portrait");
        fixturePortrait = portrait.Texture;
        this.malePortrait = malePortrait;
        this.femalePortrait = femalePortrait;
        _actorName = actor.GetNode<Label>("Name");
        Image = actor.GetNode<TextureRect>("Image");
        HeadAnchor = actor.GetNode<Marker2D>("HeadAnchor");
        _status = actor.GetNode<Label>("Status");
        _buffScroll = actor.GetNode<ScrollContainer>("BuffScroll");
        _buffList = _buffScroll.GetNode<HBoxContainer>("Buffs");
        _buffTop = _buffScroll.Position.Y;
        _statusTop = _status.Position.Y;
        _values = new[] { "Hp", "Mp", "Sp", "Shield" }.Select(field => stats.GetNode<Label>($"{field}/Value")).ToArray();
        _name.Text = _actorName.Text = _status.Text = "";
        foreach (var label in _values) label.Text = "—";
        _buffScroll.Visible = false;
    }

    internal Texture2D? TextureFor(ObserverDuelStage.Pose pose) => _actor.TextureFor(pose, Image.Texture);

    /// <summary>保留人物本身大小，只在两列背包挤近时挪动人物和状态条。</summary>
    public void Arrange(float left, bool staggerStatus)
    {
        _actor.OffsetLeft = left;
        _actor.OffsetRight = left + ActorSize.X;
        _buffScroll.Position = new Vector2(_buffScroll.Position.X, _buffTop + (staggerStatus ? 40 : 0));
        _status.Position = new Vector2(_status.Position.X, _statusTop + (staggerStatus ? 40 : 0));
    }

    public void Submit(NpcSnapshot npc, bool playingDefeat = false)
    {
        string name = string.IsNullOrWhiteSpace(npc.Name) ? $"角色 {npc.Id}" : npc.Name;
        // 头像依据本人的骨架，旧纯值样例沿用场景头像。
        portrait.Texture = npc.Appearance?.Rig switch
        {
            "male" => malePortrait,
            "female" => femalePortrait,
            _ => npc.NpcType == null ? fixturePortrait : null
        };
        portrait.Visible = portrait.Texture != null;
        _name.Text = _actorName.Text = name;
        _actorName.Hide();
        _name.TooltipText = _actorName.TooltipText = name;
        _values[0].Text = Amount(npc.Hp, npc.HpMax);
        _values[1].Text = Amount(npc.Mp, npc.MpMax);
        _values[2].Text = Amount(npc.Sp, npc.SpMax);
        _values[3].Text = npc.Shield.ToString();
        foreach (var label in _values) label.TooltipText = npc.StatReadError ?? "当前值 / 当前上限；SP 为占用 / 角色上限，护盾无虚构上限。";
        _status.Text = npc.Buffs.Count != 0 || npc.Status == "Active" || playingDefeat && npc.Status == "Defeated"
            ? "" : npc.Status == "Defeated" ? "已败退" : npc.Status;
        _status.Visible = _status.Text.Length != 0;

        // 保留每个实例的命中控件，暂停时光标不动也能在状态移除当帧关闭详情。
        if (ReferenceEquals(_buffs, npc.Buffs) || _buffs.SequenceEqual(npc.Buffs)) return;
        _buffs = npc.Buffs;
        var identities = new Dictionary<(string? Id, string? Definition), int>();
        var current = new Dictionary<BuffKey, BuffSnapshot>();
        foreach (var buff in _buffs)
        {
            var identity = (buff.Id, buff.DefineId);
            int ordinal = identities.GetValueOrDefault(identity);
            identities[identity] = ordinal + 1;
            current.Add(new BuffKey(buff.Id, buff.DefineId, ordinal), buff);
        }
        // 重复标识减少时无法证明原先哪一个仍在。清掉这组旧命中目标，再按新快照逐条显示。
        var shortened = _buffRows.Keys.Where(k => k.Ordinal > 0 && !current.ContainsKey(k))
            .Select(k => (k.Id, k.Definition)).ToHashSet();
        foreach (var key in _buffRows.Keys.Where(k => !current.ContainsKey(k) || shortened.Contains((k.Id, k.Definition))).ToArray())
        {
            var icon = _buffRows[key].Icon;
            DetailTips.Hide(icon);
            _buffList.RemoveChild(icon);
            icon.QueueFree();
            _buffRows.Remove(key);
        }
        _buffScroll.Visible = _buffs.Count != 0;
        int index = 0;
        foreach (var (key, buff) in current)
        {
            if (!_buffRows.TryGetValue(key, out var row))
            {
                var icon = new TextureRect
                {
                    CustomMinimumSize = new Vector2(34, 34),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    Texture = ObserverArtCatalog.Buff(buff.DefineId),
                    MouseFilter = Control.MouseFilterEnum.Stop
                };
                // 角标只负责显示。指针移到数字上时，仍由同一个图标接收悬停。
                var stacks = new Label
                {
                    AnchorLeft = 1, AnchorTop = 1, AnchorRight = 1, AnchorBottom = 1,
                    OffsetLeft = -33, OffsetTop = -22, OffsetRight = -2, OffsetBottom = -2,
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                stacks.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("note"));
                stacks.AddThemeColorOverride("font_color", UiPalette.Get("battle.flash"));
                stacks.AddThemeColorOverride("font_outline_color", UiPalette.Get("battle.outline"));
                stacks.AddThemeConstantOverride("outline_size", 5);
                icon.AddChild(stacks);
                row = (icon, stacks, buff);
                icon.MouseEntered += () => ShowBuff(key);
                icon.MouseExited += () => DetailTips.Hide(icon);
                _buffList.AddChild(icon);
            }
            _buffRows[key] = (row.Icon, row.Stacks, buff);
            _buffList.MoveChild(row.Icon, index++);
            row.Stacks.Visible = buff.Stacks != 1;
            row.Stacks.Text = row.Stacks.Visible ? buff.Stacks.ToString() : "";
            if (row.Icon.GetViewport().GuiGetHoveredControl() == row.Icon) ShowBuff(key);
        }
    }

    /// <summary>清除上一目标的属性、状态和悬浮提示。</summary>
    internal void Clear()
    {
        _name.Text = _actorName.Text = _status.Text = "";
        portrait.Texture = null;
        portrait.Hide();
        _name.TooltipText = _actorName.TooltipText = "";
        foreach (var value in _values)
        {
            value.Text = "—";
            value.TooltipText = "";
        }
        _status.Hide();
        if (_buffRows.Count == 0) return;
        foreach (var row in _buffRows.Values)
        {
            DetailTips.Hide(row.Icon);
            _buffList.RemoveChild(row.Icon);
            row.Icon.QueueFree();
        }
        _buffRows.Clear();
        _buffs = System.Array.Empty<BuffSnapshot>();
        _buffScroll.Hide();
    }

    internal void SetStageLabelOpacity(float alpha)
    {
        _actor.Modulate = new Color(Colors.White, alpha);
        _actor.Visible = alpha > .01f;
    }

    private void ShowBuff(BuffKey key)
    {
        if (!_buffRows.TryGetValue(key, out var row)) return;
        var buff = row.Buff;
        var title = string.IsNullOrWhiteSpace(buff.Name) || buff.Name == buff.DefineId ? "状态" : buff.Name;
        // 带符号的修正直接显示在效果上，不把负数写成「×-5」。
        if (!buff.Desc.Contains("{SignedStacks}")) title += $" ×{buff.Stacks}";
        string text = buff.Desc.Replace("{Stacks}", buff.Stacks.ToString())
            .Replace("{SignedStacks}", buff.Stacks.ToString("+0;-0;0"));

        if (buff.RemainingRounds is int rounds)
            text += rounds == 1 ? "\n本轮结束时消失。" : $"\n剩余 {rounds} 轮（含本轮）。";
        if (buff.Duration > 0 && buff.ExpirePolicy is "TimeBased" or "TimeOrStack")
            text += $"\n剩余 {buff.RemainingTime / BattleObserverSession.TicksPerSecond:0.##} 秒。";
        else if (buff.RemainingRounds == null && buff.DefineId?.StartsWith("Element_", System.StringComparison.Ordinal) == true)
            text += "\n持续至战斗结束，可提前移除。";

        DetailTips.ShowBuff(row.Icon, key.Ordinal.ToString(), title, text.Trim(), row.Icon.Texture);
    }

    private static string Amount(int value, int? maximum) => maximum.HasValue ? $"{value}/{maximum.Value}" : $"{value}/?";
}
