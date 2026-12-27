using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// 功法运行时管理器：管理 NPC 功法持有、修炼进度、节点解锁
    /// </summary>
    public class CultivationMgr : IGameplayMgrBase, ISoulBase
    {
        // ── 单例 ─────────────────────────────────────────────
        /// <summary>当前修炼玩法管理器</summary>
        public static CultivationMgr Instance { get; private set; }


        // ── 玩法管理器属性 ────────────────────────────────────
        /// <summary>管理器名称</summary>
        public string Name => "CultivationMgr";
        /// <summary>修炼管理器职责说明</summary>
        public string Desc => "功法玩法管理器，管理修炼相关函数";

        /// <summary>管理器的基础实体数据</summary>
        public SoulData Soul { get; private set; }

        // ── 构造函数 ─────────────────────────────────────────
        /// <summary>按种子初始化实体数据并登记实例</summary>
        public CultivationMgr(int seed)
        {
            Soul = new SoulData(seed);
            Instance = this;
        }

        /// <summary>点「开始」后连续算完并提交一次闭关。录制只在运转中取值，播放前已完成收功。</summary>
        public (PracticeResult? Result, string Issue) RunPractice(Npc npc, int cardId,
            Action<PracticeStage>? captureFrame = null)
        {
            var (stage, issue) = PreparePractice(npc, cardId);
            if (stage == null) return (null, issue);

            // 末帧仍是本场状态。所有记录取完后，再把进度、耗周和背包变化写回修士。
            stage.RunToEnd(captureFrame == null ? null : () => captureFrame(stage));
            return SettlePractice(stage);
        }

        /// <summary>按本人持有的行为卡和最新正式配装创建闭关副本。仅准备不消耗行为或时间。</summary>
        public (PracticeStage? Stage, string Issue) PreparePractice(Npc npc, int cardId)
        {
            if (WorldMgr.IsSavingOrLoading) return (null, WorldMgr.SaveBusyMessage);
            var npcs = NpcMgr.Instance;
            if (npc == null || npcs == null || !ReferenceEquals(npcs.GetById(npc.Id), npc) ||
                !npcs.BioSystem.GetData(npc.Id).IsAlive)
                return (null, "当前修士已离开。");

            var card = BehaviorMgr.Instance.GetCard(npc.Id, cardId);
            var definition = card == null ? null : BehaviorCardDataMgr.Instance.Get(card.DefineId);
            if (definition is not { IsBasicAction: true, BehaviorId: PracticeBehavior.BehaviorIdConstant })
                return (null, "当前修士未持有这张修炼卡。");
            if (definition.DurationWeeks <= 0 || definition.RunTicks <= 0)
                return (null, "修炼卡缺少有效的闭关时长。");
            var train = TrainMgr.Instance.GetByNpcId(npc.Id);
            if (npc.CurrentStory != null || train?.Opponent != null)
                return (null, "请先处理当前遭遇。");
            if (!npcs.BehaviorSystem.IsIdle(npc.Id) || npcs.TraitSystem.HasFlag(npc.Id, "no_seclusion"))
                return (null, "当前修士暂时无法闭关。");
            if (npc.GetMainGongFa() == null)
                return (null, "请先在整备中装上主功法并保存。");

            // 行为卡可以只在持有栏中。Stage 自行校验并复制真正上场与备战的卡。
            var stage = new PracticeStage();
            var ready = stage.Init(Soul.NewId(), npc, definition.RunTicks);
            if (!ready.Success) return (null, string.Join("、", ready.Issues));
            decimal bonus = TraitMgr.Instance.GetDefinitions(nameof(Npc), npc.Id)
                .Sum(trait => (decimal)trait.Numbers.GetValueOrDefault("CultivationSpeedPercent"));
            stage.BindAction(card!, train, definition.DurationWeeks,
                PracticePerWeek(npc.GetWuXing()), Math.Max(0m, 1m + bonus / 100m));
            return (stage, "");
        }

        // 日常进度与解锁选牌共用档位，各自决定基数与下限。
        internal static int InsightBonus(int insight)
        {
            long difference = (long)insight - 10;
            int grade = (int)((Math.Sqrt(1 + 8 * Math.Abs(difference)) - 1) / 2);
            return Math.Sign(difference) * grade;
        }

        internal static int PracticePerWeek(int insight) => Math.Max(0, 5 + InsightBonus(insight));

        /// <summary>完整收功后只提交一次。使用入场主功法实例，不借世界周结算或当前日常练功选择。</summary>
        public (PracticeResult? Result, string Issue) SettlePractice(PracticeStage stage)
        {
            if (stage.Settlement is { } settled) return (settled, "");
            if (WorldMgr.IsSavingOrLoading) return (null, WorldMgr.SaveBusyMessage);
            if (stage.ActionCard is not { } action) return (null, "独立试运行不能写回修士。");
            if (!stage.IsFinished) return (null, "闭关尚未完成。");
            var outcome = stage.GetSettlements().Single();
            var npc = stage.GetParticipants()[outcome.NpcId].Owner;
            var train = TrainMgr.Instance.GetByNpcId(npc.Id);
            if (!ReferenceEquals(train, stage.Training) || train?.CurrentDate != stage.StartDate)
                return (null, "培养轮次或日期已变化，不能提交本次闭关。");
            if (!ReferenceEquals(NpcMgr.Instance.GetById(npc.Id), npc) ||
                !NpcMgr.Instance.BioSystem.GetData(npc.Id).IsAlive ||
                !ReferenceEquals(BehaviorMgr.Instance.GetCard(npc.Id, action.Id), action) ||
                action.UsageCount != stage.InitialUsage ||
                npc.GetMainGongFa() is not { } book || book.Id != outcome.MainGongFaCardId)
                return (null, "修士、修炼卡或主功法已变化，不能提交本次闭关。");

            // 先完成日期范围检查。背包写回失败时不能提前走时间，重读 Settlement 也不再计时。
            var after = train?.CurrentDate.AfterWeeks(stage.DurationWeeks);
            long requested = checked(stage.BasePoints + stage.OperationPoints);
            var issue = StageSettlement.CommitBackpacks([(npc, outcome.Consumption, outcome.GainedWounds)], stage.RandomIndex);
            if (issue.Length != 0) return (null, issue);

            // 满修为不阻断功法进度。玩家节点此时只解锁，领取及生效仍走紫府。
            var (gained, realmGain) = ApplyGrowth(npc, book, requested);
            action.UsageCount++;
            train?.AdvanceTo(after!, practiceSettled: true);
            stage.Settlement = new PracticeResult(stage.DurationWeeks, stage.BasePoints,
                stage.OperationPoints, gained, realmGain, outcome);
            return (stage.Settlement, "");
        }

        /// <summary>
        /// 为 NPC 添加并激活功法。
        /// 固定卡、抽取卡和永久属性修正均按角色来源登记待领或自动发放。
        /// </summary>
        public void AddCultivation(Npc npc, string defineId, int currentPoint = -1)
        {
            var define = CultivationDefineMgr.Instance.Get(defineId);
            int point = currentPoint < 0 ? define.MaxPoint : Math.Min(define.MaxPoint, currentPoint);

            using var learning = new InitialLearning(npc, NpcMgr.Instance.CardSystem.GetWorldData(npc));
            var card = npc.GainCard(defineId);
            var gongfa = GongFaMgr.Instance.InstantiateFromDefine(card.Id, define);
            learning.Book = gongfa;
            npc.AddGongFa(gongfa);
            // 从 -1 起算，包含阈值为零的节点。
            GrantCardsForRange(npc, gongfa, define, -1, point);
            gongfa.CurrentPoint = point;
            learning.Completed = true;
        }

        // 初次授法没有可重试的旧实例。失败时恢复原持卡及已补入的物品份数。
        private sealed class InitialLearning(Npc npc, NpcCardData held) : IDisposable
        {
            private readonly Dictionary<int, int> previous = held.AllCards.ToDictionary(c => c.Id, c => c.GetStack());
            internal GongFa? Book;
            internal bool Completed;

            /// <summary>初次授法未完成时撤销本次修正和持卡改动。</summary>
            public void Dispose()
            {
                if (Completed) return;
                if (Book != null) GongFaMgr.Instance.Rewards.RollbackInitialModifiers(npc, Book.Id);
                foreach (var card in held.AllCards.Where(c => !previous.ContainsKey(c.Id)).ToArray())
                    npc.RemoveCard(card);
                foreach (var card in held.AllCards)
                    if (card.IsConsume) card.BaseData.Stack = previous[card.Id];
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
        /// 为 NPC 已保存的主功法增加修炼点数，并解锁经过的节点。
        /// </summary>
        /// <returns>实际增加的点数（已满则返回 0）</returns>
        public int AddProgress(Npc npc, int amount)
            => ApplyGrowth(npc, npc.GetMainGongFa(), amount).MethodGain;

        // 日常与收功共用一次写入。先截到本册容量，再把实增同步给修士。
        private (int MethodGain, int RealmGain) ApplyGrowth(Npc npc, GongFa? slot, long amount)
        {
            if (slot == null || amount <= 0 ||
                !NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCardIds.Contains(slot.Id)) return (0, 0);

            var define = CultivationDefineMgr.Instance.Get(slot.DefineId);

            int oldPoint = slot.CurrentPoint;
            if (oldPoint >= define.MaxPoint) return (0, 0);
            int delta = (int)Math.Min(amount, define.MaxPoint - oldPoint);
            int newPoint = oldPoint + delta;

            // 完成本批解锁再提交进度。重试时奖励系统识别已成功的节点。
            GrantCardsForRange(npc, slot, define, oldPoint, newPoint);
            slot.CurrentPoint = newPoint;
            var practice = npc.PracticeData;
            int limit = practice.CurrentRealm?.ProgressRequired ?? 0;
            int realmGain = Math.Min(delta, Math.Max(0, limit - practice.RealmProgress));
            practice.RealmProgress += realmGain;

            LogMgr.Instance.Dbg("[CultivationMgr] {0} 功法 {1} 进度 {2} → {3}",
                npc, slot.DefineId, oldPoint, newPoint);

            return (delta, realmGain);
        }

        /// <summary>为参加世界周的角色结算一次功法与境界修为。</summary>
        internal void SettleWeek(Npc npc) => AddProgress(npc, PracticePerWeek(npc.GetWuXing()));

        /// <summary>
        /// 修改独立选择记录，不替换已保存的主功法。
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
                if (point.Type is CultivationPointType.CardDraw or CultivationPointType.Modifier ||
                    (point.Type == CultivationPointType.Card && !string.IsNullOrEmpty(point.RefId)))
                    GongFaMgr.Instance.Rewards.Unlock(npc, method, point, index, Soul);
            }
        }


        // ── 生命周期 ─────────────────────────────────────

        /// <summary>修炼状态随修士初始化。</summary>
        public void Init() { }

        /// <summary>保留世界启动回调</summary>
        public void Begin() { }

        /// <summary>成长由行动和世界周提交，不随秒表累加。</summary>
        public void Tick(float deltaTime) { }

        /// <summary>保留帧更新回调</summary>
        public void Update() { }

        /// <summary>保留渲染回调</summary>
        public void Render(float dt) { }

        /// <summary>释放修炼管理器实例</summary>
        public void End() => Instance = null;

        /// <summary>保存管理器灵魂的原身份和已生成值。</summary>
        public IEnumerator Save()
        {
            SaveMgr.Write(nameof(CultivationMgr), nameof(Soul), Soul);
            yield break;
        }

        /// <summary>读取灵魂数据并使用本次读档的新随机源。</summary>
        public IEnumerator Load()
        {
            Soul = SaveMgr.Read<SoulData>(nameof(CultivationMgr), nameof(Soul));
            yield break;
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
