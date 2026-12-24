using UnityWorld.Core;

namespace UnityWorld.Game.Domain.Combat
{
    public partial class CombatScene
    {
        /// <summary>按角色编号索引的参战者</summary>
        private Dictionary<int, CombatNpc> _combatants = new();
        /// <summary>本场最终结算结果</summary>
        private CombatResult _result;

        // 回调可以改变存活状态。每个结算步骤都重新枚举，保持按 NPC Id 执行的顺序。
        /// <summary>按编号排序的全部参战者</summary>
        private IEnumerable<CombatNpc> OrderedCombatants => _combatants.Values.OrderBy(npc => npc.Id);
        /// <summary>按编号排序的活跃参战者</summary>
        private IEnumerable<CombatNpc> ActiveCombatants => OrderedCombatants.Where(npc => npc.IsActive);

        /// <summary>按大世界 NPC Id 查询本场的参战者。</summary>
        public IReadOnlyDictionary<int, CombatNpc> GetCombatants() => _combatants;

        /// <summary>读取本场结算结果。在结算前调用会抛出异常。</summary>
        public CombatResult GetResult() => _result ?? throw new InvalidOperationException("战斗尚未结束。");

        /// <summary>从世界角色创建战斗快照并绑定场景与队伍</summary>
        private void InitCombatants(IEnumerable<(Npc npc, CombatTeam team)> participants)
        {
            _combatants = new Dictionary<int, CombatNpc>();
            foreach (var (npc, team) in participants)
            {
                var combatNpc = CombatNpc.CreateCombatNpc(npc, npc.GetCombatCardSnapshot());
                combatNpc.Team = team;
                combatNpc.Scene = this;
                _combatants[combatNpc.Id] = combatNpc;
            }
        }

        /// <summary>判断仍可行动的参战者是否至多来自一队</summary>
        private bool HasAtMostOneActiveTeam() =>
            _combatants.Values.Where(npc => npc.IsActive).Select(npc => npc.Team).Distinct().Count() <= 1;

        /// <summary>根据存活队伍和角色状态汇总战斗结果</summary>
        private void BuildCombatResult(CombatEndReason reason)
        {
            var survivors = _combatants.Values.Where(npc => npc.IsActive).ToList();
            var survivingTeams = survivors.Select(npc => npc.Team).Distinct().ToList();
            var winner = survivingTeams.Count == 1 ? survivingTeams[0] : CombatTeam.None;

            var results = new List<CombatantResult>();
            foreach (var npc in OrderedCombatants)
            {
                var outcome = new CombatantResult
                {
                    NpcId = npc.Id, Team = npc.Team, FinalStatus = npc.Status,
                    Consumption = npc.GetConsumptionResults()
                };
                npc.CollectCardSettlement(outcome);
                results.Add(outcome);
            }

            _result = CombatResult.CombatSceneResult(reason, winner, CurrentTick, results);
            var winnerNames = winner == CombatTeam.None ? "无" : string.Join("、", survivors.Select(npc => npc.GetName()));
            Log($"\n战斗结束！原因={reason}，胜者={winnerNames}，共{CurrentTick} Tick。");
        }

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

            foreach (var npc in ActiveCombatants)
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
