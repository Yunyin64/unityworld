using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using Xianxia.Client.Battle;
using Xianxia.Client.UI.Templates;

namespace Xianxia.Client.UI;

public partial class Recruitment
{
    internal static readonly string[] LightInks = [UiPalette.Hex("rank.neutral"), UiPalette.Hex("rank.common"), UiPalette.Hex("rank.uncommon"), UiPalette.Hex("rank.rare"), UiPalette.Hex("rank.epic"), UiPalette.Hex("rank.legend")];
    private static readonly string[] DarkInks = [UiPalette.Hex("rankInk.neutral"), UiPalette.Hex("rankInk.common"), UiPalette.Hex("rankInk.uncommon"), UiPalette.Hex("rankInk.rare"), UiPalette.Hex("rankInk.epic"), UiPalette.Hex("rankInk.legend")];
    private static readonly string[] Ranks = ["无阶", "白", "绿", "蓝", "紫", "红"];
    private static readonly string[] Attributes = ["QiXue", "TiPo", "QiGan", "LingJi", "ShenShi", "WuXing", "JiYuan", "MeiLi"];
    private static readonly string[] Affinities = ["AffinityJin", "AffinityMu", "AffinityShui", "AffinityHuo", "AffinityTu"];
    private static readonly string[] Elements = ["金", "木", "水", "火", "土"];
    private static readonly string[] ElementColors = [UiPalette.Hex("affinity.Jin"), UiPalette.Hex("affinity.Mu"), UiPalette.Hex("affinity.Shui"), UiPalette.Hex("affinity.Huo"), UiPalette.Hex("affinity.Tu")];
    private static readonly Color Ink = UiPalette.Get("text.primary");
    private static readonly Color Subtle = UiPalette.Get("text.muted");
    private FontVariation? affinityFace;

    internal static int Rarity(TraitDefine trait) => (int)trait.Numbers.GetValueOrDefault("Rarity");
    internal static string Sex(NpcTypes.Gender gender) => gender == NpcTypes.Gender.Female ? "女" : "男";

    // 按最终相对增幅挑出亮点。只比较本人的属性变化，避免用颜色或总分替玩家选人。
    internal static string Signature(TalentCandidate person)
    {
        var card = person.Traits.OrderByDescending(Rarity).SelectMany(t => t.Cards).FirstOrDefault();
        var changes = person.Traits.SelectMany(t => t.StatModifiers).Select(m => m.StatId).Distinct()
            .Select(key => (key, change: person.Stats[key] - person.BaseStats[key]))
            .Where(item => item.change != 0)
            .OrderByDescending(item => item.change > 0)
            .ThenByDescending(item => Math.Abs(item.change) / Math.Max(.01f, Math.Abs(person.BaseStats[item.key])));
        var highlights = new List<string>();
        if (card != null) highlights.Add($"《{CardDefineMgr.Instance.Get(card).DisplayName}》");
        foreach (var (key, change) in changes.Take(2 - highlights.Count))
        {
            string stat = DetailTips.TraitStatName(key).Replace("灵气亲和", "亲和");
            highlights.Add(key == "HpZeroRecoverRate" ? $"{stat} {person.Stats[key]:0%}" : $"{stat} {change:+0.##;-0.##;0}");
        }
        if (highlights.Count > 0) return string.Join("  ", highlights);
        string element = Affinities.MaxBy(id => person.Stats[id])!;
        return $"{DetailTips.TraitStatName(element)}  {person.Stats[element]:0.#}";
    }

    private static void ClearList(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private Label Write(Node parent, string text, Color ink, int size, bool wrap = false)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        if (wrap) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AddThemeFontSizeOverride("font_size", Size.X >= 1640 && Size.Y >= 890 ? size + 3 : size);
        label.AddThemeColorOverride("font_color", ink);
        parent.AddChild(label);
        return label;
    }

    private void Section(Control parent, string text)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        Write(row, text, Subtle, 21).AddThemeFontOverride("font", titleFace);
        var line = new Panel
        {
            CustomMinimumSize = new Vector2(0, 2), SelfModulate = new Color(UiPalette.Get("surface.edge"), .65f),
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        line.AddThemeStyleboxOverride("panel", GameBootstrap.Assets.UiStyle("recruitment_separator"));
        row.AddChild(line);
    }

    private void Describe(TalentCandidate person, Npc? actor)
    {
        DetailTips.ClearPinnedCards(this);
        var profile = GetNode<VBoxContainer>("%Profile");
        bool roomy = Size.X >= 1640 && Size.Y >= 890;
        profile.AddThemeConstantOverride("separation", roomy ? 12 : 9);
        ClearList(profile);
        GetNode<ScrollContainer>("%Details").ScrollVertical = 0;
        string name = actor?.GetName() ?? person.Name;
        var personality = person.Traits[0];
        ShowIdentity(profile, name, person, actor, roomy);
        Section(profile, "先天禀赋");
        var temperament = new HBoxContainer();
        temperament.AddThemeConstantOverride("separation", 12);
        profile.AddChild(temperament);
        TraitSeal(temperament, personality, "ProfilePersonality", person, actor);
        if (roomy && personality.Description.Length > 0)
            Write(temperament, personality.Description, Subtle, 15, true).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var gifts = person.Traits.Skip(1).OrderByDescending(Rarity).ToArray();
        if (gifts.Length == 0) Write(profile, "资质平常，尚无过人之处。", Subtle, 16, true);
        else
        {
            var traits = new HFlowContainer();
            traits.AddThemeConstantOverride("h_separation", 9);
            traits.AddThemeConstantOverride("v_separation", 9);
            profile.AddChild(traits);
            for (int i = 0; i < gifts.Length; i++) TraitSeal(traits, gifts[i], $"ProfileTrait{i}", person, actor);
        }
        var cards = gifts.SelectMany(t => t.Cards).ToArray();
        if (cards.Length > 0) Section(profile, "自通招式");
        for (int i = 0; i < cards.Length; i++) ShowCard(profile, cards[i], i);
        Section(profile, "资质");
        float Value(string id) => actor?.Stats.GetReadOnly(id) ?? person.Stats[id];
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", roomy ? 32 : 12);
        grid.AddThemeConstantOverride("v_separation", roomy ? 10 : 6);
        profile.AddChild(grid);
        foreach (var key in Attributes)
        {
            float final = Value(key);
            float delta = final - person.BaseStats[key];
            var color = delta > 0 ? UiPalette.Get("status.success") : delta < 0 ? UiPalette.Get("status.error") : Ink;
            var stat = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            grid.AddChild(stat);
            Write(stat, DetailTips.TraitStatName(key), Ink, 17).SizeFlagsHorizontal = SizeFlags.ExpandFill;
            Write(stat, $"{final:0.#}", color, 17);
            ShowSource(stat, key, person, final);
        }
        // 额外属性只列词条直接修正的项目，气血等推导出的上限变化不另占一行。
        var extras = person.Traits.SelectMany(t => t.StatModifiers).Select(m => m.StatId)
            .Except(Attributes).Except(Affinities);
        foreach (string key in extras)
        {
            string format = key == "HpZeroRecoverRate" ? "0.##%" : "0.##";
            float final = Value(key);
            var color = final > person.BaseStats[key] ? UiPalette.Get("status.success") : final < person.BaseStats[key] ? UiPalette.Get("status.error") : Ink;
            var label = Write(profile, $"{DetailTips.TraitStatName(key)}   {final.ToString(format)}", color, 16, true);
            ShowSource(label, key, person, final);
        }
        ShowAffinities(profile, person, Value, roomy);
        GetNode<Button>("%Recruit").Text = $"收{name}入门";
        GetNode<Button>("%InspectWorld").Text = $"随{name}入世";
    }

    private void ShowAffinities(Control profile, TalentCandidate person, Func<string, float> value, bool roomy)
    {
        Section(profile, "五行亲和");
        var values = Affinities.Select(value).ToArray();
        float total = values.Sum();
        string summary = $"五行合计 {total:0}\n" + string.Join("  ", values.Select((n, i) => $"{Elements[i]}{n:0}"));
        affinityFace ??= new FontVariation { BaseFont = GetThemeDefaultFont(), VariationEmbolden = .75f };
        var elements = new HFlowContainer();
        elements.AddThemeConstantOverride("h_separation", roomy ? 8 : 5);
        elements.AddThemeConstantOverride("v_separation", 8);
        profile.AddChild(elements);
        // 固定五行位置，只有最高两项标注占总量的比例。平手按金木水火土原序。
        var strongest = Enumerable.Range(0, values.Length).OrderByDescending(i => values[i]).Take(2).ToArray();
        for (int i = 0; i < values.Length; i++)
        {
            string key = Affinities[i];
            var cell = new VBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(roomy ? 90 : 70, 0)
            };
            elements.AddChild(cell);
            var ink = new Color(ElementColors[i]);
            var title = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            var amount = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
            cell.AddChild(title);
            cell.AddChild(amount);
            var icon = art.Mana(key["Affinity".Length..]);
            if (icon != null)
            {
                int size = roomy ? 26 : 21;
                title.AddChild(new TextureRect
                {
                    Texture = icon, MouseFilter = MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, CustomMinimumSize = new Vector2(size, size),
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
                });
            }
            Write(title, Elements[i], ink, 16);
            var number = Write(amount, $"{values[i]:0}", ink, roomy ? 19 : 16);
            if (strongest.Contains(i))
            {
                number.AddThemeFontOverride("font", affinityFace);
                float share = total > 0 ? values[i] / total : 0;
                Write(amount, $"| {share:0%}", Subtle, 13);
            }
            ShowSource(cell, key, person, values[i], summary);
        }
    }

    private void ShowIdentity(Control parent, string name, TalentCandidate person, Npc? actor, bool roomy)
    {
        // 近景和庭中立绘读取同一人物外观，底片裁掉脚下地面，便于辨认小件和发饰。
        int height = roomy ? 243 : 159;
        var portrait = new TextureRect
        {
            Texture = GameBootstrap.Assets.UiImage("recruitment.backdrop"),
            CustomMinimumSize = new Vector2(0, height), ClipContents = true,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        parent.AddChild(portrait);
        var preview = new TemplateSpinePreview
        {
            AnchorLeft = .5f, AnchorRight = .5f,
            OffsetLeft = -height * 1.30f, OffsetRight = height * 1.30f,
            OffsetTop = -height * .36f, OffsetBottom = height * 1.92f,
            MouseFilter = MouseFilterEnum.Ignore
        };
        portrait.AddChild(preview);
        preview.SetLook(BattleActorLook.FromData(actor?.AppearanceData ?? person.Appearance));
        var header = new HBoxContainer();
        parent.AddChild(header);
        var title = Write(header, name, Ink, 32);
        title.AddThemeFontOverride("font", titleFace);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        title.ClipText = true;
        Write(header, Sex(person.Gender), Ink, 17);
    }

    private void TraitSeal(Control parent, TraitDefine trait, string name, TalentCandidate person, Npc? actor)
    {
        var label = Write(parent, DetailTips.IsUnique(trait) ? $"唯一 · {trait.DisplayName}" : trait.DisplayName, Ink, 20);
        label.Name = name;
        label.AddThemeFontOverride("font", titleFace);
        StyleTrait(label, trait, false, person, actor);
    }

    // 两处名签采用同一种标记。只有纯减益用黑框，带卡或正负并存的词条保留原色。
    internal static void StyleTrait(Label label, TraitDefine trait, bool inSlot, TalentCandidate person, Npc? actor)
    {
        bool fromEra = actor == null ? person.BonusTraits.Contains(trait) : TalentMgr.Instance.IsBonus(actor, trait);
        DetailTips.BindTrait(label, trait, fromEra);
        bool personality = trait.Category == "personality";
        bool negative = trait.Cards.Count == 0 && trait.StatModifiers.Any(mod => mod.Value < 0)
            && trait.StatModifiers.All(mod => mod.Value <= 0);
        var ink = new Color(DarkInks[Rarity(trait)]);
        // 先在纸色上混出浅底，让深色庭院和左侧卷面上的词条颜色一致。
        var paper = UiPalette.Get("surface.paper");
        label.AddThemeColorOverride("font_color", personality ? UiPalette.Get("text.gold") : ink);
        // 版式由主题决定。每条词条只改动自己的稀有度色，不会污染公共资源。
        string variation = (inSlot ? "Slot" : "Detail") + (personality ? "Temperament" : negative ? "Penalty" : "Trait");
        label.ThemeTypeVariation = variation;
        if (personality) return;
        var frame = (StyleBoxTexture)label.GetThemeStylebox("normal", variation).Duplicate();
        // 负面标记和外边线已经画在对应的原件里，只给这一项叠加稀有度色。
        frame.ModulateColor = Colors.White.Lerp(paper.Lerp(ink, .58f), .14f);
        label.AddThemeStyleboxOverride("normal", frame);
    }

    private static void ShowSource(Control source, string key, TalentCandidate person, float final, string summary = "")
    {
        source.Name = "Stat" + key;
        source.MouseFilter = MouseFilterEnum.Pass;
        source.MouseEntered += () =>
        {
            string format = key == "HpZeroRecoverRate" ? "0.##%" : "0.##";
            string note = $"基础 {person.BaseStats[key].ToString(format)}";
            string formula = StatDefineMgr.Instance.Get(key)?.ExtraBase?.Trim() ?? "";
            // 上限既能被词条直接修改，也会跟随气血、气感、神识变化。
            string readable = formula;
            foreach (string stat in Attributes) readable = readable.Replace(stat, DetailTips.TraitStatName(stat));
            if (formula.Length > 0) note += $"　由{readable.Replace("*", "×")}计算";
            var values = new List<(string, Color)>();
            foreach (var trait in person.Traits)
            {
                foreach (var mod in trait.StatModifiers)
                {
                    if (mod.StatId != key && !formula.Contains(mod.StatId, StringComparison.Ordinal)) continue;
                    values.Add(($"{trait.DisplayName}　{DetailTips.TraitAmount(mod)}",
                        mod.Value < 0 ? UiPalette.Get("status.errorLight") : UiPalette.Get("status.successLight")));
                }
            }
            var info = new InfoTipData(DetailTips.TraitStatName(key), summary, $"当前 {final.ToString(format)}", note) { Values = values };
            DetailTips.ShowInfo(source, $"attribute/{key}", info);
        };
    }

    private void ShowCard(Control group, string cardId, int index)
    {
        var card = CardDefineMgr.Instance.Get(cardId);
        var tip = CardTipData.Definition(card, art.Card(cardId), art, card.GetShape(),
            CultivationDefineMgr.Instance.Get(cardId), PlayerLoadoutAttributes.RewardName) with
        {
            Keywords = card.Keywords.Select(ObserverArtCatalog.ContestName).ToArray()
        };
        var button = new Button
        {
            Name = $"ClickableCard{index}", Text = $"《{card.DisplayName}》    {tip.Shape.Count} SP",
            ClipText = true, MouseDefaultCursorShape = CursorShape.PointingHand,
            Icon = tip.Art, ExpandIcon = true, CustomMinimumSize = new Vector2(0, 42)
        };
        button.AddThemeConstantOverride("icon_max_width", 30);
        button.AddThemeFontSizeOverride("font_size", UiPalette.FontSize("body"));
        group.AddChild(button);
        button.MouseEntered += () => DetailTips.ShowCard(button, cardId, tip);
        button.Pressed += () => DetailTips.PinCard(this, cardId, tip);
    }
}
