using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 功法运行时管理器：管理 NPC 功法持有、修炼进度、节点解锁
    /// </summary>
    public class CultivationMgr : IGameplayMgrBase,ISoulBase
    {
        // ── 单例 ─────────────────────────────────────────────
        /// <summary>当前修炼玩法管理器</summary>
        public static CultivationMgr Instance { get; private set; }


        // ── IDomainMgrBase 属性 ─────────────────────────────
        /// <summary>管理器名称</summary>
        public string Name => "CultivationMgr";
        /// <summary>修炼管理器职责说明</summary>
        public string Desc => "功法玩法管理器，管理修炼相关函数";

        /// <summary>管理器的基础实体数据</summary>
        public SoulData Soul {get;}

        // ── 构造函数 ─────────────────────────────────────────
        /// <summary>按种子初始化实体数据并登记实例</summary>
        public CultivationMgr(int seed)
        {
            Soul = new SoulData(seed);
            Instance = this;
        }

        /// <summary>
        /// 点「开始」时按本人持有的行为卡和最新正式配装创建闭关副本。
        /// 准备阶段不占用行动、不用卡、不推进时间。由持有副本的界面在离开时清理。
        /// </summary>
        public (PracticeStage? Stage, string Issue) PreparePractice(Npc npc, int cardId)
        {
            var npcs = NpcMgr.Instance;
            if (npc == null || npcs == null || !ReferenceEquals(npcs.GetById(npc.Id), npc))
                return (null, "当前修士已离开。");

            var card = BehaviorMgr.Instance.GetCard(npc.Id, cardId);
            var definition = card == null ? null : BehaviorCardDataMgr.Instance.Get(card.DefineId);
            if (definition is not { IsBasicAction: true, BehaviorId: PracticeBehavior.BehaviorIdConstant })
                return (null, "当前修士未持有这张修炼卡。");
            if (definition.DurationWeeks <= 0 || definition.RunTicks <= 0)
                return (null, "修炼卡缺少有效的闭关时长。");
            if (!npcs.BehaviorSystem.IsIdle(npc.Id) || npcs.TraitSystem.HasFlag(npc.Id, "no_seclusion"))
                return (null, "当前修士暂时无法闭关。");
            if (npcs.CardSystem.GetWorldData(npc).MainGongFaCardId is not int mainId ||
                GongFaMgr.Instance.GetById(mainId) is not { } book ||
                CultivationDefineMgr.Instance.Get(book.DefineId) is not { } method)
                return (null, "请先在整备中装上主功法并保存。");

            // 行为卡可以只在持有栏中。Stage 自行校验并复制真正上场与备战的卡。
            var stage = new PracticeStage();
            var ready = stage.Init(Soul.NewId(), npc, definition.RunTicks);
            if (!ready.Success) return (null, string.Join("、", ready.Issues));
            decimal bonus = TraitMgr.Instance.GetDefinitions(nameof(Npc), npc.Id)
                .Sum(trait => (decimal)trait.Numbers.GetValueOrDefault("CultivationSpeedPercent"));
            stage.BindAction(card!, definition.DurationWeeks, PracticePerWeek(npc.GetWuXing()),
                method.PracticePointsPerGeneratedMana, Math.Max(0m, 1m + bonus / 100m));
            return (stage, "");
        }

        // 暂定的悟性档位。离基准每跨过一个三角数，基础收益再增减一点。
        private static int PracticePerWeek(int insight)
        {
            long difference = (long)insight - 10;
            int grade = (int)((Math.Sqrt(1 + 8 * Math.Abs(difference)) - 1) / 2);
            return Math.Max(0, 5 + Math.Sign(difference) * grade);
        }

        /// <summary>完整收功后只提交一次。使用入场主功法实例，不借世界周结算或当前日常练功选择。</summary>
        public PracticeResult SettlePractice(PracticeStage stage)
        {
            if (stage.Settlement is { } settled) return settled;
            var action = stage.ActionCard ?? throw new InvalidOperationException("独立试运行不能写回修士。");
            var outcome = stage.GetSettlements().Single();
            var npc = stage.GetParticipants()[outcome.NpcId].Owner;
            if (!ReferenceEquals(NpcMgr.Instance.GetById(npc.Id), npc) ||
                !ReferenceEquals(BehaviorMgr.Instance.GetCard(npc.Id, action.Id), action) ||
                action.UsageCount != stage.InitialUsage ||
                NpcMgr.Instance.CardSystem.GetWorldData(npc).MainGongFaCardId != outcome.MainGongFaCardId ||
                GongFaMgr.Instance.GetById(outcome.MainGongFaCardId) is not { } book)
                throw new InvalidOperationException("修士、修炼卡或主功法已变化，不能提交本次闭关。");

            var method = CultivationDefineMgr.Instance.Get(book.DefineId);
            var practice = npc.PracticeData;
            var realm = RealmDefineMgr.Instance.GetByPathAndLevel(method.PathType, practice.CurrentRealmLevel);
            int requested = (int)Math.Min(int.MaxValue, checked(stage.BasePoints + stage.OperationPoints));
            StageSettlement.CommitBackpacks([(npc, outcome.Consumption, outcome.GainedWounds)], stage.RandomIndex);

            // 满修为不阻断功法进度。玩家节点此时只解锁，领取及生效仍走紫府。
            int gained = AddProgress(npc, book, requested);
            int realmGain = Math.Min(gained, Math.Max(0, (realm?.ProgressRequired ?? 0) - practice.RealmProgress));
            practice.RealmProgress += realmGain;
            action.UsageCount++;
            return stage.Settlement = new PracticeResult(stage.DurationWeeks, stage.BasePoints,
                stage.OperationPoints, gained, realmGain, outcome);
        }

        /// <summary>
        /// 为 NPC 添加并激活功法。
        /// 固定卡和抽取卡均按角色来源登记待领或自动发放。
        /// </summary>
        public void AddCultivation(Npc npc, string defineId, int currentPoint = -1)
            => AddCultivation(npc, defineId, currentPoint, duringBirth: false);

        internal void AddCultivation(Npc npc, string defineId, int currentPoint, bool duringBirth)
        {
            // 查找功法定义
            var define = CultivationDefineMgr.Instance.Get(defineId);
            if (define == null)
            {
                LogMgr.Instance.Warn("[CultivationMgr] 找不到功法定义：{0}", defineId);
                return;
            }
            // 如果未指定修炼点数，默认为满（maxPoint），即所有节点解锁
            var point = currentPoint < 0 ? define.MaxPoint : currentPoint;
            point = Math.Min(define.MaxPoint, point);

            // 初次授法没有可重试的旧实例。失败时恢复原持卡及已补入的物品份数。
            var held = NpcMgr.Instance.CardSystem.GetWorldData(npc);
            var previous = held.AllCards.ToDictionary(c => c.Id, c => c.GetStack());
            try
            {
                var card = npc.GainCard(defineId);
                var gongfa = GongFaMgr.Instance.InstantiateFromDefine(card.Id, define);
                npc.AddGongFa(gongfa);
                // 从 -1 起算，包含阈值为零的节点。
                GrantCardsForRange(npc, gongfa, define, -1, point);
                gongfa.CurrentPoint = point;
            }
            catch
            {
                // 出生途中授法失败，沿用角色装配的完整清理入口。
                if (duringBirth)
                {
                    NpcMgr.Instance.CleanupFailedWorldBirth(npc);
                    throw;
                }
                foreach (var card in held.AllCards.Where(c => !previous.ContainsKey(c.Id)).ToArray())
                    npc.RemoveCard(card);
                foreach (var card in held.AllCards)
                    if (card.IsConsume) card.BaseData.Stack = previous[card.Id];
                throw;
            }

        }

        /// <summary>
        /// 移除 NPC 持有的某个功法槽位。
        /// 同时从激活列表和 GongFaMgr 中移除。
        /// </summary>
        public void RemoveCultivation(Npc npc, string defineId)
        {
            var slot = npc.GetAllSlots().FirstOrDefault(s => s.DefineId == defineId);
            if (slot == null) return;

            // 通过 Npc 同步索引
            npc.RemoveGongFa(slot);

            // 从 GongFaMgr 全局表移除
            GongFaMgr.Instance?.Remove(slot.Id);

            LogMgr.Instance.Dbg("[CultivationMgr] {0} 失去功法 {1}", npc, defineId);
        }

        /// <summary>
        /// 为 NPC 当前修炼功法增加修炼点数，并结算达到阈值的新节点奖励。
        /// </summary>
        /// <returns>实际增加的点数（已满则返回 0）</returns>
        public int AddProgress(Npc npc, int amount)
            => AddProgress(npc, npc.GetNowGongFaData(), amount);

        private int AddProgress(Npc npc, GongFa? slot, int amount)
        {
            if (slot == null || amount <= 0 ||
                !NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCardIds.Contains(slot.Id)) return 0;

            var define = CultivationDefineMgr.Instance?.Get(slot.DefineId);
            if (define == null) return 0;

            int oldPoint = slot.CurrentPoint;
            if (oldPoint >= define.MaxPoint) return 0;
            int delta = Math.Min(amount, define.MaxPoint - oldPoint);
            int newPoint = oldPoint + delta;

            // 完成本批解锁再提交进度。重试时奖励系统识别已成功的节点。
            GrantCardsForRange(npc, slot, define, oldPoint, newPoint);
            slot.CurrentPoint = newPoint;

            LogMgr.Instance.Dbg("[CultivationMgr] {0} 功法 {1} 进度 {2} → {3}",
                npc, slot.DefineId, oldPoint, newPoint);

            return delta;
        }

        /// <summary>为参加世界周的角色结算一次功法与境界修为。</summary>
        internal void SettleWeek(Npc npc, Plane plane, TileId tile, bool inSeclusion)
        {
            int progress = AddProgress(npc, npc.GetWuXing());
            if (progress == 0) return;

            if (inSeclusion)
            {
                var affinity = NpcMgr.Instance.CultivationSystem.GetData(npc.Id).Affinity;
                decimal average = (affinity.Jin + affinity.Mu + affinity.Shui + affinity.Huo + affinity.Tu) / 5m;
                decimal concentration = (decimal)plane.GetEffectiveAura(tile).Total;
                const decimal timing = 1m;
                decimal bonusPercent = average / 10m + npc.GetQiGan() + concentration / 10m;
                // 闭关只放大功法实际涨点，小数在本周修为入账时舍去。
                progress = (int)(progress * (1m + timing * bonusPercent / 100m));
            }

            npc.PracticeData.RealmProgress += progress;
        }

        /// <summary>
        /// 切换 NPC 当前修炼的功法
        /// </summary>
        public bool SwitchCultivation(Npc npc, string defineId)
        {
            var slot = npc.GetAllSlots().FirstOrDefault(s => s.DefineId == defineId);
            if (slot == null)
            {
                LogMgr.Instance.Warn("[CultivationMgr] {0} 未激活功法 {1}，无法切换", npc, defineId);
                return false;
            }
            return npc.TrySetPracticeGongFa(slot.Id);
        }

        // ── 内部：发牌逻辑 ──────────────────────────────────

        /// <summary>按阈值结算本次跨过的节点，同阈值使用原定义序号分别记账。</summary>
        private void GrantCardsForRange(Npc npc, GongFa method, CultivationDefine define, int oldPoint, int newPoint)
        {
            var points = define.Points;
            if (points == null) return;
            foreach (int index in Enumerable.Range(0, points.Length).OrderBy(i => points[i].Threshold))
            {
                var point = points[index];
                if (point.Threshold <= oldPoint || point.Threshold > newPoint) continue;
                if (point.Type == CultivationPointType.CardDraw ||
                    (point.Type == CultivationPointType.Card && !string.IsNullOrEmpty(point.RefId)))
                    GongFaMgr.Instance.Rewards.Unlock(npc, method, point, index, Soul);
            }
        }


        // ── 生命周期方法（骨架占位）─────────────────────────

        /// <summary>记录修炼管理器初始化日志</summary>
        public void Init()
        {
            LogMgr.Instance.Dbg("[CultivationMgr] 初始化完成（骨架模式）");
        }

        /// <summary>保留世界启动回调</summary>
        public void Begin()
        {
            // 依赖 NpcMgr、RealmDefineMgr、CultivationDefineMgr 已初始化
        }

        /// <summary>保留修炼时步入口，当前不推进修炼</summary>
        public void Tick(float deltaTime)
        {
            // 修炼速度计算、元气关联、节点解锁等逻辑待实现
        }

        /// <summary>保留帧更新回调</summary>
        public void Update()
        {
            // 轻量帧回调
        }

        /// <summary>保留渲染回调</summary>
        public void Render(float dt)
        {
            // 渲染更新
        }

        /// <summary>释放修炼管理器实例</summary>
        public void End()
        {
            Instance = null;
        }


        /// <summary>输出修炼管理器信息和功法定义数量</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("┌── CultivationMgr · {0} ──────────────────────────", Name);
            LogMgr.Instance.Dbg("│  {0}", Desc);
            LogMgr.Instance.Dbg("│  功法定义总数: {0}",
                CultivationDefineMgr.Instance?.GetAll().Count() ?? 0);
            LogMgr.Instance.Dbg("└───────────────────────────────────────────");
        }
    }
}
