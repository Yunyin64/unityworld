using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Battle;
using Xianxia.Client.Templates;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Templates;

/// <summary>显示当前模板的背包、主功法和人物外观。编辑请求交给持有草稿的宿主处理。</summary>
public partial class TemplateLoadoutPanel : VBoxContainer
{
    private TemplateBackpackView _backpack = null!;
    private Label _summary = null!, _actorName = null!;
    private TextureRect _actor = null!;
    private TemplateSpinePreview _spine = null!;
    private TemplateAppearancePanel _appearance = null!;
    private VBoxContainer _unplaced = null!;

    public event Action<string>? EntrySelected;
    public event Action<string>? UnplacedSelected;
    public event Action<string>? RemoveRequested;
    public event Action<string, int, int, BackpackRotation>? MoveRequested;
    public event Action<string, int, int, BackpackRotation>? AddRequested;
    internal event Action<string?, BattleActorLook>? AppearanceRequested;
    internal event Action? CopyForAppearanceRequested;

    public override void _Ready()
    {
        _backpack = GetNode<TemplateBackpackView>("%Backpack");
        _summary = GetNode<Label>("%PackSummary");
        _actorName = GetNode<Label>("%ActorName");
        _actor = GetNode<TextureRect>("%ActorImage");
        _spine = GetNode<TemplateSpinePreview>("%SpinePreview");
        _appearance = GetNode<TemplateAppearancePanel>("%Appearance");
        _appearance.Changed += (slot, look) => AppearanceRequested?.Invoke(slot, look);
        _appearance.DemoSelected += _spine.Preview;
        _appearance.CopyRequested += () => CopyForAppearanceRequested?.Invoke();
        _unplaced = GetNode<VBoxContainer>("%UnplacedEntries");

        // 网格、画像框等样例由场景组标记，美术可重命名或删除它们。实际背包按运行数据绘制。
        foreach (var sample in GetTree().GetNodesInGroup("template_layout_preview"))
        {
            if (!IsAncestorOf(sample)) continue;
            sample.GetParent().RemoveChild(sample);
            sample.QueueFree();
        }
        _summary.Text = _actorName.Text = "";
        _backpack.Selected += id => EntrySelected?.Invoke(id);
        _backpack.Removed += id => RemoveRequested?.Invoke(id);
        _backpack.MoveRequested += (id, x, y, rotation) => MoveRequested?.Invoke(id, x, y, rotation);
        _backpack.AddRequested += (id, x, y, rotation) => AddRequested?.Invoke(id, x, y, rotation);
    }

    internal TemplateBackpackView Backpack => _backpack;

    internal void SetAuthoringPreview(bool enabled, CardDefine? card, BackpackPosition? position, BackpackRotation rotation, TemplateValidationReport? report)
    {
        _backpack.SetAuthoringPreview(enabled, card, position, rotation, report);
        var help = GetNode<Label>("%Help");
        help.Visible = enabled || report?.Layout != null;
        help.Text = enabled
            ? "拖入形状 · 拖动中右键转 60°"
            : "拖动中右键转 60° · 右键取下";
    }

    public void SetPreview(TemplateCatalog catalog, TemplateDraft? draft, bool readOnly,
        string? selectedEntryId, IReadOnlyList<BackpackPosition> problemCells, Texture2D? actorTexture,
        BattleActorLook? look)
    {
        _backpack.Configure(catalog, draft, readOnly, selectedEntryId, problemCells);
        _actor.Texture = draft == null ? null : actorTexture;
        _actor.Visible = !_spine.SetLook(look);
        _appearance.Bind(_spine.Visible ? look : null, readOnly);
        _actorName.Text = draft == null ? "选择一个模板" : DefinitionName(draft.NpcFields);
        Clear(_unplaced);
        if (draft == null) return;
        // 当前目录换形后，失去全部落点的牌也要有可拖动的入口，原条目保留到重新摆放。
        NpcBackpackData? layout = null;
        try { layout = draft.GetLayout(catalog); }
        catch (InvalidOperationException) { /* 具体原因由模板预检展示。 */ }
        bool NeedsPosition(TemplateCardEntry entry)
        {
            if (entry.Position is not { } position) return true;
            if (layout == null || catalog.GetCard(entry.CardDefineId) is not { } card) return false;
            try
            {
                var shape = BackpackCoordinates.RotateShape(card, catalog.GetShape, entry.Rotation, out _);
                return BackpackCoordinates.GetCells(position, shape, layout.MainOrigin)
                    .Any(cell => !layout.Cells.ContainsKey((cell.X, cell.Y)));
            }
            catch (InvalidOperationException) { return true; }
        }
        foreach (var entry in draft.Entries.Where(NeedsPosition))
        {
            var card = catalog.GetCard(entry.CardDefineId);
            string id = entry.EntryId;
            string title = "未放置 · " + (card == null ? entry.CardDefineId : DefinitionName(card));
            var button = FlowButton(_unplaced, title, () => UnplacedSelected?.Invoke(id), height: 30);
            if (readOnly || card == null || CardLibraryQuery.UnavailableReason(card, catalog) != null) continue;
            // 未放置条目与格内实例共用 entry 载荷，目标背包沿用草稿的格形、占用与 SP 校验。
            button.SetDragForwarding(Callable.From<Vector2, Variant>(_ =>
            {
                var shape = card.GetShape(catalog.GetShape, out var expansion);
                return BackpackDragPreview.Start(button, new() { ["kind"] = "entry", ["id"] = id },
                    shape, expansion, entry.Rotation);
            }), default, default);
        }
    }

    public void SetSummary(TemplateValidationReport? report)
    {
        string path = report?.Path switch
        {
            PracticePath.Wu => "武修",
            PracticePath.Ling => "灵修",
            PracticePath.Hun => "魂修",
            _ => ""
        };
        _summary.Text = report?.Layout is { } layout
            ? $"{path}  {layout.ValidCells.Count} 格   SP {report.OccupiedSp}/{report.SpMax?.ToString("0.##") ?? "?"}".TrimStart()
            : "";
    }
}
