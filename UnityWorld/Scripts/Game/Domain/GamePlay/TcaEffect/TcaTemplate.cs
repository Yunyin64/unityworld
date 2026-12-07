namespace UnityWorld.Game.Domain
{
    /// <summary>一张卡的效果组合，也是手动制卡时编辑的草稿。</summary>
    public sealed class TcaTemplate
    {
        /// <summary>按卡面顺序保存各条效果，每条持有自己的模式与槽位。</summary>
        public List<TcaEffect> Effects { get; set; } = [];

        // 草稿可以逐条填写，首版可结算的组合包含一条或两条效果。
        internal bool HasSupportedEffectCount => Effects is { Count: 1 or 2 };

        // 局部重抽构造一份独立草稿，保留旧样本和其他所有参数的原始值。
        internal TcaTemplate Copy() => new()
        {
            Effects = Effects.Select(effect => new TcaEffect
            {
                Mode = effect.Mode,
                Slots = effect.Slots.Select(slot => new TcaSlot
                {
                    Kind = slot.Kind,
                    TemplateId = slot.TemplateId,
                    Parameters = new(slot.Parameters, StringComparer.Ordinal)
                }).ToList()
            }).ToList()
        };
    }
}
