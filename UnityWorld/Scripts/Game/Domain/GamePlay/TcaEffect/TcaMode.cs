namespace UnityWorld.Game.Domain
{
    /// <summary>单条效果的模式。双条按顺序各存一个模式，成员注释里的组合简写用于设计讨论。</summary>
    public enum TcaMode
    {
        /// <summary>A，执行动作。</summary>
        Action,
        /// <summary>T+A，触发时执行动作。</summary>
        TriggerAction,
        /// <summary>Au，光环。</summary>
        Aura,
        /// <summary>Co，生成拼点。</summary>
        Contest,
        /// <summary>c+A，满足条件时执行动作。</summary>
        ConditionAction,
        /// <summary>T+c+A，触发时检查条件并执行动作。</summary>
        TriggerConditionAction,
        /// <summary>c+Au，满足条件时生效的光环。</summary>
        ConditionAura,
        /// <summary>c+Co，满足条件时生成拼点。</summary>
        ConditionContest,
        /// <summary>s+A，对选定目标执行动作。</summary>
        ScopeAction,
        /// <summary>T+s+A，触发时选择目标并执行动作。</summary>
        TriggerScopeAction,
        /// <summary>s+Au，作用于选定目标的光环。</summary>
        ScopeAura,
        /// <summary>s+Co，向拼点传入选定目标。</summary>
        ScopeContest,
        /// <summary>sc+A，按倍率结算动作。</summary>
        ScaleAction,
        /// <summary>T+sc+A，触发时按倍率结算动作。</summary>
        TriggerScaleAction,
        /// <summary>sc+Au，按当前倍率计算光环贡献。</summary>
        ScaleAura,
        /// <summary>sc+Co，按倍率生成拼点。</summary>
        ScaleContest,
        /// <summary>T+Co，响应指定事件发起拼点。</summary>
        TriggerContest,
        /// <summary>T+c+Co，响应指定事件并通过条件后发起拼点。</summary>
        TriggerConditionContest
    }
}
