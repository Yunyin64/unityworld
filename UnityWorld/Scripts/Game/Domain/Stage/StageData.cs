using UnityWorld.Core;

namespace UnityWorld.Game.Domain
{
    public abstract partial class Stage
    {
        // 保留调用方的登记顺序供外部查询。玩法回调始终按实例 Id 执行。
        private IReadOnlyDictionary<int, StageNpc> participants = new Dictionary<int, StageNpc>();
        protected IReadOnlyList<StageNpc> OrderedParticipants { get; private set; } = [];
        protected IEnumerable<StageNpc> ActiveParticipants => OrderedParticipants.Where(npc => npc.IsActive);

        /// <summary>按大世界 NPC 实例 Id 读取本场的局内副本。</summary>
        public IReadOnlyDictionary<int, StageNpc> GetParticipants() => participants;

        private IReadOnlyList<StageSettlement> settlements;

        /// <summary>按角色 Id 升序返回收尾时采集的本场结果，逐步推进和连续运行共用同一份数据。</summary>
        public IReadOnlyList<StageSettlement> GetSettlements() =>
            settlements ?? throw new InvalidOperationException("本场尚未完成结算。");

        private void InitParticipants(IReadOnlyList<Npc> sources)
        {
            var snapshots = new Dictionary<int, StageNpc>(sources.Count);
            foreach (var source in sources)
            {
                var npc = StageNpc.CreateFromValidatedNpc(source);
                npc.Scene = this;
                snapshots.Add(npc.Id, npc);
            }
            participants = snapshots.AsReadOnly();
            OrderedParticipants = Array.AsReadOnly(snapshots.Values.OrderBy(npc => npc.Id).ToArray());
        }

        // 只检查钩子是否存在，不能在查询展示信息时调用卡牌的 CanRespond。
        internal bool HasStatHook(string name) => ActiveParticipants.Any(npc =>
            npc.GetAllModifiers().Any(modifier => modifier.HasHook(name)) || npc.GetField().Any(card => card.HasHook(name)));

        /// <summary>按当前阵容汇总 Buff 和有效卡牌在这次属性读取中的贡献。</summary>
        public float CollectModifierStat(object caller, string statId)
        {
            float sum = 0f;
            var hookName = "OnModifierStat" + statId;

            // 属性钩子可能间接读回自身。仅阻止本次求值重入，同一 Tick 再次读取仍要重新算。
            float Read(ILuaBindable source)
            {
                if (!source.HookUse.Add(hookName)) return 0f;
                try { return (float)source.CallLuaHook<double>(hookName, source.env, caller); }
                finally { source.HookUse.Remove(hookName); }
            }

            foreach (var npc in ActiveParticipants)
            {
                foreach (var mod in npc.GetAllModifiers())
                    if (mod.HasHook(hookName)) sum += Read(mod);
                foreach (var card in npc.GetField())
                    if (card.HasHook(hookName) && card.HasFieldEffect) sum += Read(card);
            }
            return sum;
        }
    }
}
