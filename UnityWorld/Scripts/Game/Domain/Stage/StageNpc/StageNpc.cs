using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>同一修士在一次运转中的副本。属性、装备和卡牌变化在本场内独立结算。</summary>
    public sealed partial class StageNpc : Npc, IStageEntity
    {
        /// <summary>对应的大世界角色</summary>
        public Npc Owner { get; private set; }

        // 继承的卡牌/装配查询统一指向本场私有数据，避免相同 NPC Id 查询到世界仓库。
        /// <summary>本场的卡牌和装配数据</summary>
        protected override NpcCardData CardData => Backpack.CardData;
        /// <summary>本场背包布局</summary>
        protected override NpcBackpackData BackpackData => Backpack.LayoutData;
        /// <summary>本场背包</summary>
        public StageBackpack Backpack { get; private set; } = null!;

        /// <summary>所属场景引用</summary>
        public Stage Scene { get; set; }

        /// <summary>本场是否仍允许该角色行动。</summary>
        public bool IsActive => Scene?.CanAct(this) ?? true;

        /// <summary>由当前玩法提供交互目标，独自运转时允许为空。</summary>
        public StageNpc GetTarget() => Scene?.GetTarget(this);

        /// <summary>按名称累计的计时值</summary>
        public Ticks Ticks { get; } = new();

        /// <summary>校验配装后快照角色属性、背包和装备。校验失败时返回 null。</summary>
        public static StageNpc CreateStageNpc(Npc npc)
        {
            var result = ValidationMgr.Instance!.Validate("准备局内角色", npc.ValidateBackpackLayout);
            return result.Success ? CreateFromValidatedNpc(npc) : null;
        }

        internal static StageNpc CreateFromValidatedNpc(Npc npc)
        {
            var stageNpc = new StageNpc(npc.Id)
            {
                Stats = npc.Stats.Snapshot(),
                Owner = npc,
                Backpack = StageBackpack.FromNpc(npc)
            };
            stageNpc.Backpack.Owner = stageNpc;
            stageNpc.initialCardIds.UnionWith(stageNpc.CardData.AllCardIds);
            stageNpc.SnapshotEquipment(npc);
            return stageNpc;
        }

        /// <summary>保留角色触发器执行入口</summary>
        public void ApplyTrigger()
        {

        }

        /// <summary>推进活跃角色的计时、状态和场上卡</summary>
        public void Tick()
        {
            if (!IsActive) return;
            Ticks.Tick();
            ModifierTick();
            foreach (var card in Field) card.Tick();
        }

        /// <summary>按当前资源重新加载场上卡状态</summary>
        public void Refresh()
        {
            foreach (var card in Field) card.ReLoad();
        }

        /// <summary>以世界角色编号构造对应的局内角色</summary>
        public StageNpc(int id) : base(id) { }

        /// <summary>
        /// 获取属性最终值（含全场 Modifier OnModifierStat hook 贡献）。
        /// 已挂载的光环与普通属性修正一起计入 Stats.Get()。
        /// Hook 内部可用 Stats.Get() 避免再次触发查询回调。
        /// </summary>
        public override float GetStat(string statId)
        {
            // 公式中的气血、气感等依赖也走本次查询，避免只修正最外层的上限。
            return Scene == null || Stats == null ? base.GetStat(statId)
                : Stats.GetModified(statId, id => Scene.CollectModifierStat(this, id));
        }

        /// <summary>只报告本场属性、背包轮次和在场卡，不通过世界 Id 读取日常行为数据。</summary>
        public override void LogAllInfo()
        {
            if (Backpack == null) return;
            Log($"HP={Hp} MP={Mp} SP={GetSp()} 轮次={Backpack.Round} 场上={Field.Count} 候补={Reserve.Count}");
            foreach (var card in Field) card.LogAllInfo();
        }

        /// <summary>格式化角色编号和名称</summary>
        public override string ToString() => $"Npc[{Id}{GetName()}]";

        /// <summary>实例化卡组并初始化场上和候补卡</summary>
        public void PreStart()
        {
           // 从 Npc 读取卡组，实例化 Field
           InitDeck();
            foreach (var card in Field)
            {
                card.PreStart();
            }
            // Reserve 中的卡也执行 PreStart（初始化 Lua env），但不执行 Start
            foreach (var card in Reserve)
            {
                card.PreStart();
            }
        }

        /// <summary>初始化角色局内数值并启动场上卡</summary>
        public void Start()
        {
            StartFieldCards();
            InitData();
        }

        internal void StartFieldCards()
        {
            foreach (var card in Field)
            {
                card.Start();
            }
        }

        /// <summary>本场结束时，完成仍在场的卡牌回调并处理离场。</summary>
        public void End() => End("OnStageEnd");

        internal void End(string endHook)
        {
            if (Scene?.IsFinished != true) throw new InvalidOperationException("场景结束后才能执行收尾回调。");
            // 本场可能在两个末格之间结束。让仍在场的持续效果也能完成本场收尾。
            var ending = Field.ToArray();
            foreach (var card in ending)
            {
                var ctx = new APIContext { Caster = this, SourceCard = card, Scene = Scene };
                card.InvokeOwnHook(endHook, ctx);
                card.DispatchKeywordHooks(endHook, ctx, acceptDestruction: true);
            }
            DealFieldChange();
        }
        /// <summary>清理本场角色和所属卡牌的独立监听。</summary>
        public void Cleanup()
        {
            ClearAuras();
            foreach (var trigger in triggerRefCounts.Keys)
                EventMgr.Instance?.RemoveEvent(trigger, GetModifierScope(), modifierTriggerListener);
            triggerRefCounts.Clear();
            foreach (var card in CardData.AllCards.OfType<StageCard>()) card.Cleanup();
        }

        /// <summary>将消息写入所属场景的追踪记录</summary>
        public void Log(string msg)
        {
            if (Scene != null) Scene.Trace(this, msg);
            else Stage.Log($"[Npc|{GetName()}]{msg}");
        }

    }
}
