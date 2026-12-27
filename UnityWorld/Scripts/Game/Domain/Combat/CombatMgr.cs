using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>组织正式战斗，在完整结算后统一写回世界。</summary>
    public class CombatMgr : IGameplayMgrBase, ISoulBase
    {
        private int maxTicks;

        /// <summary>按首位参战者编号索引的进行中战斗，退出后不再持有局内副本</summary>
        public Dictionary<int, CombatStage> combatScenes = new();
        /// <summary>战斗管理器名称</summary>
        public string Name => "战斗管理器";

        /// <summary>管理器说明，当前为空</summary>
        public string Desc => "";

        /// <summary>按种子初始化管理器数据并登记实例</summary>
        public CombatMgr(int seed)
        {
            Soul = new SoulData(seed);
            Instance = this;
        }

        /// <summary>管理器的基础实体数据</summary>
        public SoulData Soul {get;set;}
        /// <summary>当前战斗管理器</summary>
        public static CombatMgr Instance { get; private set; }

        /// <summary>保留世界启动回调</summary>
        public void Begin()
        {
             
        }

        /// <summary>世界结束时释放仍登记的战斗场景。</summary>
        public void End()
        {
            foreach (var stage in combatScenes.Values.ToArray()) stage.Cleanup();
            combatScenes.Clear();
            Instance = null;
        }

        /// <summary>保存管理器灵魂的原身份和已生成值。</summary>
        public IEnumerator Save()
        {
            SaveMgr.Write(nameof(CombatMgr), nameof(Soul), Soul);
            yield break;
        }

        /// <summary>读取灵魂数据并使用本次读档的新随机源。</summary>
        public IEnumerator Load()
        {
            Soul = SaveMgr.Read<SoulData>(nameof(CombatMgr), nameof(Soul));
            yield break;
        }

        /// <summary>正式战斗沿用当前世界的时长配置，独立试战仍由战例指定。</summary>
        public void Init()
        {
            maxTicks = checked((int)GlobalSettingMgr.Instance!.GetNumber("CombatMaxTicks"));
        }

        /// <summary>保留战斗管理日志入口</summary>
        public void Log()
        {
             
        }

        /// <summary>保留渲染回调</summary>
        public void Render(float dt)
        {
             
        }

        /// <summary>保留时步回调</summary>
        public void Tick(float deltaTime)
        {
             
        }

        /// <summary>保留帧更新回调</summary>
        public void Update()
        {
             
        }

        /// <summary>
        /// 1v1 便捷入口
        /// </summary>
        public CombatResult RunCombat(Npc A, Npc B)
        {
            return RunCombat(
                new[] { (A, CombatTeam.TeamA) },
                new[] { (B, CombatTeam.TeamB) });
        }

        /// <summary>
        /// 1vN 便捷入口：单个 Npc 对抗多个敌人
        /// </summary>
        public CombatResult RunCombat(Npc solo, IEnumerable<Npc> enemies)
        {
            var teamA = new[] { (solo, CombatTeam.TeamA) };
            var teamB = enemies.Select(e => (e, CombatTeam.TeamB));
            return RunCombat(teamA, teamB);
        }

        /// <summary>
        /// 通用多人入口：传入任意数量 (Npc, CombatTeam) 组合
        /// </summary>
        public CombatResult RunCombat(IEnumerable<(Npc npc, CombatTeam team)> teamA, IEnumerable<(Npc npc, CombatTeam team)> teamB)
        {
            return ResolveCombat(teamA.Concat(teamB).ToArray(), null).Result;
        }

        // 有无回放都只运行、提交一次。开场和每个完整 Tick 的记录在副本清理之前取走。
        internal (CombatResult? Result, string Issue) ResolveCombat(
            IReadOnlyList<(Npc npc, CombatTeam team)> participants, Action<CombatStage>? captureFrame)
        {
            if (WorldMgr.IsSavingOrLoading) return (null, WorldMgr.SaveBusyMessage);
            if (participants.Count > 0 && combatScenes.ContainsKey(participants[0].npc.Id))
                return (null, "这场战斗正在进行。");
            var stage = new CombatStage();
            var validation = stage.Init(Soul.Random(int.MaxValue), participants, maxTicks);
            if (!validation.Success) return (null, string.Join("、", validation.Issues));

            // 保留进行中战斗的查询入口。成功、异常和回写失败都必须释放这次登记。
            int sceneId = participants[0].npc.Id;
            combatScenes.Add(sceneId, stage);
            try
            {
                stage.RunToEnd(captureFrame == null ? null : () => captureFrame(stage));
                var result = stage.GetResult();
                string issue = result.CommitToWorld(participants, stage.RandomIndex);
                return issue.Length == 0 ? (result, "") : (null, issue);
            }
            finally
            {
                combatScenes.Remove(sceneId);
            }
        }
    }
}
