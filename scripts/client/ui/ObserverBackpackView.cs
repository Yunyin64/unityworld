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
    private Node2D ringMask = null!, ring = null!;
    private ObserverManaAuraLayer auras = null!;
    private NpcSnapshot? _npc;
    private ObserverArtCatalog? _art;
    internal BackpackView Board { get; private set; } = null!;
    private BackpackPiece[] pieces = [];
    private BackpackSnapshot? scan;
    private float fromPhase, targetPhase, phase, elapsed = 1;
    private double playbackSpeed = 1;
    // 逐行和逐列在各自的有效格内取同一条光带。
    private readonly GradientTexture1D beam = GD.Load<GradientTexture1D>("res://assets/presentation/materials/arena/sweep.tres");
    private readonly Dictionary<int, float> _flashes = new();
    private readonly HashSet<int> _hidden = new();
    internal BackpackHexGrid Grid => Board.Grid;

    private BackpackHexGrid FitGrid() => _npc?.Backpack is { } pack
        ? BackpackHexGrid.Fit(new Rect2(Vector2.Zero, Board.Size), pack.Width, pack.Height, pack.MainOrigin.Y)
        : default;

    /// <summary>本轮正在显示的位置，跟随实际非空批数。</summary>
    public float ScanLineFraction => scan == null ? 0 : phase / scan.BatchCount;
    /// <summary>当前正在展示的角色。</summary>
    public int? NpcId => _npc?.Id;

    /// <summary>附加实时表现层。修炼沿用准备时的盘面，不替换背包节点。</summary>
    public void Configure(ObserverArtCatalog art, BackpackView? surface = null)
    {
        _art = art;
        Board = surface ?? GetNode<BackpackView>("BoardSurface");
        Board.Configure(art, FitGrid);
        Board.CellHint = CellHint;
        Board.DrawOverlay += DrawDust;
        Board.GridChanged += RealignEffects;
        auras = GetNode<ObserverManaAuraLayer>("ManaAuras");
        foreground = GetNode<Node2D>("ManaAndScan");
        foreground.TextureRepeat = TextureRepeatEnum.Disabled;
        foreground.Draw += DrawManaAndScan;
        ringMask = foreground.GetNode<Node2D>("RingMask");
        ring = ringMask.GetNode<Node2D>("Ring");
        ringMask.Draw += DrawRingMask;
        ring.Draw += DrawRing;
    }

    // 调整尺寸和玩家缩放都要重定位格上的光、残影与扫线。
    private void RealignEffects()
    {
        if (_npc == null) return;
        auras.Align(Grid);
        SetRemovals(dissolves.Keys.ToArray());
        ringMask.QueueRedraw();
        foreground.QueueRedraw();
        if (ringMask.Visible) ring.QueueRedraw();
    }

    /// <summary>卡面消费局部表现状态；扫描时钟独立读取最新已提交快照，不等待动画。</summary>
    public void Submit(NpcSnapshot npc, int ticksPerBatch, bool playing, BackpackSnapshot? liveScan = null, int battleSeed = 0,
        int tick = 0, double speed = 1)
    {
        playbackSpeed = playing ? speed : 0;
        if (_npc?.Id != npc.Id) Clear();
        var next = liveScan ?? npc.Backpack;
        // 播放时扩圈可以平滑越过相邻批次。换轮、单步换批和整批充能直接对齐已提交的位置。
        float progress = next.BatchIndex + (float)(next.ScanProgress / ticksPerBatch);
        bool outward = next.ScanMode == BackpackScanMode.Outward;
        if (scan == null || scan.ScanMode != next.ScanMode || scan.Round != next.Round ||
            (!playing && progress != targetPhase) ||
            (scan.BatchIndex != next.BatchIndex && (!outward || progress - targetPhase >= 1)))
        {
            phase = fromPhase = targetPhase = progress;
            elapsed = 1;
        }
        else if (progress != targetPhase)
        {
            fromPhase = phase;
            targetPhase = progress;
            elapsed = 0;
        }
        ringMask.Visible = outward;
        if (outward && (scan == null || scan.BatchIndex != next.BatchIndex || scan.ScanMode != next.ScanMode || !ReferenceEquals(_npc, npc)))
            ringMask.QueueRedraw();
        scan = next;
        // 同名参战者可能仅因显示名而复制外层快照，卡牌与背包未换时沿用原投影。
        bool changed = !ReferenceEquals(_npc?.Cards, npc.Cards) || !ReferenceEquals(_npc?.Backpack, npc.Backpack);
        _npc = npc;
        if (changed) PresentCards(npc);
        auras.Submit(npc, _art!, battleSeed, tick, playing, speed);
        Board.QueueRedraw();
    }

    /// <summary>目标为空时立即清除盘面、光效与旧卡提示。</summary>
    internal void Clear()
    {
        if (_npc == null) return;
        SetRemovals(Array.Empty<PresentationCue>());
        _npc = null;
        pieces = [];
        Board.ResetBoard();
        scan = null;
        ringMask.Hide();
        phase = fromPhase = targetPhase = 0;
        _flashes.Clear();
        _hidden.Clear();
        auras.Clear();
        foreground.QueueRedraw();
    }

    private void PresentCards(NpcSnapshot npc)
    {
        var pack = npc.Backpack;
        var field = pack.ValidCells.Select(cell => new BackpackCell(cell.X, cell.Y)
        {
            IsExpansionCell = pack.ExpansionCells?.Contains(cell) == true,
            IsEquipCell = pack.EquipmentCells?.Contains(cell) == true
        }).ToArray();
        pieces = npc.Cards.Where(card => card.Cells.Count > 0).Select(card =>
            new BackpackPiece($"{npc.Id}/{card.Id}", card.Cells.Select(c => new BackpackCell(c.X, c.Y)).ToArray(),
                BackpackFace.From(card), () => CardData(npc, card, _art!))
            {
                Hidden = _hidden.Contains(card.Id),
                Flash = _flashes.GetValueOrDefault(card.Id)
            }).ToArray();
        Board.Present(field, pieces);
    }

    /// <summary>飞走的牌暂时不接受命中；施放闪光跟随对应实例。</summary>
    public void SetEffects(IEnumerable<KeyValuePair<int, float>> flashes, IEnumerable<int> hidden)
    {
        _flashes.Clear();
        foreach (var item in flashes) _flashes[item.Key] = item.Value;
        bool changed = !_hidden.SetEquals(hidden);
        if (changed)
        {
            _hidden.Clear();
            _hidden.UnionWith(hidden);
        }
        foreach (var piece in pieces)
        {
            int id = piece.Face.Live!.Id;
            piece.Hidden = _hidden.Contains(id);
            piece.Flash = _flashes.GetValueOrDefault(id);
        }
        if (changed)
        {
            Board.RefreshHover();
            ringMask.QueueRedraw();
        }
        Board.QueueRedraw();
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
        var cellSize = Grid.CellSize;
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
    private Rect2 ResourceBounds(int x, int y, Vector2 cellSize, bool dust, bool covered)
    {
        var center = CellCenter(x, y);
        if (dust && covered) center += cellSize * .18f;
        var size = dust ? Vector2.One * Math.Min(cellSize.X, cellSize.Y) * (covered ? 0.38f : 0.64f) : cellSize * 0.64f;
        return new Rect2(center - size / 2, size);
    }

    public override void _Process(double delta)
    {
        if (elapsed >= 1 || scan == null || playbackSpeed == 0) return;
        elapsed = Math.Min(1, elapsed + (float)(delta * playbackSpeed * BattleObserverSession.TicksPerSecond));
        phase = elapsed == 1 ? targetPhase : Mathf.Lerp(fromPhase, targetPhase, elapsed);
        foreground.QueueRedraw();
        if (ringMask.Visible) ring.QueueRedraw();
    }

    public Vector2 CellCenter(int x, int y) => Grid.Center(new(x, y));

    public Rect2 CardBounds(IReadOnlyList<CellSnapshot> cells) => CardCells(cells).Aggregate((a, b) => a.Merge(b));

    public IReadOnlyList<Rect2> CardCells(IReadOnlyList<CellSnapshot> cells)
    {
        var grid = Grid;
        return cells.Select(c => grid.Box(new(c.X, c.Y))).ToArray();
    }

    private string CellHint(BackpackCell cell)
    {
        if (_npc == null) return "";
        var at = new CellSnapshot(cell.X, cell.Y);
        var pack = _npc.Backpack;
        if (!pack.ValidCells.Contains(at)) return "";
        var mana = pack.Mana.FirstOrDefault(m => m.X == cell.X && m.Y == cell.Y);
        string detail = mana != null ? $"　{ObserverArtCatalog.ElementName(mana.Element)}灵元 · 仍在原格"
            : pack.ManaDust.Contains(at) ? "　软尘 · 扫回此格或减灵抽中时消散" : "";
        return $"格 ({cell.X + 1}, {cell.Y + 1}){detail}";
    }

    // 只投影当前显示快照。短暂的释放和扫光不另存一份充能值。
    internal static CardTipData CardData(NpcSnapshot npc, CardSnapshot card, ObserverArtCatalog art)
    {
        string title = ObserverArtCatalog.CardName(card.Name, card.DefineId);
        var pack = npc.Backpack;
        var texture = art.Card(card.DefineId);
        var definition = CardDefineMgr.Instance?.Get(card.DefineId);
        var method = CultivationDefineMgr.Instance?.Get(card.DefineId);
        var tip = definition == null ? new CardTipData(title, "", texture)
            : CardTipData.Definition(definition, texture, art, card.Shape, method, PlayerLoadoutAttributes.RewardName,
                level: card.IsMain ? pack.MainGongFaLevel : 1, points: card.GongFaPoints);
        var costs = ObserverCardPainter.Costs(card);
        var keywords = card.Keywords ?? tip.Keywords;
        bool waiting = card.Phase == "Fulling" && keywords.Any(id => CardTipData.Keyword(id)?.UsesEventTrigger == true);
        var source = card.EquipmentId is int parentId && parentId != card.Id
            ? npc.Cards.FirstOrDefault(other => other.Id == parentId) : null;
        // 只使用画面当前时刻的实例关联，不从世界背包查出未来的招式和装备。
        string forms = card.EquipmentId == card.Id
            ? string.Join("、", npc.Cards.Where(other => other.Id != card.Id && other.EquipmentId == card.Id)
                .Select(other => ObserverArtCatalog.CardName(other.Name, other.DefineId))) : "";
        if (card.IsMain && method != null)
            tip = tip with
            {
                Layout = new BackpackLevelDefine
                {
                    Level = pack.MainGongFaLevel, Width = pack.Width, Height = pack.Height,
                    ValidCells = pack.ValidCells.Select(cell => new BackpackCell(cell.X, cell.Y)).ToList(),
                    MainCardCells = card.Cells.Select(c => new BackpackCell(c.X, c.Y)).ToList(),
                    ScanCenter = pack.ScanCenter is { } point ? new(point.X, point.Y) : null,
                    CellOverrides = pack.EquipmentCells?.Select(cell => new BackpackCellDefine
                        { X = cell.X, Y = cell.Y, IsEquipCell = true }).ToList() ?? []
                }
            };
        return tip with
        {
            Title = title, Shape = card.Shape, Assets = art, Keywords = keywords,
            GongFaStats = CardTipData.FormatGongFaStats(card.GongFaStats),
            MainRow = card.IsMain ? pack.MainOrigin.Y : 0,
            Mana = costs.Select(c => KeyValuePair.Create(c.Element, c.Required)).ToArray(),
            AssignedElements = card.AssignedElements,
            Stack = card.Stack, UseCount = card.UseCount,
            AmmoRemaining = card.AmmoRemaining, AmmoCapacity = card.AmmoCapacity,
            IsActive = card.Phase == "Active", IsFrozen = card.IsFrozen, IsWaiting = waiting && !card.IsFrozen,
            IsVital = card.IsVital, IsEquipped = card.IsEquipped, Equipment = card.Equipment,
            Forms = forms,
            Source = source == null ? "" : ObserverArtCatalog.CardName(source.Name, source.DefineId),
            Hint = waiting ? card.IsFrozen ? "满灵，冻结期间错过事件" : "等待新事件" : ""
        };
    }

    private void DrawDust()
    {
        if (_npc == null) return;
        var pack = _npc.Backpack;
        var grid = Grid;
        foreach (var cell in pack.ManaDust)
        {
            // 飞行开始前仍在显示旧灵元。尘只在其离格后可见；卡覆盖时用小角标。
            if (pack.Mana.Any(m => m.X == cell.X && m.Y == cell.Y)) continue;
            bool covered = _npc.Cards.Any(c => c.Cells.Contains(cell));
            Board.DrawTextureRect(DustIcon, ResourceBounds(cell.X, cell.Y, grid.CellSize, true, covered), false);
        }
        foreground.QueueRedraw();
        if (ringMask.Visible) ring.QueueRedraw();
    }

    // 有卡处只透过部分扫光，蓝白光带仍连续，不抹去费用和冻结字。
    private bool Covered(BackpackCell cell) => Board.Find(cell) != null;

    // 整个可用盘面共用一个遮罩。相邻格之间不裁线，空洞和已扫过的功法本体不受光。
    private void DrawRingMask()
    {
        if (scan == null) return;
        var grid = Grid;
        foreach (var batch in scan.ScanBatches)
        {
            if (batch.Number == 0 && scan.BatchIndex > 0) continue;
            foreach (var cell in batch.Cells)
                grid.Draw(ringMask, cell, new Color(Colors.White, Covered(cell) ? .35f : 1f));
        }
    }

    private void DrawRing()
    {
        if (scan?.ScanCenter is not { } center || phase <= 0) return;
        var grid = Grid;
        var origin = grid.Center(new(center.X, center.Y));
        // 两圈共用同一条分界线。整圈只有一个半径，格子的结算先后不参与绘制。
        int index = Math.Min((int)phase, scan.BatchCount - 1);
        // 圈间取两排格心的中线。初次离开本体时，六边形的水平边刚好越过圆心格的尖顶。
        float Boundary(int i) => i == 0 ? 0 : i == scan.BatchCount ? scan.ScanBatches[^1].Number + .5f
            : Math.Max(grid.Radius / grid.RowStep, scan.ScanBatches[i].Number - .5f);
        float radius = Mathf.Lerp(Boundary(index), Boundary(index + 1), phase - index);
        float r = grid.Width * radius, x = r * .5f, y = grid.RowStep * radius;
        Vector2[] outline = [origin + new Vector2(r, 0), origin + new Vector2(x, y), origin + new Vector2(-x, y),
            origin - new Vector2(r, 0), origin - new Vector2(x, y), origin + new Vector2(x, -y), origin + new Vector2(r, 0)];
        for (int i = 6; i > 0; i--)
            ring.DrawPolyline(outline, new Color(UiPalette.Get("sweep.aura"), .09f), grid.Width * .09f * i, true);
        ring.DrawPolyline(outline, new Color(UiPalette.Get("sweep.rim"), .90f), grid.Width * .12f, true);
        ring.DrawPolyline(outline, UiPalette.Get("sweep.tip"), grid.Width * .045f, true);
    }

    private void DrawManaAndScan()
    {
        if (_npc == null || _art == null || scan == null) return;
        var grid = Grid;
        var batch = scan.ScanBatches[scan.BatchIndex];
        var cells = batch.Cells;
        float progress = Mathf.Clamp(phase - scan.BatchIndex, 0, 1);
        float glow = 1 - Math.Abs(2 * progress - 1);
        foreach (var mana in _npc.Backpack.Mana)
            DrawMana(mana, grid.Width, grid.CellSize.Y, cells.Contains(new(mana.X, mana.Y)) ? glow : 0);

        bool body = batch.Mode == BackpackScanMode.Outward && batch.Number == 0;
        if (body)
        {
            foreach (var cell in cells)
                grid.Draw(foreground, cell, new Color(UiPalette.Get("sweep.cell"), .08f + .13f * glow));
        }
        else if (batch.Mode != BackpackScanMode.Outward)
        {
            bool row = batch.Mode == BackpackScanMode.TopDown;
            var direction = row ? Vector2.Down : Vector2.Right;
            float distance = (progress - .5f) * (row ? grid.RowStep : grid.Width);
            foreach (var cell in cells)
            {
                var middle = grid.Center(cell);
                var points = BackpackHexGrid.Corners(grid.Box(cell));
                var uv = new Vector2[6];
                for (int i = 0; i < points.Length; i++)
                    uv[i] = new(.5f + ((points[i] - middle).Dot(direction) - distance) / (grid.Width * .75f), .5f);
                foreground.DrawColoredPolygon(points, new Color(Colors.White, Covered(cell) ? .35f : 1f), uv, beam);
            }
        }

        // 起点标记只说明格序。箭头指向行内右方、列内下方或当前圈的顺时针切线。
        var first = grid.Center(cells[0]);
        var origin = scan.ScanCenter is { } center ? grid.Center(new(center.X, center.Y)) : Vector2.Zero;
        var along = batch.Mode switch
        {
            BackpackScanMode.TopDown => Vector2.Right,
            BackpackScanMode.LeftToRight => Vector2.Down,
            _ when !body => (first - origin).Normalized().Rotated(Mathf.Pi / 2),
            _ => Vector2.Zero
        };
        bool occupied = Covered(cells[0]);
        float radius = Math.Min(grid.Width * (occupied ? .085f : .15f), 7);
        var mark = first + (occupied ? new Vector2(-.39f, .02f) : new Vector2(-.25f, .19f)) * grid.Width;
        foreground.DrawCircle(mark, radius, UiPalette.Get("sweep.position"), true, -1, true);
        foreground.DrawCircle(mark, radius, UiPalette.Get("sweep.direction"), false, 1.2f, true);
        if (cells.Count == 1 || body) foreground.DrawCircle(mark, radius * .43f, Colors.White);
        else
        {
            var axis = along * radius * .62f;
            var side = axis.Orthogonal() * .85f;
            foreground.DrawColoredPolygon([mark + axis, mark - axis * .65f + side, mark - axis * .65f - side], Colors.White);
        }
    }

    private void DrawMana(ManaSnapshot mana, float cw, float ch, float glow)
    {
        var center = CellCenter(mana.X, mana.Y);
        auras.SetScanLight(mana, glow);
        var color = _art!.ManaColor(mana.Element);
        var texture = _art!.Mana(mana.Element);
        var area = ResourceBounds(mana.X, mana.Y, new Vector2(cw, ch), false, false);
        if (texture != null) foreground.DrawTextureRect(texture, area, false, new Color(1 + glow * 0.4f, 1 + glow * 0.4f, 1 + glow * 0.4f));
        else
        {
            foreground.DrawCircle(center, Math.Min(cw, ch) * 0.25f, color);
            foreground.DrawString(GetThemeDefaultFont(), center + new Vector2(-cw * 0.3f, 6), ObserverArtCatalog.ElementName(mana.Element), HorizontalAlignment.Center, cw * 0.6f, 17, UiPalette.Get("text.primary"));
        }
    }
}
