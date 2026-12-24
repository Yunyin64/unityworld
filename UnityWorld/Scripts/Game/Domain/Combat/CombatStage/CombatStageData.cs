namespace UnityWorld.Game.Domain.Combat
{
    public partial class CombatStage
    {
        // 数据只归本场战斗所有。相同的世界角色可以同时出现在不同场景的独立快照里。
        private readonly Dictionary<int, CombatantData> combatants = new();
        private CombatResult result;

        /// <summary>按世界角色 Id 查询本场的局内副本。</summary>
        public IReadOnlyDictionary<int, StageNpc> GetCombatants() => GetParticipants();

        /// <summary>读取战斗结算结果。在结算前调用会抛出异常。</summary>
        public CombatResult GetResult() => result ?? throw new InvalidOperationException("战斗尚未结束。");

        internal CombatantData GetCombatantData(StageNpc npc)
        {
            if (!ReferenceEquals(GetParticipants().GetValueOrDefault(npc.Id), npc))
                throw new InvalidOperationException("该局内角色不属于本场战斗。");
            return combatants[npc.Id];
        }

        internal override bool CanAct(StageNpc npc) => GetCombatantData(npc).Status == CombatantStatus.Active;
        internal override StageNpc GetTarget(StageNpc npc) => GetCombatantData(npc).Target;
        internal override bool IsPending(StageCard card) => ReferenceEquals(card.Owner?.PendingSlot?.SourceCard, card);

        /// <summary>判断仍可行动的参战者是否至多来自一队</summary>
        private bool HasAtMostOneActiveTeam() =>
            GetParticipants().Values.Where(npc => npc.IsActive).Select(npc => npc.Team).Distinct().Count() <= 1;

        /// <summary>根据存活队伍和角色状态汇总战斗结果</summary>
        private void BuildCombatResult(CombatEndReason reason)
        {
            var survivors = GetParticipants().Values.Where(npc => npc.IsActive).ToList();
            var survivingTeams = survivors.Select(npc => npc.Team).Distinct().ToList();
            var winner = survivingTeams.Count == 1 ? survivingTeams[0] : CombatTeam.None;

            // 消耗和伤口由 Stage 在收尾时收集。此处只补充战斗的阵营、败退状态和胜负。
            var results = new List<CombatantResult>();
            foreach (var summary in GetSettlements())
            {
                var data = combatants[summary.NpcId];
                results.Add(new CombatantResult
                {
                    NpcId = summary.NpcId,
                    Team = data.Team,
                    FinalStatus = data.Status,
                    Consumption = summary.Consumption,
                    GainedWounds = summary.GainedWounds
                });
            }

            result = CombatResult.CombatStageResult(reason, winner, CurrentTick, results);
            var winnerNames = winner == CombatTeam.None ? "无" : string.Join("、", survivors.Select(npc => npc.GetName()));
            Log($"\n战斗结束！原因={reason}，胜者={winnerNames}，共{CurrentTick} Tick。");
        }
    }
}
