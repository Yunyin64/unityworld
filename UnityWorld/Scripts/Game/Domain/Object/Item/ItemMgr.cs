using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Item 运行时管理器：扁平全局表（cardId → Item），
    /// 负责所有 Item 实例的 Add/Remove/Get/全局遍历。
    /// </summary>
    public class ItemMgr : DomainMgrBase<Item>, ISoulBase
    {
        /// <summary>单例</summary>
        public static ItemMgr Instance { get; private set; }

        /// <summary>管理器的基础实体数据</summary>
        public SoulData Soul { get; set; }

        /// <summary>按种子初始化实体数据并登记管理器</summary>
        public ItemMgr(int seed = 12345)
        {
            Soul = new SoulData(seed);
            Instance = this;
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

        /// <summary>清空物品实例并释放管理器</summary>
        public override void End()
        {
            _allEntities.Clear();
            Instance = null;
        }

        /// <summary>保存管理器灵魂的原身份和已生成值。</summary>
        public override IEnumerator Save()
        {
            SaveMgr.Write(nameof(ItemMgr), nameof(Soul), Soul);
            var ids = SaveMgr.FormalCardIds(CardMgr.Instance);
            SaveMgr.Write(nameof(ItemMgr), "Items", GetAll().Where(item => ids.Contains(item.Id))
                .ToDictionary(item => item.Id, item => item.DefineId));
            yield break;
        }

        /// <summary>读取灵魂数据并使用本次读档的新随机源。</summary>
        public override IEnumerator Load()
        {
            Soul = SaveMgr.Read<SoulData>(nameof(ItemMgr), nameof(Soul));
            foreach (var (id, _, key) in SaveMgr.ReadAttachments<string>(nameof(ItemMgr), "Items"))
            {
                var define = SaveMgr.RequireDefinition(ItemDefineMgr.Instance.Get(key), id, key);
                Add(id, Item.FromDefine(id, define));
            }
            yield break;
        }

        /// <summary>
        /// 从 ItemDefine 创建运行时实例并注册
        /// </summary>
        public Item InstantiateFromDefine(int id, ItemDefine define)
        {
            var item = Item.FromDefine(id, define);
            Add(item.Id, item);
            return item;
        }

        /// <summary>从来源持有的物品卡中等概率、不放回地抽取，每张按定义发一份。返回实际发放的定义 ID，不扣来源库存。</summary>
        public IReadOnlyList<string> Drop(Npc source, Npc receiver, int count = 1)
        {
            var pool = source.InventoryData.GetAllItems();
            var drops = new List<string>();
            while (drops.Count < count && pool.Count > 0)
            {
                int index = Soul.Random(0, pool.Count);
                // 补入已有堆时也只记录这次获得的一份。
                drops.Add(receiver.GainCard(pool[index].DefineId).DefineId);
                pool.RemoveAt(index);
            }
            return drops;
        }

        /// <summary>日志输出</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("[ItemMgr] 物品运行时管理器 | Item={0}", Count);
        }
    }
}
