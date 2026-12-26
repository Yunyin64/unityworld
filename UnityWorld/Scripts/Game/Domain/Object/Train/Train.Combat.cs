using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;

namespace UnityWorld.Game.Domain
{
    public sealed partial class Train
    {
        /// <summary>本轮培养已接收的临时对手。整备往返沿用同一实例。</summary>
        public Npc? Opponent { get; private set; }

        private bool CanFight => IsActive && NpcMgr.Instance.BioSystem.GetData(NpcId).IsAlive &&
            NpcMgr.Instance.BehaviorSystem.IsIdle(NpcId);

        // 探索在抽中故事时已提交。迎战只装配对手，不把它放进世界，也不创建战斗副本。
        internal (Npc? Opponent, string Issue) PrepareCombat(string opponentDefineId)
        {
            if (!CanFight) return (null, "当前修士无法迎战。");
            if (Opponent != null) return (null, "已有一场遭遇等待处理。");
            Opponent = NpcMgr.Instance.Assemble(NpcDefineMgr.Instance.Get(opponentDefineId));
            return Opponent == null ? (null, "对手的构筑未通过进战校验。") : (Opponent, "");
        }

        /// <summary>按本轮修士和准备页展示的对手开战。构筑未通过时可继续整备。</summary>
        public (CombatResult? Result, string Issue) StartCombat(Npc opponent,
            Action<CombatStage>? captureFrame = null)
        {
            if (Opponent == null || !ReferenceEquals(Opponent, opponent)) return (null, "这场遭遇已结束。");

            bool keepForPreparation = false;
            try
            {
                if (!CanFight) return (null, "当前修士无法迎战。");
                var outcome = CombatMgr.Instance.ResolveCombat(
                    [(Actor, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], captureFrame);
                keepForPreparation = outcome.Result == null;
                return outcome;
            }
            finally
            {
                // 结算数据和演出记录均已脱离敌人。异常退出也不能等到播放结束才注销。
                if (!keepForPreparation) CloseCombat(opponent);
            }
        }

        /// <summary>离开准备页时释放尚未开战的对手。旧界面的关闭通知不会释放下一场敌人。</summary>
        public void CloseCombat(Npc opponent)
        {
            if (Opponent == null || !ReferenceEquals(Opponent, opponent)) return;
            Opponent = null;
            NpcMgr.Instance.Remove(opponent.Id);
        }
    }
}
