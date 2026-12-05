using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using Xianxia.Client.Battle;

namespace Xianxia.Client.UI;

/// <summary>背包格与已提交显示态。飞行由独立效果层绘制，不比较快照猜事件。</summary>
public partial class ObserverBackpackView : Control
{
    /// <summary>实际尘格使用的静态图标。</summary>
    [Export] public Texture2D DustIcon { get; set; } = null!;
    /// <summary>软尘及格上灵元实际移除时共用的消散材质。</summary>
    [Export] public Shader DissolveShader { get; set; } = null!;
    private readonly Dictionary<PresentationCue, TextureRect> dissolves = new();
    private Node2D foreground = null!;
    private ObserverManaAuraLayer auras = null!;
    private NpcSnapshot? _npc;
    private ObserverArtCatalog? _art;
    private StyleBoxFlat? _cellStyle;
    private float _fromLine, _targetLine, _line, _elapsed = 1;
    private double playbackSpeed = 1;
    private int _scanRound = -1;
    private readonly Dictionary<int, float> _flashes = new();
    private readonly HashSet<int> _hidden = new();
    private Vector2? _hoverPosition;
    public float ScanLineFraction => _line;
    public int? NpcId => _npc?.Id;

    public void Configure(ObserverArtCatalog art, StyleBoxFlat? cellStyle = null)
    {
        _art = art;
        auras = GetNode<ObserverManaAuraLayer>("ManaAuras");
        foreground = GetNode<Node2D>("ManaAndScan");
        foreground.Draw += DrawManaAndScan;
        _cellStyle = cellStyle;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        MouseExited += () =>
        {
            _hoverPosition = null;
            DetailTips.Hide(this);
        };
    }

    /// <summary>卡面消费局部表现状态；扫描时钟独立读取最新已提交快照，不等待动画。</summary>
    public void Submit(NpcSnapshot npc, int ticksPerRow, bool playing, BackpackSnapshot? liveScan = null, int battleSeed = 0,
        int tick = 0, double speed = 1)
    {
        playbackSpeed = speed;
        var scan = liveScan ?? npc.Backpack;
        float next = (scan.Row + (float)(scan.ScanProgress / Math.Max(1, ticksPerRow))) / Math.Max(1, scan.Height);
        if (_npc?.Id != npc.Id)
        {
            _line = _fromLine = _targetLine = next;
            _scanRound = scan.Round;
            _elapsed = 1;
            auras.Clear();
        }
        if (Math.Abs(next - _targetLine) > 0.00001f || scan.Round != _scanRound)
        {
            _fromLine = _scanRound == scan.Round ? _line : 0;
            _targetLine = next;
            _elapsed = 0;
        }
        _scanRound = scan.Round;
        bool changed = !ReferenceEquals(_npc, npc);
        _npc = npc;
        auras.Submit(npc, _art!, battleSeed, tick, playing, speed);
        if (changed && _hoverPosition.HasValue) UpdateTip(_hoverPosition.Value);
        QueueRedraw();
    }

    /// <summary>目标为空时立即清除盘面、光效与旧卡提示。</summary>
    internal void Clear()
    {
        if (_npc == null) return;
        SetRemovals(Array.Empty<PresentationCue>());
        _npc = null;
        _scanRound = -1;
        _line = _fromLine = _targetLine = 0;
        _flashes.Clear();
        _hidden.Clear();
        auras.Clear();
        DetailTips.Hide(this);
        foreground.QueueRedraw();
        QueueRedraw();
    }

    /// <summary>暂停不取消短动画；扫描线同样收尾到本步位置。</summary>
    public void SetPlaying(bool playing) { }
    public void SetEffects(IEnumerable<KeyValuePair<int, float>> flashes, IEnumerable<int> hidden)
    {
        _flashes.Clear();
        foreach (var item in flashes) _flashes[item.Key] = item.Value;
        if (!_hidden.SetEquals(hidden))
        {
            _hidden.Clear();
            _hidden.UnionWith(hidden);
            if (_hoverPosition is { } point) UpdateTip(point);
        }
        QueueRedraw();
    }

    /// <summary>只为后端已提交的移除记录保留残影，由回放时间线控制寿命。</summary>
    internal void SetRemovals(IReadOnlyList<PresentationCue> active)
    {
        foreach (var old in dissolves.Keys.Where(c => !active.Contains(c) || c.Event.NpcId != NpcId).ToArray())
        {
            dissolves[old].Hide();
            dissolves[old].QueueFree();
            dissolves.Remove(old);
        }
        if (_npc == null) return;
        var cellSize = Size / new Vector2(_npc.Backpack.Width, _npc.Backpack.Height);
        foreach (var cue in active)
        {
            var fact = cue.Event;
            if (fact.NpcId != _npc.Id || fact.ManaRemoved is not { } removed) continue;
            bool dust = removed.Element == "Dust";
            if (!dissolves.TryGetValue(cue, out var icon))
            {
                var material = new ShaderMaterial { Shader = DissolveShader };
                material.SetShaderParameter("seed", (float)((fact.Sequence * 31 + fact.NpcId * 7L) & 65535));
                var texture = dust ? DustIcon : _art!.Mana(removed.Element);
                icon = new TextureRect { Texture = texture ?? DustIcon, Material = material,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore };
                if (texture == null) icon.SelfModulate = _art!.ManaColor(removed.Element);
                AddChild(icon);
                MoveChild(icon, foreground.GetIndex());
                dissolves.Add(cue, icon);
            }
            var bounds = ResourceBounds(removed.Cell.X, removed.Cell.Y, cellSize, dust, removed.CoveredByCard);
            icon.Position = bounds.Position;
            icon.Size = bounds.Size;
            ((ShaderMaterial)icon.Material).SetShaderParameter("progress", cue.Progress);
        }
    }

    // 静态图标和刚消散的第一帧使用同一位置，卡面上的尘从角标处散开。
    private static Rect2 ResourceBounds(int x, int y, Vector2 cellSize, bool dust, bool covered)
    {
        var center = (new Vector2(x, y) + Vector2.One * (dust && covered ? 0.78f : 0.5f)) * cellSize;
        var size = dust ? Vector2.One * Math.Min(cellSize.X, cellSize.Y) * (covered ? 0.38f : 0.64f) : cellSize * 0.64f;
        return new Rect2(center - size / 2, size);
    }

    public override void _Process(double delta)
    {
        if (_elapsed >= 0.095f || _npc == null) return;
        _elapsed += (float)(delta * playbackSpeed);
        _line = Mathf.Lerp(_fromLine, _targetLine, Mathf.Clamp(_elapsed / 0.095f, 0, 1));
        QueueRedraw();
    }

    public Vector2 CellCenter(int x, int y) => new((x + 0.5f) * Size.X / (_npc?.Backpack.Width ?? 5), (y + 0.5f) * Size.Y / (_npc?.Backpack.Height ?? 5));
    public Rect2 CardBounds(IReadOnlyList<CellSnapshot> cells)
    {
        float cw = Size.X / (_npc?.Backpack.Width ?? 5), ch = Size.Y / (_npc?.Backpack.Height ?? 5);
        if (cells.Count == 0) return new Rect2(Size / 2 - new Vector2(cw, ch) / 2, new Vector2(cw, ch));
        int x = cells.Min(c => c.X), y = cells.Min(c => c.Y);
        return new Rect2(x * cw + 2, y * ch + 2, (cells.Max(c => c.X) - x + 1) * cw - 4, (cells.Max(c => c.Y) - y + 1) * ch - 4);
    }
    public IReadOnlyList<Rect2> CardCells(IReadOnlyList<CellSnapshot> cells)
    {
        float cw = Size.X / (_npc?.Backpack.Width ?? 5), ch = Size.Y / (_npc?.Backpack.Height ?? 5);
        return cells.Select(c => new Rect2(c.X * cw + 2, c.Y * ch + 2, cw - 4, ch - 4)).ToArray();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseMotion motion) return;
        _hoverPosition = motion.Position;
        UpdateTip(motion.Position);
    }

    private void UpdateTip(Vector2 local)
    {
        if (_npc == null || Size.X <= 0 || Size.Y <= 0) { DetailTips.Hide(this); return; }
        int x = Mathf.FloorToInt(local.X / (Size.X / _npc.Backpack.Width));
        int y = Mathf.FloorToInt(local.Y / (Size.Y / _npc.Backpack.Height));
        var card = _npc.Cards.FirstOrDefault(c => !_hidden.Contains(c.Id) && c.Cells.Any(cell => cell.X == x && cell.Y == y));
        if (card != null)
        {
            TooltipText = "";
            string title = ObserverArtCatalog.CardName(card.Name, card.DefineId);
            var shape = card.Cells.Select(cell => new BackpackCell(cell.X, cell.Y)).ToArray();
            var art = _art?.Card(card.DefineId);
            var definition = CardDefineMgr.Instance?.Get(card.DefineId);
            var method = CultivationDefineMgr.Instance?.Get(card.DefineId);
            var tip = definition == null ? new CardTipData(title, "", art)
                : CardTipData.Definition(definition, art, _art, shape, method, PlayerLoadoutAttributes.RewardName,
                    points: card.GongFaPoints);
            var state = new List<string>();
            int cost = card.RequiredElements.Sum(element => element.Amount);
            if (cost > 0) state.Add($"点亮 {card.AssignedElements.Count}/{cost}");
            if (card.Phase == "Active") state.Add("已激活");
            if (card.IsFrozen) state.Add("冻结");
            if (card.AmmoRemaining is int ammo)
                state.Add(card.AmmoCapacity is int capacity ? $"弹药 {ammo}/{capacity}" : $"余弹 {ammo}");
            if (card.IsVital) state.Add("本命物");
            if (card.IsMain && method != null)
                tip = tip with
                {
                    Layout = new BackpackLevelDefine
                    {
                        Width = _npc.Backpack.Width, Height = _npc.Backpack.Height,
                        ValidCells = _npc.Backpack.ValidCells.Select(cell => new BackpackCell(cell.X, cell.Y)).ToList(),
                        MainCardCells = shape.ToList(),
                        CellOverrides = _npc.Backpack.EquipmentCells?.Select(cell => new BackpackCellDefine
                            { X = cell.X, Y = cell.Y, IsEquipCell = true }).ToList() ?? []
                    }
                };
            DetailTips.ShowCard(this, $"{_npc.Id}/{card.Id}", tip with
            {
                Title = title, Shape = shape, Assets = _art, Keywords = card.Keywords ?? tip.Keywords,
                Mana = card.RequiredElements.Select(element => new KeyValuePair<string, int>(element.Element, element.Amount)).ToArray(),
                State = string.Join("　", state),
                Equipment = card.Equipment is { } equip
                    ? $"{(card.IsEquipped ? "装备中　" : "")}攻击 {equip.Attack}　防御 {equip.Defend}　速度 {equip.Speed:g}"
                    : card.IsEquipped ? "装备中" : ""
            });
        }
        else
        {
            DetailTips.Hide(this);
            var mana = _npc.Backpack.Mana.FirstOrDefault(m => m.X == x && m.Y == y);
            string detail = mana != null ? $"{ObserverArtCatalog.ElementName(mana.Element)}灵元 · 仍在原格"
                : _npc.Backpack.ManaDust.Contains(new CellSnapshot(x, y)) ? "软尘 · 扫回此格或减灵抽中时消散" : "";
            TooltipText = $"格 ({x + 1}, {y + 1})" + (detail.Length == 0 ? "" : "\n" + detail);
        }
    }

    public override void _Draw()
    {
        if (_npc == null || _art == null) return;
        var pack = _npc.Backpack;
        float cw = Size.X / pack.Width, ch = Size.Y / pack.Height;
        for (int y = 0; y < pack.Height; y++)
        for (int x = 0; x < pack.Width; x++)
        {
            var rect = new Rect2(x * cw + 2, y * ch + 2, cw - 4, ch - 4);
            var cell = new CellSnapshot(x, y);
            bool valid = pack.ValidCells.Contains(cell);
            bool expansion = pack.ExpansionCells?.Contains(cell) == true;
            bool equipment = pack.EquipmentCells?.Contains(cell) == true;
            if (valid && _cellStyle != null) DrawStyleBox(_cellStyle, rect);
            else DrawRect(rect, valid ? new Color("d5cba8", 0.86f) : new Color("303c39", 0.7f));
            if (expansion || equipment)
            {
                var color = expansion ? new Color("69a998") : new Color("c89544");
                DrawRect(rect, new Color(color, .27f));
                DrawRect(rect.Grow(-2), color, false, 2);
            }
            if (!valid) DrawLine(rect.Position, rect.End, new Color("6d7062"), 1);
        }
        foreach (var card in _npc.Cards)
        {
            if (card.Cells.Count == 0 || _hidden.Contains(card.Id)) continue;
            ObserverCardPainter.Draw(this, _art, card, CardBounds(card.Cells), CardCells(card.Cells), flash: _flashes.GetValueOrDefault(card.Id));
        }
        foreach (var cell in pack.ManaDust)
        {
            // 飞行开始前仍在显示旧灵元。尘只在其离格后可见；卡覆盖时用小角标。
            if (pack.Mana.Any(m => m.X == cell.X && m.Y == cell.Y)) continue;
            bool covered = _npc.Cards.Any(c => c.Cells.Contains(cell));
            DrawTextureRect(DustIcon, ResourceBounds(cell.X, cell.Y, new Vector2(cw, ch), true, covered), false);
        }
        foreground.QueueRedraw();
    }

    private void DrawManaAndScan()
    {
        if (_npc == null || _art == null) return;
        var pack = _npc.Backpack;
        foreach (var mana in pack.Mana) DrawMana(mana, Size.X / pack.Width, Size.Y / pack.Height);
        float lineY = Mathf.Clamp(_line * Size.Y, 1, Size.Y - 1);
        for (int i = 7; i >= 1; i--)
            foreground.DrawRect(new Rect2(0, lineY - i * 1.7f, Size.X, i * 3.4f), new Color(0.2f, 0.66f, 1, 0.025f));
        foreground.DrawLine(new Vector2(0, lineY), new Vector2(Size.X, lineY), new Color("8bdbff"), 5);
        foreground.DrawLine(new Vector2(0, lineY), new Vector2(Size.X, lineY), new Color("f2feff"), 1.8f);
    }

    private void DrawMana(ManaSnapshot mana, float cw, float ch)
    {
        var center = CellCenter(mana.X, mana.Y);
        float glow = Mathf.Clamp(1 - Mathf.Abs(center.Y - _line * Size.Y) / (ch * 0.55f), 0, 1);
        var color = _art!.ManaColor(mana.Element);
        var texture = _art!.Mana(mana.Element);
        var area = ResourceBounds(mana.X, mana.Y, new Vector2(cw, ch), false, false);
        if (texture != null) foreground.DrawTextureRect(texture, area, false, new Color(1 + glow * 0.4f, 1 + glow * 0.4f, 1 + glow * 0.4f));
        else
        {
            foreground.DrawCircle(center, Math.Min(cw, ch) * 0.25f, color);
            foreground.DrawString(GetThemeDefaultFont(), center + new Vector2(-cw * 0.3f, 6), ObserverArtCatalog.ElementName(mana.Element), HorizontalAlignment.Center, cw * 0.6f, 17, new Color("1c363e"));
        }
    }
}
