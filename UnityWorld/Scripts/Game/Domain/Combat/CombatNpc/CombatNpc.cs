using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain.Combat
{
    /// <summary>
    /// 战斗参与者：继承自 Npc，附加战斗专用状态。
    /// 战斗内的所有变化（HP损耗、临时增益等）均记录在此实例上，
    /// 不直接影响大世界的原始 Npc 数据，结算后由 CombatResult 回写。
    ///
    /// </summary>
    public partial class CombatNpc : Npc,ICombatEntity
    {
        /// <summary>所属战斗阵营</summary>
        public CombatTeam Team { get; set; } = CombatTeam.None;

        /// <summary>对应的大世界角色</summary>
        public  Npc Owner{get;private set;}

        // 继承的卡牌/装配查询统一指向本场私有数据，避免相同 NPC Id 查询到世界仓库。
        /// <summary>本场战斗卡和出战数据</summary>
        protected override NpcCardData CardData => Backpack.CardData;
        /// <summary>本场战斗背包布局</summary>
        protected override NpcBackpackData BackpackData => Backpack.LayoutData;
        /// <summary>本场战斗背包</summary>
        public CombatBackpack Backpack { get; private set; } = null!;

        /// <summary>所属战斗场景引用</summary>
        public CombatScene Scene { get; set; }

        // ── 战斗状态 ──────────────────────────────────────────

        /// <summary>当前战斗状态（行动中/已被击败/逃跑/跳过/已阵亡）</summary>
        public CombatantStatus Status { get; set; } = CombatantStatus.Active;

        /// <summary>是否可以继续参与战斗</summary>
        public bool IsActive => Status == CombatantStatus.Active;

        /// <summary>按名称累计的计时值</summary>
        public Dictionary<string, float> Ticks { get ; set ; } = new();

        /// <summary>校验配装后快照角色属性、背包和装备。校验失败时返回 null。</summary>
        public static CombatNpc CreateCombatNpc(Npc npc)
        {
            var result = ValidationMgr.Instance!.Validate("准备进战", npc.ValidateBackpackLayout);
            return result.Success ? CreateCombatNpc(npc, npc.GetCombatCardSnapshot()) : null;
        }

        internal static CombatNpc CreateCombatNpc(Npc npc, NpcCardData snapshot)
        {
            CombatNpc combatNpc = new CombatNpc(npc.Id);
            combatNpc.Stats = npc.Stats.Snapshot();
            combatNpc.Owner = npc;
            combatNpc.Backpack = new CombatBackpack(npc.GetBackpackSnapshot(), snapshot, NpcSystemBackpack.GetMainDefinition(snapshot));
            combatNpc.Backpack.Owner = combatNpc;
            combatNpc._initialCards.UnionWith(combatNpc.CardData.AllCardIds);
            // 先从世界卡快照取装备底值，随后所有招式读本场装备。
            combatNpc.SnapshotEquipment(npc);
            combatNpc.CardData.AllCards = combatNpc.CardData.AllCards
                .Select(c => (Card)CombatCard.CreateFromData(c)).ToList();
            combatNpc.Ticks.Add("Main",0);

            return combatNpc;
        }

        // ── 卡组 ──────────────────────────────────────────────

        /// <summary>唯一待发位置；null 表示空槽。</summary>
        public ContestData PendingSlot { get; private set; }

        /// <summary>本批已付费、等待批末处理的射击或后招。</summary>
        internal (ContestData Contest, ContestData Previous, CombatNpc Target) RowContest { get; set; }

        /// <summary>待结算的伤害队列</summary>
        private Queue<DamageInfo> damageInfos { get; set; } = new();

        /// <summary>是否有待结算的伤害或场上卡变化。</summary>
        internal bool HasPendingCombatChanges => damageInfos.Count > 0 || _changes.Count > 0;

        /// <summary>推进活跃角色的计时、状态和场上卡</summary>
        public void Tick()
        {
            if (!IsActive) return;
            Ticks["Main"]++;
            ModifierTick();
            foreach (var card in Field) card.Tick();
        }

        /// <summary>按当前资源重新加载场上卡状态</summary>
        public void Refresh()
        {
            foreach (var card in Field) card.ReLoad();
        }

        // ── 目标 ──────────────────────────────────────────────

        /// <summary>
        /// 当前战斗目标（单向引用）。
        /// Target 被击败/逃跑后需由 CombatScene 重新分配。
        /// </summary>
        protected CombatNpc Target { get; set; } = null;


        // ── 构造 ──────────────────────────────────────────────

        /// <summary>以世界角色编号构造对应的战斗角色</summary>
        public CombatNpc(int id) : base(id)
        {
            
        }

        /// <summary>
        /// 获取属性最终值（含全场 Modifier OnModifierStat hook 贡献）。
        /// 战斗内需要光环/被动效果生效的属性读取使用此方法。
        /// hook 内部读属性应使用 Stats.Get()（裸值）避免递归。
        /// </summary>
        public override float GetStat(string statId)
        {
            // 公式中的气血、气感等依赖也走本次查询，避免只修正最外层的上限。
            return Scene == null || Stats == null ? base.GetStat(statId)
                : Stats.GetModified(statId, id => Scene.CollectModifierStat(this, id));
        }

        /// <summary>按入队顺序结算伤害</summary>
        public void DealDamage()
        {
            while (damageInfos.Count > 0)
            {
                ApplyDamage(damageInfos.Dequeue());
            }

        }

        /// <summary>
        /// 应用伤害，自动检测击败条件。
        /// </summary>
        public void ApplyDamage(DamageInfo info)
        {
            using var presentationOrigin = Scene.EnterPresentationOrigin(info.PresentationOrigin);
            // 守方减伤管线
            var ctx = new APIContext { Caster = this, SourceCard = info.SourceCard, Scene = Scene };
            ctx.Set("DamageInfo", info);
            if (info.Damage > 0) ModifyHook("DamageIn", ctx);
            info.Damage = Math.Clamp(info.Damage, 0, int.MaxValue);

            var hpBefore = Hp;
            var shieldBefore = ShieldValue;
            var finalval = ApplyShieldAbsorb(ApplyFixedDamageReduction(info));
            if (finalval > 0) Hp -= finalval;
            int shieldAfter = ShieldValue;
            int absorbed = shieldBefore - shieldAfter;
            var charged = AccumulateShieldCharge(info, absorbed);
            // 先保存真实扣盾和扣血，再派发可能改变两者的玩法事件。
            Scene.RecordPresentation(CombatPresentationKind.DamageResolved, this, info.SourceCard, info.PresentationOrigin,
                damage: new DamagePresentation(info.SourceNpc?.Id, info.SourceCard == null ? null : CombatScene.PresentationCard(info.SourceCard),
                    Id, hpBefore, Hp, Math.Max(0, hpBefore - Hp), absorbed, info.damageType.ToString(), info.ElementType.ToString()));
            DispatchShieldExhausted(shieldBefore, shieldAfter, "Damage", info.SourceNpc, info.SourceCard);
            if (charged != null)
                foreach (var charge in charged) Scene.TriggerCombatEvent("OnShieldChargeReady", charge);
            if (finalval > 0)
            {
                Scene.TriggerCombatEvent("OnDamage" , new APIContext { Caster = this, SourceCard = info.SourceCard, Scene = Scene });
            }
            Log($"受到伤害: {finalval}，剩余 HP: {Hp}");

            if (Hp <= 0)
            {
                HandleHpZero(info);
            }
        }

        
        /// <summary>
        /// Shield 吸收：先扣盾再返回剩余伤害。
        /// </summary>
        private int ApplyShieldAbsorb(int damage)
        {
            if (ShieldValue <= 0 || damage <= 0) return damage;

            int absorbed = Math.Min(ShieldValue, damage);
            ApplyShieldChange(-absorbed);
            return damage - absorbed;
        }

        /// <summary>时钟到点后逐格结算当前批。只固定格序，占格和资源每次都取现场值。</summary>
        internal void ScanRow()
        {
            if (!IsActive) return;
            bool activationUsed = false;
            var batch = Backpack.ScanBatches[Backpack.BatchIndex];
            // 每批只记一次，即使没有卡牌发动也能核对跳圈与同 Tick 连扫。
            string position = batch.Mode switch
            {
                BackpackScanMode.TopDown => $"第{batch.Number + 1}行",
                BackpackScanMode.LeftToRight => $"第{batch.Number + 1}列",
                _ => batch.Number == 0 ? "功法本体" : $"第{batch.Number}圈"
            };
            Log($"扫描 Batch={Backpack.BatchIndex + 1}/{Backpack.BatchCount} {position} 起点={batch.Cells[0]} 格数={batch.Cells.Count}");
            foreach (var cell in batch.Cells)
            {
                // 先推进游标，资源回调里新移入当前格的牌也已越线。
                Backpack.ScannedIndex = Backpack.ScanOrder[cell];
                // 清尘监听可在原格补灵。本次访问不能立即吃掉回调刚放入的灵元。
                if (!Backpack.ClearManaDustAt(cell))
                {
                    Backpack.AssignManaAt(cell, Field);
                }
                if (Backpack.CardAt(cell) is not int id || !Backpack.IsCardCompleteAt(id, cell)) continue;
                Field.Single(c => c.Id == id).ResolveScanEnd(ref activationUsed);
            }
        }


        /// <summary>格式化角色编号和名称</summary>
        public override string ToString()
        {
            return  string.Format("Npc[{0}{1}]",Id,GetName());   
        }

        /// <summary>实例化卡组并初始化场上和候补卡</summary>
        public void PreStart()
        {
           // 从 Npc 读取卡组，实例化 Field
           InitDeck();
            foreach (var card in Field)
            {
                card.PreStart();
            }
            // Reserve 中的卡也执行 PreStart（初始化 Lua env），但不执行 Start
            foreach (var card in Reserve)
            {
                card.PreStart();
            }
        }

        /// <summary>初始化角色战斗数值并启动场上卡</summary>
        public void Start()
        {
            foreach (var card in Field)
            {
                card.Start();
            }
            // 在场被动先激活，开战时按含光环的上限初始化 HP、MP。
            InitData();
        }


        /// <summary>取消待发拼点，调用在场卡收尾并处理变更</summary>
        public void End()
        {
            if (Scene?.IsFinished != true) throw new InvalidOperationException("只有确定战斗结果后才能执行战末回调。");
            CancelPending("CombatEnded");
            // 战斗可能在两个末格之间结束。让仍在场的持续效果也能完成本场收尾。
            var ending = Field.ToArray();
            foreach (var card in ending)
            {
                var ctx = new APIContext { Caster = this, SourceCard = card, Scene = Scene };
                card.InvokeOwnHook("OnCombatEnd", ctx);
                card.DispatchKeywordHooks("OnCombatEnd", ctx, acceptDestruction: true);
            }
            DealFieldChange();
        }
        /// <summary>清理本场角色和所属卡牌的独立监听。</summary>
        public void Cleanup()
        {
            foreach (var trigger in _triggerRefCounts.Keys)
                EventMgr.Instance?.RemoveEvent(trigger, GetModifierScope(), _modifierTriggerListener);
            _triggerRefCounts.Clear();
            foreach (var card in CardData.AllCards.OfType<CombatCard>()) card.Cleanup();
        }

        /// <summary>将消息写入战斗追踪或静态战斗日志</summary>
        public void Log(string msg)
        {
            if (Scene != null) Scene.Trace(this, msg);
            else CombatScene.Log($"[Npc|{GetName()}]{msg}");
        }



    }
}
