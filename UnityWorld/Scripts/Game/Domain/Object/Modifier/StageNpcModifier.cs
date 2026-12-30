using System.Collections.Generic;
using UnityWorld.Game.Data;
using UnityWorld.Core;
using NLua;
namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 局内角色的临时修正，按本场的 Tick 和持有者轮次更新。
    /// </summary>
    public partial class StageNpcModifier : IModifierBase,IFormDefine<StageNpcModifierDefine>,ILuaBindable,IStageEntity
    {
        /// <summary>战斗状态实例编号</summary>
        public string Id { get  ; set  ; }
        /// <summary>本场状态实例的观察编号，不占用实体、事件或随机序号。</summary>
        public long ObservationId { get; internal set; }
        /// <summary>战斗状态配置编号</summary>
        public string DefineId { get  ; set  ; }
        /// <summary>状态显示名</summary>
        public string DisplayName { get ; set  ; }
        /// <summary>保留状态的说明模板，由界面按回放时的层数填值。</summary>
        public string Desc { get; private set; } = "";
        /// <summary>状态施加来源编号</summary>
        public string SourceId { get  ; set  ; }
        /// <summary>配置的时步持续量</summary>
        public float Duration { get  ; set  ; }
        /// <summary>刷新只重置本次持续时间。没有时限的状态保留原时长标记。</summary>
        public float RemainingTime
        {
            get => Duration > 0 ? (float)(Duration - Ticks["Duration"]) : Duration;
            set => Ticks["Duration"] = Duration - value;
        }
        /// <summary>状态脚本的 Lua 环境</summary>
        public LuaTable env { get  ; set  ; }
        /// <summary>按名称缓存的 Lua 钩子</summary>
        public Dictionary<string, LuaFunction> LuaHooks { get ; set ; } = new();
        /// <summary>当前时步已调用的钩子</summary>
        public HashSet<string> HookUse { get ; set ; } = new();

        /// <summary>状态的持有角色</summary>
        public StageNpc Owner;    
        /// <summary>状态最后生效的背包轮次</summary>
        internal int LastRound { get; set; } = int.MaxValue;
        /// <summary>属性修正的独立来源键</summary>
        internal string StatSource { get; set; }
        /// <summary>层数是否允许带正负号</summary>
        internal bool SignedStacks { get; private set; }
        // 同一笔结算命中的单次实例一起标记，OnRemove 重入时不能再次兑现。
        /// <summary>该实例是否已被消费</summary>
        internal bool Consumed { get; private set; }

        /// <summary>Lua 在匹配的 Modify 回调里消费自身。实例立即失效，本轮回调结束后执行 OnRemove。</summary>
        public void Consume()
        {
            if (SourceCard != null) return;
            Consumed = true;
            Owner?.Scene?.RecordBuff(this);
        }
        // 蓄力属于当场的 Buff 实例。每次记录实际吸收，同轮达标后只兑现一次。
        /// <summary>护盾蓄积轮次、吸收量和触发状态</summary>
        internal (int Round, long Absorbed, bool Triggered) ShieldChargeProgress { get; set; }

        /// <summary>剩余的持有者扫描轮数。空值表示这个效果没有轮次数上限。</summary>
        public int? RemainingRounds => LastRound == int.MaxValue || Owner == null
            ? null
            : Math.Max(0, LastRound - Owner.Backpack.Round + 1);

        /// <summary>状态附带的属性修正</summary>
        public List<StatModifierEntry> StatModifiers { get ; set ; }

        // 普通状态与在场光环共用同一套属性修正。
        internal void ApplyStats(StatBlock stats)
        {
            foreach (var item in StatModifiers)
                stats.AddModifier(item.StatId, new StatModifier(item.Type, item.Value * CurrentStack, StatSource));
        }

        /// <summary>配置的层数上限</summary>
        public int MaxStack { get  ; set  ; }
        /// <summary>当前状态层数</summary>
        public int CurrentStack
        {
            get => currentStack;
            set
            {
                if (currentStack == value) return;
                currentStack = value;
                Owner?.Scene?.RecordBuff(this);
            }
        }
        private int currentStack;
        /// <summary>叠加时是否重置持续时间</summary>
        public bool RefreshOnStack { get  ; set  ; }
        /// <summary>状态过期方式</summary>
        public ExpirePolicy ExpirePolicy { get  ; set  ; }
        /// <summary>触发移除的事件编号</summary>
        public string RemoveTriggerId { get  ; set  ; }
        /// <summary>按名称累计的时步计数</summary>
        public Ticks Ticks { get; } = new() { ["Duration"] = 0 };
        /// <summary>状态持有者所在的战场</summary>
        public Stage Scene {get => Owner.Scene;set => Owner.Scene = value;}

        // ── 工厂方法 ──────────────────────────────────────────

        /// <summary>从定义创建本场状态。</summary>
        public static StageNpcModifier CreateModifier(StageNpcModifierDefine source) => new()
        {
            DefineId = source.ID,
            DisplayName = source.DisplayName,
            Desc = source.Desc,
            Duration = source.Duration,
            MaxStack = source.MaxStack,
            CurrentStack = 1,
            RefreshOnStack = source.RefreshOnStack,
            StatModifiers = source.StatModifiers,
            ExpirePolicy = source.ExpirePolicy,
            RemoveTriggerId = source.RemoveTriggerId
        };

        /// <summary>数值状态在层数归零或计时结束时过期，轮数由持有者另行判断。</summary>
        internal bool IsExpired() => Consumed || (SignedStacks
            ? CurrentStack == 0 || (Duration > 0 && RemainingTime <= 0)
            : IModifierBaseExt.IsExpired(this));

        /// <summary>把带符号的层数限制在正负层数上限之间</summary>
        internal int LimitSignedStacks(long stacks)
        {
            long limit = MaxStack > 0 ? MaxStack : int.MaxValue;
            return (int)Math.Clamp(stacks, -limit, limit);
        }

        /// <summary>
        /// 加载 Lua 脚本并注入 C# 引用（与 StageCard.InitializeLuaCards 对齐）。
        /// </summary>
        public void InitializeLuaModifier()
        {
            var luaMgr = LuaMgr.Instance;
            if (luaMgr == null) return;

            env = luaMgr.LoadModifierScript(DefineId);
            if (env != null)
            {
                // 层数规则随同名脚本声明；普通状态继续使用原有过期策略。
                SignedStacks = env["SignedStacks"] is true;
                env["m_Self"] = this;
                env["m_Owner"] = Owner;
            }
            this.ScanLuaHooks();
        }

        /// <summary>保留状态清理入口</summary>
        public void Cleanup()
        {
            
        }

        /// <summary>保留状态的收尾入口</summary>
        public void End()
        {
            
        }

        /// <summary>保留状态消息日志入口</summary>
        public void Log(string msg)
        {
            
        }

        /// <summary>保留状态的开场准备入口</summary>
        public void PreStart()
        {
            
        }

        /// <summary>保留状态的开场入口</summary>
        public void Start()
        {
            
        }

        /// <summary>所有状态都计时。来源维持的光环不运行普通状态的时步钩子。</summary>
        public void Tick()
        {
            if (SourceCard == null)
            {
                CallLua("OnTick");
                HookUse.Clear();
            }
            Ticks.Tick();
        }
        
        /// <summary>调用状态脚本，默认使用持有者的局内上下文。</summary>
        public void CallLua(string hookName, APIContext ctx = null) =>
            this.CallLuaHook<bool>(hookName, env, ctx ?? new APIContext { Caster = Owner, Scene = Owner?.Scene });
    }
}
