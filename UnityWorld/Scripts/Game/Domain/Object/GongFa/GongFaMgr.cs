using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// GongFa 运行时管理器：扁平全局表（cardId → GongFa），
    /// 负责所有 GongFa 实例的 Add/Remove/Get/全局遍历。
    /// </summary>
    public class GongFaMgr : DomainMgrBase<GongFa>,ISoulBase
    {
        /// <summary>单例</summary>
        public static GongFaMgr Instance { get; private set; }

        /// <summary>管理器的基础实体数据</summary>
        public SoulData Soul { get; set; }     


        /// <summary>按种子初始化实体数据并登记管理器</summary>
        public GongFaMgr(int seed = 12345)
        {
            Soul = new SoulData(seed);
            Instance = this;
        }


        /// <summary>本管理器持有的实例奖励系统。</summary>
        public GongFaSystemReward Rewards { get; } = new();

        /// <summary>按功法卡实例管理修炼加成。</summary>
        public GongFaSystemStat Stats { get; } = new();

        /// <summary>登记功法并为其创建独立的奖励记录。</summary>
        public override bool Add(int id, GongFa method)
            => Register(id, method, new GongFaRewardData());

        private bool Register(int id, GongFa method, GongFaRewardData rewards)
        {
            if (id != method.Id) return false;
            if (ReferenceEquals(GetById(id), method)) return true;
            Rewards.Register(id, rewards);
            Stats.Register(id, rewards);
            return base.Add(id, method);
        }

        /// <summary>注销功法时一并撤销待领奖励。</summary>
        public override void Remove(int id)
        {
            Stats.Unregister(id);
            Rewards.Unregister(id);
            base.Remove(id);
        }

        // ── 生命周期 ────────────────────────────────────────

        /// <summary>保留管理器初始化入口</summary>
        public override void Init() { }

        /// <summary>保留世界启动回调</summary>
        public override void Begin() { }

        /// <summary>保留时步回调</summary>
        public override void Tick(float deltaTime) { }

        /// <summary>保留帧更新回调</summary>
        public override void Update() { }

        /// <summary>保留渲染回调</summary>
        public override void Render(float dt) { }

        /// <summary>清空功法实例并释放管理器</summary>
        public override void End()
        {
            Stats.Clear();
            Rewards.Clear();
            _allEntities.Clear();
            Instance = null;
        }

        /// <summary>保存管理器灵魂的原身份和已生成值。</summary>
        public override IEnumerator Save()
        {
            SaveMgr.Write(nameof(GongFaMgr), nameof(Soul), Soul);
            var ids = SaveMgr.FormalCardIds(CardMgr.Instance);
            var books = GetAll().Where(book => ids.Contains(book.Id)).ToDictionary(book => book.Id, book => book.Data);
            SaveMgr.Write(nameof(GongFaMgr), "Books", books);
            Rewards.Save(books.Keys);
            yield break;
        }

        /// <summary>读取灵魂数据并使用本次读档的新随机源。</summary>
        public override IEnumerator Load()
        {
            Soul = SaveMgr.Read<SoulData>(nameof(GongFaMgr), nameof(Soul));
            var books = SaveMgr.ReadAttachments<GongFaData>(nameof(GongFaMgr), "Books").ToArray();
            var rewards = GongFaSystemReward.Load();
            SaveMgr.RequireRows(books.Select(book => book.Id).ToHashSet(), rewards, "GongFaMgr.Rewards");
            foreach (var (id, key, data) in books)
            {
                var define = SaveMgr.RequireDefinition(CultivationDefineMgr.Instance.Get(key), id, key);
                SaveMgr.ValidateRewards(id, define, rewards[id]);
                Register(id, new GongFa { Id = id, DefineId = key, DisplayName = define.DisplayName, Data = data }, rewards[id]);
            }
            yield break;
        }

        /// <summary>按配置创建功法并使用指定编号注册实例</summary>
        public GongFa InstantiateFromDefine(int id,CultivationDefine define)
        {
            // 创建 GongFa 实例，Id = card.Id
            var slot = new GongFa
            {
                Id = id,
                DefineId = define.ID,
                DisplayName = define.DisplayName,
                CurrentPoint = 0
            };
            // 注册到 GongFaMgr 全局表
            Add(slot.Id, slot);

            return  slot;
        }
        /// <summary>日志输出</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("[GongFaMgr] 功法运行时管理器 | GongFa={0}", Count);
        }
    }
}
