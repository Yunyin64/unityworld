using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 卡牌修正：纯数值修正容器，无 Lua 脚本行为。
    /// </summary>
    public class CardModifier : IModifierBase
    {
        /// <summary>卡牌状态编号</summary>
        public string Id { get ; set ; }
        /// <summary>施加状态的来源编号</summary>
        public string SourceId { get ; set  ; }
        /// <summary>状态初始持续时间</summary>
        public float Duration { get  ; set  ; }
        /// <summary>状态剩余持续时间</summary>
        public float RemainingTime { get  ; set  ; }
        /// <summary>状态层数上限</summary>
        public int MaxStack { get  ; set  ; }
        /// <summary>状态当前层数</summary>
        public int CurrentStack { get  ; set  ; }
        /// <summary>叠加时是否重置持续时间</summary>
        public bool RefreshOnStack { get  ; set  ; }
        /// <summary>状态提供的属性修正</summary>
        public List<StatModifierEntry> StatModifiers { get ; set ; }
        /// <summary>状态过期方式</summary>
        public ExpirePolicy ExpirePolicy { get  ; set  ; }
        /// <summary>触发移除的事件编号</summary>
        public string RemoveTriggerId { get  ; set  ; }

        /// <summary>创建固定值属性修正，默认持续本场，指定 untilUse 时在本卡发动后移除。</summary>
        public static CardModifier StatBuff(string id, string statId, float value, bool untilUse = false)
        {
            return new CardModifier()
            {
                Id = id,
                Duration = -1,
                RemainingTime = -1,
                MaxStack = 1,
                CurrentStack = 1,
                RefreshOnStack = false,
                ExpirePolicy = untilUse ? ExpirePolicy.TriggerBased : ExpirePolicy.Never,
                RemoveTriggerId = untilUse ? "OnUse" : "",
                StatModifiers = new List<StatModifierEntry>()
                {
                    new StatModifierEntry()
                    {
                        StatId = statId,
                        Type = ModifierType.Flat,
                        Value = value,
                    }
                }
            };
        }
    }
}
