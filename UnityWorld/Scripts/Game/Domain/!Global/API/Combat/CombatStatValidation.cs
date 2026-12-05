using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>按战斗属性定义校验修正目标。</summary>
    internal static class CombatStatValidation
    {
        /// <summary>修正目标必须属于当前实体的属性类型。</summary>
        internal static void RequireRegisteredStat(string statId, string entityType)
        {
            if (string.IsNullOrEmpty(statId)) return;
            if (StatDefineMgr.Instance.Get(statId)?.Type != entityType)
                throw new ArgumentException($"属性 {statId} 未注册为 {entityType} 属性。", nameof(statId));
        }
    }
}
