using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>按世界卡实例 ID 管理行为附属实例。NPC 持有哪些卡由角色持卡系统记录。</summary>
    public sealed class BehaviorCardMgr : DomainMgrBase<BehaviorCard>
    {
        /// <summary>当前行为卡管理器。</summary>
        public static BehaviorCardMgr? Instance { get; private set; }

        /// <summary>登记当前管理器。</summary>
        public BehaviorCardMgr()
        {
            Instance = this;
        }

        /// <summary>按世界卡编号登记一次，禁止覆盖另一实例的使用记录。</summary>
        public override bool Add(int id, BehaviorCard behavior)
        {
            if (id != behavior.Id) return false;
            return ReferenceEquals(GetById(id), behavior) || base.Add(id, behavior);
        }

        /// <summary>保留初始化入口。</summary>
        public override void Init() { }

        /// <summary>保留启动入口。</summary>
        public override void Begin() { }

        /// <summary>行为实例由角色行为槽推进。</summary>
        public override void Tick(float deltaTime) { }

        /// <summary>保留帧更新入口。</summary>
        public override void Update() { }

        /// <summary>保留渲染入口。</summary>
        public override void Render(float dt) { }

        /// <summary>清理全部行为绑定。</summary>
        public override void End()
        {
            _allEntities.Clear();
            Instance = null;
        }

        /// <summary>只保存正式世界卡的使用记录。</summary>
        public override IEnumerator Save()
        {
            var ids = SaveMgr.FormalCardIds(CardMgr.Instance);
            SaveMgr.Write(nameof(BehaviorCardMgr), "Actions", GetAll().Where(card => ids.Contains(card.Id))
                .ToDictionary(card => card.Id, card => card.Data));
            yield break;
        }

        /// <summary>先按原卡号恢复次数，登记持卡时再绑定修士。</summary>
        public override IEnumerator Load()
        {
            foreach (var (id, key, data) in SaveMgr.ReadAttachments<BehaviorCardData>(nameof(BehaviorCardMgr), "Actions"))
            {
                var define = SaveMgr.RequireDefinition(BehaviorCardDataMgr.Instance.Get(key), id, key);
                Add(id, new BehaviorCard(id, define) { Data = data });
            }
            yield break;
        }

        /// <summary>记录已绑定行为的卡牌数。</summary>
        public void Log() => LogMgr.Instance.Dbg("[BehaviorCardMgr] Cards={0}", Count);
    }
}
