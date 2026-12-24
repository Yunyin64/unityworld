namespace UnityWorld.Game.Domain.Combat
{
    /// <summary>在公共运转上增加阵营、目标、交手与胜负结算。每场战斗只持有一份局内角色与卡牌。</summary>
    public partial class CombatStage : Stage
    {
        /// <summary>从世界角色创建本场快照，并登记每位参战者的独立战斗数据。</summary>
        public (bool Success, List<string> Issues) Init(int guid, IEnumerable<(Npc npc, CombatTeam team)> npcParticipants,
            int maxTicks = 100)
        {
            var roster = npcParticipants.ToArray();
            var validation = InitializeStage(guid, roster.Select(entry => entry.npc).ToArray(), maxTicks, "准备进战");
            if (!validation.Success) return validation;

            foreach (var (npc, team) in roster)
                combatants.Add(npc.Id, new CombatantData { Team = team });
            return validation;
        }

        protected override void BeginOpeningRounds()
        {
            Log("战斗开始！");
            TriggerEvent("OnBattleStart", new APIContext());

            var defeated = new List<StageNpc>();
            foreach (var npc in OrderedParticipants)
            {
                if (npc.CheckDefeated()) defeated.Add(npc);
                if (npc.IsActive) npc.BeginBackpackRound(opening: true);
            }
            FlushCombatChanges(defeated);
        }

        /// <summary>从已经初始化的战斗运行至结算，退出时释放局内监听。</summary>
        public CombatResult Run()
        {
            RunToEnd();
            return GetResult();
        }

        /// <summary>先检查 Tick 上限，再检查是否只剩一个存活阵营。</summary>
        public override void CheckEndConditions()
        {
            if (IsFinished) return;
            if (CurrentTick >= MaxTicks)
                EndCombat(CombatEndReason.TurnLimitReached);
            else if (HasAtMostOneActiveTeam())
                EndCombat(CombatEndReason.AllDefeated);
        }

        protected override void EndParticipant(StageNpc npc)
        {
            npc.CancelPending("CombatEnded");
            npc.End("OnCombatEnd");
        }

        private void EndCombat(CombatEndReason reason)
        {
            FinishStage();
            BuildCombatResult(reason);
        }
    }
}
