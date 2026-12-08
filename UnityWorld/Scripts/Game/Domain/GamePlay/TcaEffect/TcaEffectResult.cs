using System.Collections.Immutable;
using System.Text.Json;

namespace UnityWorld.Game.Domain
{
    /// <summary>一次抽取或复核的结果，包括草稿、相容候选与评分。</summary>
    public sealed class TcaEffectResult
    {
        /// <summary>本次结果对应的制卡草稿，编辑参数后可再次复核。</summary>
        public TcaTemplate Template { get; }

        /// <summary>所有槽已填完并通过拼装校验，整张卡已取得总分。</summary>
        public bool Complete => Score.HasValue;

        /// <summary>整份草稿的结构问题。槽位自身的问题随槽返回。</summary>
        public string? StructureIssue { get; }

        /// <summary>整张卡的当前总分，尚未完成时为空。</summary>
        public double? Score { get; }

        /// <summary>先按效果、再按槽位排列，两个下标与草稿一致。</summary>
        public ImmutableArray<ImmutableArray<TcaSlotResult>> SlotResults { get; }

        internal TcaEffectResult(TcaTemplate template, ImmutableArray<ImmutableArray<TcaSlotResult>> slotResults,
            string? structureIssue, double? score = null)
        {
            Template = template;
            StructureIssue = structureIssue;
            SlotResults = slotResults;

            if (slotResults.Length != template.Effects.Count)
                throw new ArgumentException("每条效果都需要对应的一行槽位结果。", nameof(slotResults));

            bool filled = template.HasSupportedEffectCount;
            for (int i = 0; i < template.Effects.Count; i++)
            {
                var effect = template.Effects[i];
                var slots = effect.Slots;
                if (!slots.Select(slot => slot.Kind).SequenceEqual(slotResults[i].Select(result => result.Kind)))
                    throw new ArgumentException($"第 {i + 1} 条效果的槽位与结果顺序不一致。", nameof(slotResults));
                filled &= TcaEffect.ModeSlots.TryGetValue(effect.Mode, out var expected) &&
                    expected.SequenceEqual(slots.Select(slot => slot.Kind)) &&
                    slots.All(slot => !string.IsNullOrWhiteSpace(slot.TemplateId));
            }

            if (filled) Score = score;
        }
    }

    /// <summary>一个槽位的匹配结果、原始素材信息和评分。</summary>
    public sealed class TcaSlotResult
    {
        /// <summary>对应草稿槽位的类型。</summary>
        public APIType Kind { get; }

        /// <summary>所选素材的显示名。</summary>
        public string Name { get; }

        /// <summary>素材原始描述，保留参数占位符。找不到素材时为空。</summary>
        public string? Description { get; internal init; }

        /// <summary>所选素材给制作者看的规则解释。</summary>
        public string? Explain { get; internal init; }

        /// <summary>本槽相容模板的 ID、名称、描述和规则解释。</summary>
        public ImmutableArray<(string Id, string Name, string Description, string? Explain)> TemplateChoices { get; internal init; } = [];

        /// <summary>各参数可用的原值与素材里配置的可选标签。已绑定的参数由本条效果提供。</summary>
        public ImmutableArray<(string ParameterName, JsonElement Value, string? Label, bool IsBound)> ParameterChoices { get; internal init; } = [];

        /// <summary>本节点的分数，尚未求值时为空。</summary>
        public double? NodeScore { get; internal init; }

        /// <summary>本节点施加给所在效果的评分倍率。</summary>
        public double Multiplier { get; internal init; } = 1;

        /// <summary>仅针对本槽的缺口或换槽提示。</summary>
        public string Message { get; internal init; }

        internal TcaSlotResult(TcaSlot slot, string name)
        {
            Kind = slot.Kind;
            Name = name;
            Message = string.IsNullOrWhiteSpace(slot.TemplateId) ? $"{Kind} 槽尚未选择素材" : "";
        }
    }
}
