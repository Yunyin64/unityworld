using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;
using Xianxia.Client.UI.Templates;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Tca;

/// <summary>游戏内的 TCA 制卡、参数编辑与样本工作台。</summary>
public partial class TcaEditorView : Control
{
    private static readonly Color Red = UiPalette.Get("status.error");
    private readonly Rng random = new();
    private readonly List<TcaCardSample> samples = [];
    private TcaSampleStore store = null!;
    private TcaEffectMgr effectMgr = null!;
    private bool ownsEffectMgr;
    private TemplateCatalog catalog = null!;
    private TcaEffectResult? effects;
    private CardDefine card = new() { Keywords = ["Active", "FaShu"] };
    private CultivationDefine? cultivation;
    private Guid? selectedId;
    private bool hasUnreadableSamples;
    private bool dirty;
    private ScrollContainer sampleScroll = null!;
    private VBoxContainer sampleRows = null!;
    private VBoxContainer slotRows = null!;
    private VBoxContainer propertyFields = null!;
    private Label sampleCount = null!;
    private Label effectText = null!;
    private Label total = null!;
    private Label status = null!;
    private Button confirm = null!;
    private Button adopt = null!;
    private Button clearSamples = null!;
    private StyleBox slotStyle = null!;

    /// <summary>读取项目中的定义与当前用户的制卡样本。</summary>
    public override void _Ready()
    {
        BindControls();
        ReloadAiSettings();
        store = new TcaSampleStore(ProjectSettings.GlobalizePath("user://Tca/Samples"));
        Run(() =>
        {
            effectMgr = TcaEffectMgr.Instance!;
            if (effectMgr == null)
            {
                effectMgr = new TcaEffectMgr(GameBootstrap.ResolveDataRoot());
                effectMgr.Init();
                ownsEffectMgr = true;
            }
            ReloadCatalog();
            samples.AddRange(store.Load(out var sampleErrors));
            hasUnreadableSamples = sampleErrors.Count > 0;
            try
            {
                var initial = effectMgr.DrawCost(random);
                card.SizeShape = initial.ShapeId;
                card.ManaCost = initial.Cost.ToManaCost();
                DrawEffects();
            }
            catch (System.IO.InvalidDataException error)
            {
                // 整个随机池权重为零时，仍允许手选成本、批量制卡和回选已存样本。
                RenderProperties();
                RenderSamples();
                RefreshBudget();
                Notice(error.Message, true);
            }
            if (sampleErrors.Count > 0) Notice(string.Join("\n", sampleErrors), true);
        });
    }

    /// <summary>冷开工具页时由本页释放玩法实例，世界宿主接管的实例由世界管理。</summary>
    public override void _ExitTree()
    {
        var pending = aiRequest;
        aiRequest = null;
        pending?.Cancel();
        if (ownsEffectMgr) effectMgr.End();
    }

    private void BindControls()
    {
        sampleScroll = GetNode<ScrollContainer>("%SampleScroll");
        sampleRows = GetNode<VBoxContainer>("%SampleRows");
        sampleScroll.Resized += UpdateSampleEffectWidths;
        slotRows = GetNode<VBoxContainer>("%SlotRows");
        propertyFields = GetNode<VBoxContainer>("%CardProperties");
        sampleCount = GetNode<Label>("%SampleCount");
        effectText = GetNode<Label>("%EffectText");
        total = GetNode<Label>("%TotalScore");
        status = GetNode<Label>("%WorkbenchStatus");
        confirm = GetNode<Button>("%ConfirmSample");
        adopt = GetNode<Button>("%AdoptCard");
        clearSamples = GetNode<Button>("%ClearSamples");
        slotStyle = GetNode<PanelContainer>("%Description").GetThemeStylebox("panel");
        BindAiControls();
        GetNode<Button>("%BatchSetup").Pressed += () => Run(OpenBatch);
        GetNode<Button>("%VariantToggle").Pressed += () => ShowVariants(!GetNode<ItemList>("%VariantList").Visible);
        GetNode<ItemList>("%VariantList").ItemSelected += index => Run(() => OpenVariant((int)index));

        adopt.Pressed += () => Run(AdoptSample);
        clearSamples.Pressed += () => Run(ClearSamples);
        confirm.Pressed += () => Run(ConfirmSample);
        GetNode<Button>("%BackHome").Pressed += GameBootstrap.OpenHome;
        GetNode<Button>("%DrawEffects").Pressed += () => Run(DrawEffects);
        GetNode<Button>("%ReloadTemplates").Pressed += () => Run(() =>
        {
            ReloadCatalog();
            ReloadAiSettings();
            if (effects == null) DrawEffects();
            else
            {
                effects = effectMgr.Evaluate(effects.Template);
                RenderProperties();
                RenderEffects();
            }
            Notice("已读取最新模板、权重和评分。");
        });
    }

    private void ReloadCatalog()
    {
        string root = GameBootstrap.ResolveDataRoot();
        catalog = TemplateCatalog.Load(root, GameBootstrap.Assets.Appearance(root));
        draftRevision++;
    }

    private void DrawEffects()
    {
        var budget = CurrentBudget();
        if (!CardSystemKeyword.TryGetMain(card.Keywords, catalog.GetKeyword, out var main, out var error))
            throw new InvalidOperationException(error);
        effects = effectMgr.Draw(1, random, budget.Total, catalog.GetKeyword(main))[0];
        draftRevision++;
        selectedId = null;
        dirty = true;
        TcaCardProperties.AddFieldAuraKeyword(card, effects.Template, catalog);
        RenderProperties();
        RenderEffects();
        RenderSamples();
        Notice("");
    }

    private void RenderProperties()
    {
        Clear(propertyFields);
        var syncCost = RenderCostControls();
        propertyFields.AddChild(new HSeparator());
        CardAuthoringFields.AddName(propertyFields, card, MarkEdited);
        var cultivationFields = new VBoxContainer { Name = "CultivationFields" };
        void RenderCultivation()
        {
            Clear(cultivationFields);
            cultivationFields.Visible = card.Keywords.Contains("GongFa");
            if (!cultivationFields.Visible) return;
            cultivation ??= CultivationAuthoringFields.CreateDraft();
            cultivationFields.AddChild(new HSeparator());
            CultivationAuthoringFields.Add(cultivationFields, catalog, card, cultivation, null, MarkPropertiesEdited, refreshed =>
            {
                catalog = refreshed;
                RenderProperties();
            });
        }
        CardAuthoringFields.AddProperties(propertyFields, catalog, card, () => { syncCost(); MarkPropertiesEdited(); },
            () => { RenderCultivation(); RenderEffects(); });
        propertyFields.AddChild(cultivationFields);
        RenderCultivation();
    }

    private void MarkPropertiesEdited()
    {
        MarkEdited();
        RefreshBudget();
    }

    private void MarkEdited()
    {
        draftRevision++;
        dirty = true;
        UpdateAdopt();
    }

    private void RenderEffects()
    {
        if (effects == null) return;
        Clear(slotRows);
        bool eventActivation = TcaCardProperties.UsesEventTrigger(card, catalog);
        var grid = new GridContainer { Name = "EffectSlots", Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 6);
        slotRows.AddChild(grid);
        for (int stage = 0; stage < effects.Template.Effects.Count; stage++)
        {
            var segment = effects.Template.Effects[stage].Slots;
            string mode = string.Join(" → ", segment.Select(slot => slot.Kind));
            // 标题横跨本段，文字长度不参与槽列宽的计算。
            var heading = new Control { CustomMinimumSize = new Vector2(0, 18), MouseFilter = MouseFilterEnum.Ignore };
            grid.AddChild(heading);
            string role = segment.Count > 0 && segment[0].Kind == APIType.Trigger
                ? eventActivation ? "整卡发动" : "本段触发"
                : $"第 {stage + 1} 条";
            var title = FlowText(heading, $"{role} · {mode}", 15, false);
            title.CustomMinimumSize = new Vector2(0, 18);
            grid.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore });
            grid.AddChild(new Control { MouseFilter = MouseFilterEnum.Ignore });

            for (int index = 0; index < segment.Count; index++) RenderSlot(grid, stage, index);
            // 同一张网格为两段计算列宽。槽少的那段在右侧补空格。
            for (int index = segment.Count; index < grid.Columns; index++)
                grid.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        }
        var issue = eventActivation ? TcaEffectMgr.EventActivationIssue(effects.Template) : null;
        effectText.Text = issue ?? TcaEffectText.Describe(effects, eventActivation).Description;
        effectText.TooltipText = effectText.Text;
        bool complete = effects.Complete;
        total.Text = effects.Score.HasValue ? FormatScore(effects.Score.Value) : "—";
        total.TooltipText = complete ? $"当前总分 {total.Text}" : "有槽位待填";
        confirm.Disabled = !complete || issue != null;
        RefreshBudget();
        RefreshAiInput();
    }

    private void RenderSlot(GridContainer grid, int stage, int index)
    {
        var slot = effects!.Template.Effects[stage].Slots[index];
        var result = effects.SlotResults[stage][index];
        string typeName = slot.Kind.ToString();
        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, 104),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        frame.AddThemeStyleboxOverride("panel", slotStyle);
        grid.AddChild(frame);
        var node = new VBoxContainer();
        node.AddThemeConstantOverride("separation", 3);
        frame.AddChild(node);

        var toolbar = new HBoxContainer();
        toolbar.AddThemeConstantOverride("separation", 4);
        node.AddChild(toolbar);
        bool activation = TcaCardProperties.UsesEventTrigger(card, catalog) &&
            effects.Template.Effects[stage].Slots[0].Kind == APIType.Trigger;
        var heading = FlowText(toolbar, activation && slot.Kind == APIType.Trigger ? "发动时机" :
            activation && slot.Kind == APIType.Condition ? "发动条件" : typeName, 14, false);
        heading.CustomMinimumSize = new Vector2(0, 21);
        heading.VerticalAlignment = VerticalAlignment.Center;

        bool hasCandidates = !result.TemplateChoices.IsEmpty;
        string pickTip = $"搜索相容的 {typeName} 模板";
        if (!string.IsNullOrWhiteSpace(result.Explain))
            pickTip += $"\n\n{result.Explain}";
        var pick = new Button
        {
            Name = $"Template{typeName}", Text = "换", Disabled = !hasCandidates,
            TooltipText = pickTip,
            CustomMinimumSize = new Vector2(29, 25), ThemeTypeVariation = "KeywordButton"
        };
        pick.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("note"));
        toolbar.AddChild(pick);
        pick.Pressed += () => Run(() => OpenTemplatePicker(pick, stage, index));

        var slotNotice = new Label
        {
            Visible = result.Message.Length > 0, Text = result.Message, AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        slotNotice.AddThemeColorOverride("font_color", Red);
        slotNotice.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("small"));
        var reroll = new Button
        {
            Name = $"Reroll{typeName}", Text = "重抽", TooltipText = "重抽此槽",
            CustomMinimumSize = new Vector2(43, 25)
        };
        reroll.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("note"));
        toolbar.AddChild(reroll);
        reroll.Pressed += () => Run(() => ReplaceSlot(stage, index));
        node.AddChild(slotNotice);
        if (slot.TemplateId.Length == 0) return;

        var sentence = new HFlowContainer { Name = "SlotSentence" };
        sentence.AddThemeConstantOverride("h_separation", 2);
        sentence.AddThemeConstantOverride("v_separation", 2);
        node.AddChild(sentence);
        var inSentence = new HashSet<string>();
        foreach (var (text, parameter) in TcaEffectText.TextParts(slot, result))
        {
            if (parameter != null)
            {
                inSentence.Add(parameter);
                ParameterPicker(sentence, stage, index, parameter);
                continue;
            }
            // 短文字片段可随槽宽换行，紧邻原句中的参数下拉。
            for (int offset = 0; offset < text.Length; offset += 7)
            {
                var literal = FlowText(sentence, text.Substring(offset, Math.Min(7, text.Length - offset)), 16, false);
                literal.CustomMinimumSize = new Vector2(0, 23);
                literal.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                literal.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            }
        }
        foreach (string parameter in result.ParameterChoices.Select(option => option.ParameterName).Distinct().Except(inSentence))
        {
            var extra = new HFlowContainer();
            node.AddChild(extra);
            var label = FlowText(extra, parameter, 14, false);
            label.CustomMinimumSize = new Vector2(0, 23);
            label.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            ParameterPicker(extra, stage, index, parameter);
        }
        string scoreText = result.NodeScore.HasValue ? $"{FormatScore(result.NodeScore.Value)} 分" : "待填";
        var summary = FlowText(node, $"节点 {scoreText}" +
            (result.Multiplier == 1 ? "" : $" · ×{FormatScore(result.Multiplier)}"), 13, false);
        summary.CustomMinimumSize = new Vector2(0, 16);
        summary.HorizontalAlignment = HorizontalAlignment.Right;
        summary.SizeFlagsVertical = SizeFlags.Expand | SizeFlags.ShrinkEnd;
    }

    private void ParameterPicker(Control parent, int stage, int index, string parameter)
    {
        var slot = effects!.Template.Effects[stage].Slots[index];
        var options = effects.SlotResults[stage][index].ParameterChoices.Where(option => option.ParameterName == parameter).ToArray();
        bool hasValue = slot.Parameters.TryGetValue(parameter, out var value);
        int current = hasValue ? Array.FindIndex(options, option => JsonNode.DeepEquals(JsonValue.Create(option.Value), JsonValue.Create(value))) : -1;
        var picker = new OptionButton
        {
            Name = "Value" + parameter, FitToLongestItem = false, ClipText = true,
            Disabled = options.Length == 0 || options[0].IsBound || options.Length == 1 && current >= 0
        };
        parent.AddChild(picker);
        picker.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("small"));
        picker.AddThemeStyleboxOverride("normal", GetThemeStylebox("normal", "KeywordButton"));
        picker.AddThemeStyleboxOverride("disabled", slotStyle);
        picker.AddThemeColorOverride("font_color", GetThemeColor("font_color", "Label"));
        picker.AddThemeColorOverride("font_disabled_color", GetThemeColor("font_color", "Label"));
        foreach (var option in options) picker.AddItem(TcaEffectText.ParameterText(option.Value, option.Label));
        if (current < 0)
        {
            picker.AddItem(hasValue ? value.ToString() : "待选择");
            picker.SetItemDisabled(picker.ItemCount - 1, true);
            current = picker.ItemCount - 1;
        }
        picker.Select(current);
        string currentText = picker.GetItemText(current);
        int width = (int)picker.GetThemeFont("font").GetStringSize(currentText, fontSize: UiPalette.FontSize("small")).X + 34;
        picker.CustomMinimumSize = new Vector2(Math.Clamp(width, 46, 123), 27);
        picker.TooltipText = currentText;
        picker.ItemSelected += choice => Run(() =>
        {
            var edited = TemplateJson.Clone(effects.Template);
            edited.Effects[stage].Slots[index].Parameters[parameter] = options[choice].Value;
            var result = effectMgr.Evaluate(edited);
            string reason = result.SlotResults[stage][index].Message;
            if (reason.Length > 0)
            {
                RenderEffects();
                Notice(reason, true);
                return;
            }
            effects = result;
            RefreshEditedEffects();
        });
    }

    private void ReplaceSlot(int stage, int index, string? templateId = null)
    {
        var before = effects!.Template;
        effects = effectMgr.DrawSlot(effects.Template, stage, index, random, templateId, CurrentBudget().Total);
        if (effects.Template != before) MarkEdited();
        RenderEffects();
        Notice("");
    }

    private void RefreshEditedEffects()
    {
        MarkEdited();
        RenderEffects();
        Notice("");
    }

    private static string FormatScore(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    private void Notice(string message, bool error = false)
    {
        status.Text = message;
        ((Control)status.GetParent()).Visible = !string.IsNullOrEmpty(message);
        status.AddThemeColorOverride("font_color", error ? UiPalette.Get("status.errorLight") : GetThemeColor("font_color", "Button"));
    }

    private void Run(Action operation)
    {
        try { operation(); }
        catch (Exception error)
        {
            Notice(error.Message, true);
            GD.PrintErr("[TCA] " + error);
        }
    }
}
