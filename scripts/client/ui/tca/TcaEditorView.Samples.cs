using Godot;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;
using static Xianxia.Client.UI.Templates.TemplateEditorWidgets;

namespace Xianxia.Client.UI.Tca;

public partial class TcaEditorView
{
    private void RenderSamples()
    {
        Clear(sampleRows);
        sampleCount.Text = $"{samples.Count} 条";
        clearSamples.Disabled = samples.Count == 0 && !hasUnreadableSamples;
        if (samples.Count == 0) FlowText(sampleRows, "点「确定」保存第一条样本。", 16);
        var outcomeFont = new FontVariation { BaseFont = GetThemeDefaultFont(), VariationEmbolden = 0.7f };
        foreach (var sample in samples)
        {
            var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
            bool selected = sample.Id == selectedId;
            string variation = selected ? "SelectedKeyword" : "KeywordButton";
            panel.ThemeTypeVariation = selected ? "CurrentSample" : "Sample";
            sampleRows.AddChild(panel);
            var body = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass };
            body.AddThemeConstantOverride("separation", 5);
            panel.AddChild(body);
            var row = new HFlowContainer { Name = "SampleHeader", MouseFilter = MouseFilterEnum.Pass };
            row.AddThemeConstantOverride("h_separation", 6);
            row.AddThemeConstantOverride("v_separation", 4);
            body.AddChild(row);
            var name = new Button
            {
                Name = "Sample_" + sample.Id.ToString("N"), Text = sample.Card.DisplayName,
                TooltipText = sample.Card.DisplayName, CustomMinimumSize = new Vector2(104, 26), ClipText = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                ThemeTypeVariation = variation
            };
            name.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("fine"));
            row.AddChild(name);
            name.Pressed += () => Run(() => OpenSample(sample));
            panel.GuiInput += input =>
            {
                if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
                    Run(() => OpenSample(sample));
            };
            // 评分和输入框一起换行，给窄栏里的卡名留出完整一行。
            var scores = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
            scores.AddThemeConstantOverride("separation", 5);
            row.AddChild(scores);
            var score = FlowText(scores, $"当前 {FormatScore(sample.CurrentScore)}", 13, false);
            score.CustomMinimumSize = new Vector2(70, 28);
            score.ClipText = true;
            score.MouseFilter = MouseFilterEnum.Pass;
            score.TooltipText = score.Text;
            score.VerticalAlignment = VerticalAlignment.Center;
            var suggestionLabel = FlowText(scores, "建议分", 13, false);
            suggestionLabel.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            suggestionLabel.VerticalAlignment = VerticalAlignment.Center;
            var suggestion = new LineEdit
            {
                Name = "SuggestedScore", PlaceholderText = "—", CustomMinimumSize = new Vector2(52, 28),
                Alignment = HorizontalAlignment.Center, SizeFlagsVertical = SizeFlags.ShrinkCenter,
                Text = sample.SuggestedScore is double suggested ? FormatScore(suggested) : ""
            };
            suggestion.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("small"));
            suggestion.AddThemeConstantOverride("minimum_character_width", 2);
            scores.AddChild(suggestion);
            // 焦点离开也会触发保存。没有编辑时保留样本里的原始精度。
            string displayed = suggestion.Text;
            void SaveSuggestion() => Run(() =>
            {
                if (suggestion.Text == displayed) return;
                SetSuggestion(sample.Id, suggestion.Text);
                var saved = samples.FirstOrDefault(s => s.Id == sample.Id)?.SuggestedScore;
                displayed = saved.HasValue ? FormatScore(saved.Value) : "";
                suggestion.Text = displayed;
            });
            suggestion.TextSubmitted += _ => SaveSuggestion();
            suggestion.FocusExited += SaveSuggestion;

            AddSampleEffects(body, sample, outcomeFont);
        }
        UpdateAdopt();
    }

    private void ClearSamples()
    {
        int deleted = store.Clear(out var deleteErrors);
        var remaining = store.Load(out var loadErrors);
        samples.Clear();
        samples.AddRange(remaining);
        hasUnreadableSamples = loadErrors.Count > 0;
        if (selectedId.HasValue && !samples.Any(sample => sample.Id == selectedId))
        {
            selectedId = null;
            draftRevision++;
        }
        RenderSamples();

        if (deleteErrors.Count > 0)
            Notice(string.Join("\n", deleteErrors), true);
        else
            Notice($"已清空 {deleted} 个样本。");
    }

    private Vector2 SampleEffectMaximumSize()
    {
        float scrollbar = sampleScroll.GetVScrollBar().GetCombinedMinimumSize().X;
        float panelPadding = sampleScroll.GetThemeStylebox("panel").GetMinimumSize().X;
        float rowPadding = GetThemeStylebox("panel", "Sample").GetMinimumSize().X;
        return new Vector2(Math.Max(1, sampleScroll.Size.X - scrollbar - panelPadding - rowPadding), -1);
    }

    private void UpdateSampleEffectWidths()
    {
        // 用滚动区的宽度重新换行，旧正文宽度不能反过来撑开列表。
        var maximum = SampleEffectMaximumSize();
        foreach (var text in sampleRows.FindChildren("SampleEffectText", "RichTextLabel", true, false).OfType<RichTextLabel>())
            text.CustomMaximumSize = maximum;
    }

    private void AddSampleEffects(VBoxContainer body, TcaCardSample sample, Font outcomeFont)
    {
        var text = new RichTextLabel
        {
            Name = "SampleEffectText",
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMaximumSize = SampleEffectMaximumSize(),
            MouseFilter = MouseFilterEnum.Ignore
        };
        text.AddThemeColorOverride("default_color", GetThemeColor("font_color", "Label"));
        text.AddThemeFontOverride("bold_font", outcomeFont);
        text.AddThemeFontSizeOverride("normal_font_size", UiPalette.FontSize("small"));
        text.AddThemeFontSizeOverride("bold_font_size", UiPalette.FontSize("small"));
        body.AddChild(text);

        var savedParts = sample.Card.Desc.Split('\n');
        if (savedParts.Length != sample.Effects.Effects.Count || savedParts.Length != sample.OutcomeTexts?.Length)
        {
            text.AddText(sample.Card.Desc);
            return;
        }
        for (int index = 0; index < savedParts.Length; index++)
        {
            if (index > 0) text.AddText("\n");
            string savedPart = savedParts[index];
            string bodyText = savedPart.TrimEnd('。');
            string outcome = sample.OutcomeTexts[index];
            // 完整正文与加粗位置都取确认时的内容，刷新目录也能原样复查。
            if (outcome.Length == 0 || !bodyText.EndsWith(outcome, StringComparison.Ordinal))
            {
                text.AddText(savedPart);
                continue;
            }
            text.AddText(bodyText[..^outcome.Length]);
            text.PushBold();
            text.AddText(outcome);
            text.Pop();
            text.AddText(savedPart[bodyText.Length..]);
        }
    }

    private void SetSuggestion(Guid id, string text)
    {
        int index = samples.FindIndex(sample => sample.Id == id);
        if (index < 0) return;
        double? result = null;
        if (!string.IsNullOrWhiteSpace(text))
        {
            if ((!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value) &&
                !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) || !double.IsFinite(value))
                throw new InvalidDataException("建议分请填数字，留空表示未评价。");
            result = value;
        }
        if (result == samples[index].SuggestedScore) return;
        var changed = samples[index] with { SuggestedScore = result };
        store.Save(changed, replace: true);
        samples[index] = changed;
        Notice(result.HasValue ? $"建议分已保存 · {FormatScore(result.Value)}" : "建议分已清空。");
    }

    private void OpenSample(TcaCardSample sample)
    {
        ReloadCatalog();
        draftRevision++;
        selectedId = sample.Id;
        effects = effectMgr.Evaluate(TemplateJson.Clone(sample.Effects));
        card = TemplateJson.Clone(sample.Card);
        bool gongFa = card.Keywords.Contains("GongFa");
        cultivation = gongFa && sample.Cultivation != null ? TemplateJson.Clone(sample.Cultivation) : null;
        filterSize = null;
        // 样本保留原稿。当前卡形已不同或缺少扫法时，允许打开修正，但不可直接采用。
        string? problem = null;
        if (gongFa)
        {
            try
            {
                if (cultivation == null) throw new InvalidDataException("该样本缺少功法数据。");
                TemplateCardStore.PrepareNewCultivation(card, cultivation, catalog);
            }
            catch (Exception error) when (error is InvalidOperationException or InvalidDataException)
            {
                problem = error.Message;
            }
        }
        dirty = problem != null;
        RenderProperties();
        RenderEffects();
        RenderSamples();
        Notice(problem != null ? $"{problem} 请在右侧修正后点「确定」。"
            : effects.Complete ? $"已打开「{card.DisplayName}」。" : "模板或档位有改动，补齐槽位后可另存。", dirty);
    }

    private void ConfirmSample()
    {
        if (effects is not { Score: { } currentScore } || store == null) return;
        if (string.IsNullOrWhiteSpace(card.DisplayName))
        {
            Notice("请先填写卡牌名称。", true);
            if (propertyFields.FindChild("CardName", recursive: true, owned: false) is LineEdit nameField)
                nameField.CallDeferred(Control.MethodName.GrabFocus);
            return;
        }
        Guid id = Guid.NewGuid();
        var snapshot = TemplateJson.Clone(card);
        snapshot.ID = "tca_" + id.ToString("N");
        snapshot.DisplayName = snapshot.DisplayName.Trim();
        var (description, outcomeTexts) = TcaEffectText.Describe(effects, TcaCardProperties.UsesEventTrigger(snapshot, catalog));
        snapshot.Desc = description;
        TcaCardProperties.Prepare(snapshot, effects.Template, catalog);
        var sample = new TcaCardSample(id, DateTimeOffset.UtcNow, snapshot, TemplateJson.Clone(effects.Template),
            currentScore, null)
        {
            OutcomeTexts = outcomeTexts,
            Cultivation = snapshot.Keywords.Contains("GongFa")
                ? TemplateCardStore.PrepareNewCultivation(snapshot,
                    cultivation ?? throw new InvalidDataException("请填写功法数据。"), catalog)
                : null
        };
        store.Save(sample);
        draftRevision++;
        samples.Insert(0, sample);
        ShowVariants(false);
        selectedId = id;
        dirty = false;
        RenderSamples();
        Notice($"已保存「{snapshot.DisplayName}」。");
    }

    private void AdoptSample()
    {
        if (dirty || samples.FirstOrDefault(sample => sample.Id == selectedId) is not { } sample) return;
        CurrentBudget();
        bool saved = TcaSampleStore.Adopt(catalog, sample, AllowedTotals, equalCost);
        string destination = sample.Cultivation == null ? "NewCard.json" : "NewCard.json 和 NewGongFa.json";
        Notice(saved ? $"已将「{sample.Card.DisplayName}」写入 {destination}。" : $"「{sample.Card.DisplayName}」已采用。");
    }

    private void UpdateAdopt()
    {
        adopt.Disabled = !selectedId.HasValue || dirty || !withinBudget;
        adopt.TooltipText = !withinBudget ? "先补齐效果和成本，并解决超支。" : adopt.Disabled ? "先确定当前草稿，或从列表选中一个已存样本。"
            : "采用所选样本的卡牌定义。功法牌同时写入功法数据。";
    }
}
