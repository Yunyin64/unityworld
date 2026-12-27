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

        /// <summary>按正式构筑开战，胜利时返回已入库的掉落定义。构筑未通过时可继续整备。</summary>
        public (CombatResult? Result, IReadOnlyList<string> Drops, string Issue) StartCombat(Npc opponent,
            Action<CombatStage>? captureFrame = null)
        {
            if (Opponent == null || !ReferenceEquals(Opponent, opponent)) return (null, [], "这场遭遇已结束。");

            if (!CanFight)
            {
                CloseCombat(opponent);
                return (null, [], "当前修士无法迎战。");
            }
            using var combat = new CombatOpponent(this, opponent);
            var (result, issue) = CombatMgr.Instance.ResolveCombat(
                [(Actor, CombatTeam.TeamA), (opponent, CombatTeam.TeamB)], captureFrame);
            if (result == null)
            {
                combat.KeepForPreparation = true;
                return (null, [], issue);
            }

            // 先按消耗结算后的持卡抽取，战果通知发出时物品已经入库。
            IReadOnlyList<string> drops = result.GetValue<CombatTeam>("WinnerTeam") == CombatTeam.TeamA
                ? ItemMgr.Instance.Drop(opponent, Actor) : [];
            CloseCombat(opponent, result);
            return (result, drops, "");
        }

        // 中途出错也要注销临时对手。只有正常关闭才继续处理该修士的队列。
        private sealed class CombatOpponent(Train train, Npc opponent) : IDisposable
        {
            internal bool KeepForPreparation;

            /// <summary>释放未被正常关闭、也不再整备的对手。</summary>
            public void Dispose()
            {
                if (!KeepForPreparation) train.CloseCombat(opponent, null, advance: false);
            }
        }

        /// <summary>离开准备页时释放尚未开战的对手。旧界面的关闭通知不会释放下一场敌人。</summary>
        public void CloseCombat(Npc opponent) => CloseCombat(opponent, null);

        private void CloseCombat(Npc opponent, CombatResult? result, bool advance = true)
        {
            if (Opponent == null || !ReferenceEquals(Opponent, opponent)) return;
            // 在通知外部之前关掉同一场战斗的再次提交入口。
            Opponent = null;
            NpcMgr.Instance.Remove(opponent.Id);
            if (Actor.CurrentStory is { } story && story.BattleOpponent == opponent)
            {
                if (result != null)
                {
                    story.ReceiveBattleResult(result);
                    StoryMgr.Instance.CompleteTriggeredStory(story);
                    return;
                }
                NpcMgr.Instance.StorySystem.FinishStory(story);
            }
            if (advance && IsActive) StoryMgr.Instance.ProcessNext(Actor);
        }
    }
}
