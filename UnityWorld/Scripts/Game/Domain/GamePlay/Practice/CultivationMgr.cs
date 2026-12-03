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
        /// 为 NPC 添加并激活功法。
        /// 添加后遍历功法节点，对已解锁的 Card 类型节点自动发牌到 NPC 卡组。
        /// </summary>
        public void AddCultivation(Npc npc, string defineId, int currentPoint = -1)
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

            var card = npc.GainCard(defineId);
            var gongfa = GongFaMgr.Instance.InstantiateFromDefine(card.Id, define);
            npc.AddGongFa(gongfa);
            gongfa.CurrentPoint = point;
            // 遍历功法节点，对已解锁的 Card 类型节点发牌
            GrantCardsFromCultivation(npc, define, point);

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
        /// 为 NPC 当前修炼功法增加修炼点数，解锁达到阈值的新节点并发牌。
        /// </summary>
        /// <returns>实际增加的点数（已满则返回 0）</returns>
        public int AddProgress(Npc npc, int amount)
        {

            var slot = npc.GetNowGongFaData();
            if (slot == null || amount <= 0 ||
                !NpcMgr.Instance.CardSystem.GetWorldData(npc).AllCardIds.Contains(slot.Id)) return 0;

            var define = CultivationDefineMgr.Instance?.Get(slot.DefineId);
            if (define == null) return 0;

            int oldPoint = slot.CurrentPoint;
            if (oldPoint >= define.MaxPoint) return 0;
            int delta = Math.Min(amount, define.MaxPoint - oldPoint);
            int newPoint = oldPoint + delta;

            slot.CurrentPoint = newPoint;

            // 检查新解锁的节点并发牌
            GrantCardsForRange(npc, define, oldPoint, newPoint);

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

        /// <summary>
        /// 遍历功法节点，对已解锁的 Card 类型节点自动发牌到 NPC 卡组
        /// </summary>
        private void GrantCardsFromCultivation(Npc npc, CultivationDefine define, int currentPoint)
        {
            GrantCardsForRange(npc, define, -1, currentPoint);
        }

        /// <summary>
        /// 对 (oldPoint, newPoint] 范围内解锁的 Card 节点发牌
        /// </summary>
        private void GrantCardsForRange(Npc npc, CultivationDefine define, int oldPoint, int newPoint)
        {
            if (define.Points == null) return;
            var cardMgr = CardMgr.Instance;
            if (cardMgr == null) return;


            foreach (var pt in define.Points)
            {
                if (pt.Threshold > newPoint) continue;
                if (pt.Threshold <= oldPoint) continue;

                if (pt.Type == CultivationPointType.Card && !string.IsNullOrEmpty(pt.RefId))
                {  
                    npc.GainCard(pt.RefId);
                    LogMgr.Instance.Dbg("[CultivationMgr] {0} {1}功法解锁卡牌 {2}", npc, define.ID,pt.RefId);
                    
                }
                // 后续扩展：BehaviorCard / Modifier / Story 类型在此追加分支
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
