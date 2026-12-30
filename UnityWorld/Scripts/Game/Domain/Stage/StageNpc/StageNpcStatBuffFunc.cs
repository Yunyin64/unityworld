using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>直接施加在局内属性副本上的修正，随本场结束清理。</summary>
    public partial class StageNpc
    {
        /// <summary>新增本场属性修正。未指定来源时，同属性同类型的修正共用来源。</summary>
        public void AddStatBuff(string statId, float value, ModifierType modifierType = ModifierType.Flat, string sourceId = null)
        {
            if (string.IsNullOrEmpty(sourceId)) sourceId = $"StatBuff_{statId}_{modifierType}";
            var modifier = new StatModifier(modifierType, value, sourceId);
            Stats.AddModifier(statId, modifier);
            Scene?.RecordStatAdded(this, modifier);
            Log($"[StatBuff] +{statId} ({modifierType} {value:+0.##;-0.##;0}) source={sourceId}");
        }

        /// <summary>按来源移除本场属性修正。</summary>
        public void RemoveStatBuff(string sourceId)
        {
            if (string.IsNullOrEmpty(sourceId)) return;
            int removed = Stats.RemoveModifiersBySource(sourceId);
            Scene?.RecordLimits(this, applied: removed > 0);
            Log($"[StatBuff] 移除 source={sourceId}");
        }
    }
}
