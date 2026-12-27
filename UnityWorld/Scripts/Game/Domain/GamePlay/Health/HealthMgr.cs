using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain.Combat;
using UnityWorld.Game.World;

namespace UnityWorld.Game.Domain
{
    /// <summary>负责伤势生成、每周折寿、疗伤与延寿。个人状态由 NPC 持有。</summary>
    public sealed class HealthMgr : IGameplayMgrBase
    {
        /// <summary>当前世界的健康玩法。</summary>
        public static HealthMgr Instance { get; private set; }

        /// <summary>装配时绑定本世界，卡牌定义在初始化时才可用。</summary>
        public HealthMgr() => Instance = this;

        /// <summary>管理器名称。</summary>
        public string Name => nameof(HealthMgr);

        /// <summary>管理器职责。</summary>
        public string Desc => "修士健康、伤势和寿数";

        /// <summary>启动时只检查实际会生成的伤势，试验卡不参与选伤。</summary>
        public void Init()
        {
            var cards = CardDefineMgr.Instance;
            cards.ValidateWound(WoundRules.Severe, 2);
            foreach (var element in ElementType.GeneratingCycle)
                cards.ValidateWound(WoundRules.Elemental(element), 1);
            foreach (var type in new[] { DamageType.Zhan, DamageType.Ci, DamageType.Da, DamageType.SheJi })
                cards.ValidateWound(WoundRules.Physical(type), 1);
        }

        /// <summary>新开和读档均不补算周数。</summary>
        public void Begin() { }

        /// <summary>年龄只随实际耗周推进。</summary>
        public void Tick(float deltaTime) { }

        /// <summary>保留帧更新入口。</summary>
        public void Update() { }

        /// <summary>保留渲染入口。</summary>
        public void Render(float dt) { }

        /// <summary>释放当前世界引用。</summary>
        public void End() => Instance = null;

        /// <summary>记录已经登记健康数据的角色数量。</summary>
        public void Log() => LogMgr.Instance.Dbg("[HealthMgr] 健康记录 {0} 条", NpcMgr.Instance.HealthSystem.RegisteredCount);

        // 练气按境界 ID 识别，其他身份保留原有的 80 年初值。
        internal long GetBaseLifespanWeeks(string realmId) =>
            (realmId == "ling_qi_refining" ? 300L : 80L) * WorldDate.WeeksPerYear;

        // 双来源轻伤只抽一次，使用舞台自己的随机序列，回放和收功都不再选伤。
        internal string ResolveWoundCardId(DamageInfo hit, int constitution, Func<int, int> randomIndex)
        {
            if (hit.Damage > constitution) return WoundRules.Severe;
            if (hit.ElementType.IsBasic && (hit.damageType == DamageType.None || randomIndex(2) == 0))
                return WoundRules.Elemental(hit.ElementType);
            return WoundRules.Physical(hit.damageType);
        }

        /// <summary>一个实例只随正式持卡计算一次，待腾位列表不重复累加。</summary>
        public int GetWeeklyWoundLoss(Npc npc)
        {
            int loss = 0;
            foreach (var card in NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCards)
                if (card.WoundData is { } wound) loss += wound.Size;
            return loss;
        }

        internal void SettleWeek(Npc npc) =>
            NpcMgr.Instance.HealthSystem.AdvanceWeek(npc.Id, GetWeeklyWoundLoss(npc));

        /// <summary>预览当前可选的疗程。零表示该档没有可治伤势，查询时不抽目标。</summary>
        public (int Light, int Severe) GetHealWeeks(Npc npc)
        {
            if (npc.PracticeData.CurrentRealmId != "ling_qi_refining") return (0, 0);
            int light = 0, severe = 0;
            foreach (var card in NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCards)
            {
                switch (card.WoundData?.Size)
                {
                    case 1: light = 4; break;
                    case 2: severe = 12; break;
                }
            }
            return (light, severe);
        }

        internal (int? WoundId, string Issue) TryHeal(Train train, int cardId, WorldDate expected, int? size)
        {
            var actions = BehaviorMgr.Instance;
            var (action, _, issue) = actions.PrepareTrainingCard(train, cardId, expected, BehaviorMgr.HealId, "闭关疗伤");
            if (action == null) return (null, issue);
            var actor = train.Actor;
            var (light, severe) = GetHealWeeks(actor);
            if (light == 0 && severe == 0) return (null, "没有可治疗的伤势。");
            if (size == null && light > 0 && severe > 0) return (null, "请选择一格伤或两格伤。");
            size ??= light > 0 ? 1 : 2;
            int weeks = size switch { 1 => light, 2 => severe, _ => 0 };
            if (weeks == 0) return (null, "所选伤势已变化，请重新选择。");

            var after = expected.AfterWeeks(weeks);
            var wounds = actor.GetAllCards().Where(c => c.WoundData?.Size == size).ToArray();
            var target = wounds.Length == 1 ? wounds[0] : wounds[actor.Soul.Random(0, wounds.Length)];
            // 最后一周仍计算这张伤势，行为完成时才按原卡号移除。
            actions.CommitBasic(action, train, after, () => actor.RemoveCard(target));
            return (target.Id, "");
        }

        /// <summary>服用本人实际持有的一份延寿丹。药效由物品定义给出，单位为周。</summary>
        public bool TryUseLongevityPill(Npc npc, int cardId)
        {
            if (WorldMgr.IsSavingOrLoading || !ReferenceEquals(NpcMgr.Instance.GetById(npc.Id), npc) || !npc.IsAlive)
                return false;
            var card = NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCards.Find(c => c.Id == cardId);
            if (card == null || !card.IsItemCard || !card.IsPill || !card.IsConsume || card.GetStack() <= 0)
                return false;
            int weeks = ItemDefineMgr.Instance.Get(card.GetItem().DefineId).ExtensionWeeks;
            if (weeks <= 0) return false;
            NpcMgr.Instance.InventorySystem.ConsumeOne(npc, card);
            NpcMgr.Instance.HealthSystem.ExtendLife(npc.Id, weeks);
            return true;
        }
    }
}
