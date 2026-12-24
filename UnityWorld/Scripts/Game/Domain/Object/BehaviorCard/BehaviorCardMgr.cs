using System.Collections;
using UnityWorld.Core;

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
        public override void Add(int id, BehaviorCard behavior)
        {
            if (id != behavior.Id) throw new ArgumentException("行为卡实例编号与所属卡牌不符。", nameof(id));
            if (GetById(id) is { } existing)
            {
                if (ReferenceEquals(existing, behavior)) return;
                throw new InvalidOperationException($"卡牌 {id} 已绑定行为 {existing.DefineId}。");
            }
            base.Add(id, behavior);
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

        /// <summary>结束存档流程，当前无写入。</summary>
        public override IEnumerator Save() { yield break; }

        /// <summary>结束读档流程，当前无读取。</summary>
        public override IEnumerator Load() { yield break; }

        /// <summary>记录已绑定行为的卡牌数。</summary>
        public void Log() => LogMgr.Instance.Dbg("[BehaviorCardMgr] Cards={0}", Count);
    }
}
