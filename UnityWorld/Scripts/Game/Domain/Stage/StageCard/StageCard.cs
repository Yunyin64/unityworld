using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    //这个文件只允许做，StageCard的时序、核心方法。不允许新加变量和功能，尤其是私有的。
    /// <summary>局内卡的创建、发动、结算与离场时序。</summary>
    public sealed partial class StageCard : Card, IStageEntity, ILuaBindable
    {
        /// <summary>从世界卡复制的局内独立数据</summary>
        private CardBaseData stageBaseData = new();
        /// <summary>局内独立快照，Lua 派生关键词和临时修改不会污染世界卡。</summary>
        public override CardBaseData BaseData => stageBaseData;

        /// <summary>持有这张局内卡的角色。</summary>
        public StageNpc Owner;

        /// <summary>该卡实际占据主功法固定格。</summary>
        public bool IsMainCard() => Owner?.Backpack.IsMainCard(Id) == true;
        /// <summary>该卡实际占据本命物本体格。</summary>
        public bool IsVitalCard() => Owner?.Backpack.IsVitalCard(Id) == true;

        /// <summary>持有者所在的场景。</summary>
        public Stage Scene
        {
            get => Owner?.Scene;
            set => Owner.Scene = value;
        }

        /// <summary>本卡当前的局内阶段。</summary>
        public StageCardPhase Phase { get; private set; } = StageCardPhase.Waiting;

        /// <summary>读取当前阶段，保留旧调用签名。</summary>
        public StageCardPhase GetPhase(StageCardPhase phase) => Phase;

        /// <summary>检查本卡所处的阶段。</summary>
        public bool CheckPhase(StageCardPhase phase) => Phase == phase;
        /// <summary>更新本卡所处的阶段。</summary>
        public void SetPhase(StageCardPhase phase)
        {
            if (!Enum.IsDefined(phase)) { Log($"未知卡牌阶段 {(int)phase}"); return; }
            if (Phase == phase) return;
            var previous = Phase;
            Phase = phase;
            Scene?.RecordCardChange(this, nameof(Phase), previous, phase);

            CallMainKeyword("OnPhaseChanged", CreateCtx(), previous);
        }

        /// <summary>
        /// 设置卡牌 Phase（供 Lua 调用）。
        /// 将字符串解析为 StageCardPhase 枚举，解析失败时输出错误日志且不改变 Phase。
        /// </summary>
        public void SetPhase(string phaseName)
        {
            if (Enum.TryParse<StageCardPhase>(phaseName, out var phase)) SetPhase(phase);
            else Log($"SetPhase 失败：无法解析 '{phaseName}' 为 StageCardPhase");
        }

        /// <summary>本场卡牌按名称保存的计时值。</summary>
        public Ticks Ticks { get; } = new();

        /// <summary>本场成功发动的总次数。</summary>
        public int UseCount { get; private set; }
        /// <summary>本场执行 Apply 的总次数。</summary>
        public int ApplyCount { get; private set; }

        /// <summary>从世界卡复制本场使用的数据和属性。</summary>
        public static StageCard CreateFromData(Card card)
        {
            var stageCard = new StageCard();
            stageCard.Id = card.Id;
            stageCard.DefineId = card.DefineId;
            stageCard.DisplayName = card.DisplayName;
            stageCard.ParentCardId = card.ParentCardId;
            stageCard.stageBaseData = card.BaseData.Clone();
            stageCard.stageKeywords = card.KeywordData.Clone();
            if (GongFaMgr.Instance?.GetById(card.Id) is { } method)
            {
                stageCard.GongFaPoints = method.CurrentPoint;
                stageCard.GongFaStatModifiers = Stage.PresentationCopy(method.GetStatModifiers());
            }
            stageCard.InitialConsumeStack = stageCard.ConsumeStack;
            stageCard.Stats = card.Stats.Snapshot();
            stageCard.currentAmount = stageCard.GetAmountMax();
            return stageCard;
        }

        /// <summary>创建只存在于本场中的卡牌实例。</summary>
        internal static StageCard CreateFromDefine(CardDefine define)
        {
            var data = CardMgr.CreateBaseData(define);
            var keywords = CardMgr.Instance.KeywordSystem.CreateData(define);
            var id = CardMgr.Instance.Soul.NewId();
            var card = new StageCard
            {
                Id = id,
                DefineId = define.ID,
                DisplayName = define.DisplayName,
                ParentCardId = id,
                Stats = new StatBlock(),
                stageBaseData = data,
                stageKeywords = keywords
            };
            card.InitialConsumeStack = card.ConsumeStack;
            card.currentAmount = card.GetAmountMax();
            return card;
        }

        /// <summary>初始化本卡脚本并执行入场前回调。</summary>
        public void PreStart()
        {
            InitializeLuaCards();
            CallMainKeyword("OnCardPreStart", CreateCtx());
        }

        /// <summary>开始在场生命周期，激活常驻被动。</summary>
        public void Start()
        {
            StartCardBuffTriggers();
            CallMainKeyword("OnCardStart", CreateCtx());
        }

        /// <summary>推进本卡的脚本、关键词与修正器。</summary>
        public void Tick()
        {
            ReLoad();
            CallMainKeyword("OnCardTick", CreateCtx());
            CardModifierTick();
            HookUse.Clear();
            Ticks.Tick();
        }

        /// <summary>将已完成结算的卡恢复为等待状态。</summary>
        public void ReLoad()
        {
            if (Phase == StageCardPhase.Finished) SetPhase(ChargePhase);
        }

        /// <summary>只有实际扫描才通知末格结果。两种入口均以发动卡作为本次效果来源。</summary>
        private void Use(IReadOnlyList<ElementType> paidMana, APIContext trigger)
        {
            // 脚本可在广播真正分派前移动卡。使用事件的方位始终取提交发动时的布局。
            var useContext = trigger == null ? CreateCtx() : trigger.CreateContextFromCard(this, Scene);
            useContext.EventPlacements = Owner.Backpack.SnapshotPlacements();
            DispatchManaUsed(paidMana, trigger);
            if (trigger == null) CallMainKeyword("OnScanEnd", useContext, true);
            else CallMainKeyword("OnEventUse", useContext);
            var contest = submittedContest;
            if (contest != null)
            {
                Scene.AssignEventChain(useContext);
                contest.Context = useContext;
                useContext.Set("ContestType", contest.ContestType.ToString());
                useContext.Set("IsAttack", contest.IsAttackType);
                submittedContest = null;
            }
            Scene.TriggerEvent("OnUse", useContext);
            if (contest != null && Scene is Combat.CombatStage) CommitContest(contest);
            else if (AwaitingApply) ApplyEffect(trigger);
        }

        /// <summary>结算一次卡牌效果，入槽的卡在对拼或直击后从这里继续。</summary>
        public void Apply() => ApplyEffect(null);

        internal void ApplyEffect(APIContext trigger)
        {
            if (Phase is not (StageCardPhase.Active or StageCardPhase.InPending)) return;
            if (CallMainKeyword("ApplyEndPhase") is not StageCardPhase endPhase) return;

            using var activation = Scene.BeginActivation(this, trigger);
            using var presentation = Scene.BeginPresentationEffect(this, "Apply", active: true);
            SetPhase(StageCardPhase.Applying);
            ApplyCount++;
            Scene.RecordCardChange<int?>(this, nameof(ApplyCount), ApplyCount - 1, ApplyCount);
            CallLua("Apply", trigger?.CreateContextFromCard(this, Scene));
            Scene.TriggerEvent("OnApply", trigger == null ? CreateCtx() : trigger.CreateContextFromCard(this, Scene));
            if (Phase == StageCardPhase.Applying)
                SetPhase(endPhase);
            presentation?.Complete();
        }

        /// <summary>退出局内场地，结束被动状态和监听。</summary>
        public void End()
        {
            if (!IsPending) SetPhase(StageCardPhase.Waiting);
            StopCardBuffTriggers();
        }
    }
}
