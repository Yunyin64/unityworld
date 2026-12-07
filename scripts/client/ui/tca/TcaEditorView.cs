using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    private static readonly Color Red = new("903e34");
    private readonly Rng random = new();
    private readonly List<TcaCardSample> samples = [];
    private TcaSampleStore store = null!;
    private TcaComposer composer = null!;
    private TemplateCatalog catalog = null!;
    private TcaDraft? effects;
    private CardDefine card = new();
    private Guid? selectedId;
    private bool propertiesEdited;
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
    private StyleBox slotStyle = null!;

    /// <summary>读取项目中的定义与当前用户的制卡样本。</summary>
    public override void _Ready()
    {
        BindControls();
        store = new TcaSampleStore(ProjectSettings.GlobalizePath("user://Tca/Samples"));
        Run(() =>
        {
            ReloadCatalog();
            samples.AddRange(store.Load());
            DrawEffects();
        });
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
        slotStyle = GetNode<PanelContainer>("%Description").GetThemeStylebox("panel");

        adopt.AddThemeStyleboxOverride("normal", TemplateEditorSkin.Flat(Red, new Color("b7845e"), radius: 5));
        adopt.AddThemeStyleboxOverride("hover", TemplateEditorSkin.Flat(Red.Lightened(0.12f), new Color("daa77e"), radius: 5));
        adopt.AddThemeStyleboxOverride("pressed", TemplateEditorSkin.Flat(Red.Darkened(0.12f), new Color("b7845e"), radius: 5));
        adopt.AddThemeStyleboxOverride("disabled", TemplateEditorSkin.Flat(new Color("9a7566"), new Color("b78a72"), radius: 5));
        adopt.Pressed += () => Run(AdoptSample);
        confirm.Pressed += () => Run(ConfirmSample);
        GetNode<Button>("%BackHome").Pressed += GameBootstrap.OpenHome;
        GetNode<Button>("%DrawEffects").Pressed += () => Run(DrawEffects);
        GetNode<Button>("%ReloadTemplates").Pressed += () => Run(() =>
        {
            ReloadCatalog();
            if (effects == null) DrawEffects();
            else
            {
                RenderProperties();
                RenderEffects();
            }
            Notice("已读取最新模板、权重和评分。");
        });
    }

    private void ReloadCatalog()
    {
        string root = GameBootstrap.ResolveDataRoot();
        var nextComposer = TcaComposer.Load(root);
        var nextCatalog = TemplateCatalog.Load(root, GameBootstrap.Assets.Appearance(root));
        composer = nextComposer;
        catalog = nextCatalog;
    }

    private void DrawEffects()
    {
        if (composer == null) throw new InvalidOperationException("请先刷新模板。");
        effects = composer.Draw(random);
        selectedId = null;
        dirty = true;
        if (!propertiesEdited)
        {
            // 默认费用只为方便试玩，可以在右栏直接改。
            bool active = HasContest() || effects.Segments.Any(segment => segment[^1].Kind == "A" && segment[0].Kind != "T");
            card = new CardDefine { SizeShape = "1", Keywords = [active ? "Active" : "Passive"] };
            if (active) card.ManaCost.Add("None", 1);
            RenderProperties();
        }
        RenderEffects();
        RenderSamples();
        Notice("");
    }

    private void RenderProperties()
    {
        Clear(propertyFields);
        CardAuthoringFields.AddName(propertyFields, card, MarkPropertiesEdited);

        var shapes = catalog.Shapes.Where(shape => shape.Cells.Count > 0).ToArray();
        var shapePicker = new OptionButton { Name = "CardShape", FitToLongestItem = false };
        foreach (var shape in shapes) shapePicker.AddItem($"{DefinitionName(shape)} · {shape.Cells.Count} 格");
        shapePicker.Select(Array.FindIndex(shapes, shape => shape.ID == card.SizeShape));
        shapePicker.ItemSelected += index =>
        {
            card.SizeShape = shapes[index].ID;
            MarkPropertiesEdited();
        };
        CardAuthoringFields.Row(propertyFields, "形状", shapePicker);
        CardAuthoringFields.AddProperties(propertyFields, catalog, card, MarkPropertiesEdited);
    }

    private void MarkPropertiesEdited()
    {
        propertiesEdited = true;
        MarkEdited();
    }

    private void MarkEdited()
    {
        dirty = true;
        UpdateAdopt();
    }

    private void RenderEffects()
    {
        if (effects == null) return;
        Clear(slotRows);
        for (int stage = 0; stage < effects.Segments.Length; stage++)
        {
            var segment = effects.Segments[stage];
            string mode = string.Join('+', segment.Select(slot => slot.Kind));
            var heading = FlowText(slotRows, $"第 {stage + 1} 条 · {mode}", 15, false);
            heading.CustomMinimumSize = new Vector2(0, 18);
            var row = new HBoxContainer { Name = $"EffectSlots{stage + 1}", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 8);
            slotRows.AddChild(row);
            for (int index = 0; index < segment.Length; index++) RenderSlot(row, segment, index);
            // 两条效果沿同一列宽排放。槽少的那行将右侧留空。
            for (int index = segment.Length; index < 3; index++)
                row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        }
        effectText.Text = composer.Describe(effects);
        effectText.TooltipText = effectText.Text;
        bool complete = composer.IsComplete(effects);
        total.Text = complete ? FormatScore(composer.Score(effects)) : "—";
        total.TooltipText = complete ? $"当前总分 {total.Text}" : "有槽位待填";
        confirm.Disabled = !complete;
    }

    private void RenderSlot(HBoxContainer row, TcaSlot[] segment, int index)
    {
        var slot = segment[index];
        var template = composer.GetTemplate(slot);
        string typeName = TcaComposer.SlotName(slot.Kind);
        var frame = new PanelContainer
        {
            CustomMinimumSize = new Vector2(0, 104),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        frame.AddThemeStyleboxOverride("panel", slotStyle);
        row.AddChild(frame);
        var node = new VBoxContainer();
        node.AddThemeConstantOverride("separation", 3);
        frame.AddChild(node);

        var toolbar = new HBoxContainer();
        toolbar.AddThemeConstantOverride("separation", 4);
        node.AddChild(toolbar);
        var heading = FlowText(toolbar, $"{slot.Kind} · {typeName}", 14, false);
        heading.CustomMinimumSize = new Vector2(0, 21);
        heading.VerticalAlignment = VerticalAlignment.Center;

        bool hasCandidates = composer.Candidates(segment, index).Count > 0;
        var pick = new Button
        {
            Name = "Template" + slot.Kind, Text = "换", Disabled = !hasCandidates,
            TooltipText = $"搜索相容{typeName}",
            CustomMinimumSize = new Vector2(29, 25), ThemeTypeVariation = "KeywordButton"
        };
        pick.AddThemeFontSizeOverride("font_size", 13);
        toolbar.AddChild(pick);
        pick.Pressed += () => Run(() => OpenTemplatePicker(pick, segment, index));

        var slotNotice = new Label
        {
            Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        slotNotice.AddThemeColorOverride("font_color", Red);
        slotNotice.AddThemeFontSizeOverride("font_size", 14);
        var reroll = new Button
        {
            Name = "Reroll" + slot.Kind, Text = "重抽", TooltipText = "重抽此槽",
            CustomMinimumSize = new Vector2(43, 25)
        };
        reroll.AddThemeFontSizeOverride("font_size", 13);
        toolbar.AddChild(reroll);
        reroll.Pressed += () =>
        {
            if (!composer.Replace(segment, index, random))
            {
                slotNotice.Text = slot.TemplateId.Length > 0 ? $"没有其他相容{typeName}" : $"没有相容{typeName}";
                slotNotice.Show();
                return;
            }
            RefreshEditedEffects();
        };
        node.AddChild(slotNotice);
        if (template == null)
        {
            slotNotice.Text = hasCandidates ? "请选择一个模板" : $"没有相容{typeName}";
            slotNotice.Show();
            return;
        }

        var sentence = new HFlowContainer { Name = "SlotSentence" };
        sentence.AddThemeConstantOverride("h_separation", 2);
        sentence.AddThemeConstantOverride("v_separation", 2);
        node.AddChild(sentence);
        var inSentence = new HashSet<string>();
        foreach (var (text, parameter) in composer.TextParts(slot))
        {
            if (parameter != null && slot.Parameters.ContainsKey(parameter.Name))
            {
                inSentence.Add(parameter.Name);
                ParameterPicker(sentence, segment, index, parameter);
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
        foreach (var parameter in template.ParamDefs.Where(parameter => !inSentence.Contains(parameter.Name) &&
            slot.Parameters.ContainsKey(parameter.Name)))
        {
            var extra = new HFlowContainer();
            node.AddChild(extra);
            var label = FlowText(extra, parameter.Name, 14, false);
            label.CustomMinimumSize = new Vector2(0, 23);
            label.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            ParameterPicker(extra, segment, index, parameter);
        }
        var (score, multiplier) = composer.NodeScore(slot);
        var summary = FlowText(node, $"节点 {FormatScore(score)} 分" +
            (multiplier == 1 ? "" : $" · ×{FormatScore(multiplier)}"), 13, false);
        summary.CustomMinimumSize = new Vector2(0, 16);
        summary.HorizontalAlignment = HorizontalAlignment.Right;
        summary.SizeFlagsVertical = SizeFlags.Expand | SizeFlags.ShrinkEnd;
    }

    private void ParameterPicker(Control parent, TcaSlot[] segment, int index, TcaParameter parameter)
    {
        var slot = segment[index];
        var options = composer.ParameterChoices(segment, index, parameter).ToArray();
        var picker = new OptionButton
        {
            Name = "Value" + parameter.Name, FitToLongestItem = false, ClipText = true,
            Disabled = options.Length < 2
        };
        parent.AddChild(picker);
        picker.AddThemeFontSizeOverride("font_size", 14);
        picker.AddThemeStyleboxOverride("normal", GetThemeStylebox("normal", "KeywordButton"));
        picker.AddThemeStyleboxOverride("disabled", slotStyle);
        picker.AddThemeColorOverride("font_color", GetThemeColor("font_color", "Label"));
        picker.AddThemeColorOverride("font_disabled_color", GetThemeColor("font_color", "Label"));
        string[] titles = options.Select(value => composer.ParameterText(parameter, value)).ToArray();
        foreach (string text in titles) picker.AddItem(text);
        int current = Array.FindIndex(options, value => TcaComposer.SameValue(value, slot.Parameters[parameter.Name]));
        if (current < 0)
        {
            picker.AddItem(composer.ParameterText(parameter, slot.Parameters[parameter.Name]));
            picker.SetItemDisabled(picker.ItemCount - 1, true);
            current = picker.ItemCount - 1;
        }
        picker.Select(current);
        string currentText = picker.GetItemText(current);
        int width = (int)picker.GetThemeFont("font").GetStringSize(currentText, fontSize: 14).X + 34;
        picker.CustomMinimumSize = new Vector2(Math.Clamp(width, 46, 123), 27);
        picker.TooltipText = currentText;
        picker.ItemSelected += value =>
        {
            slot.Parameters[parameter.Name] = options[value];
            RefreshEditedEffects();
        };
    }

    private void RefreshEditedEffects()
    {
        MarkEdited();
        RenderEffects();
        Notice("");
    }

    private bool HasContest() => effects?.Segments.Any(segment => segment[^1].Kind == "Co") == true;

    private static string FormatScore(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    private void Notice(string message, bool error = false)
    {
        status.Text = message;
        ((Control)status.GetParent()).Visible = !string.IsNullOrEmpty(message);
        status.AddThemeColorOverride("font_color", error ? new Color("ffc6ab") : GetThemeColor("font_color", "Button"));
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
