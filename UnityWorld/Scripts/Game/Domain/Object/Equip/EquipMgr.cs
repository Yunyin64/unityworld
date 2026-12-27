using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Equip 运行时管理器：扁平全局表（cardId → Equip），
    /// 负责所有 Equip 实例的 Add/Remove/Get/全局遍历。
    /// </summary>
    public class EquipMgr : DomainMgrBase<Equip>,ISoulBase
    {
        /// <summary>单例</summary>
        public static EquipMgr Instance { get; private set; }

        /// <summary>管理器的基础实体数据</summary>
        public SoulData Soul { get; set; }


        /// <summary>按种子初始化实体数据并登记管理器</summary>
        public EquipMgr(int seed = 12345)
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

        /// <summary>清空装备实例并释放管理器</summary>
        public override void End()
        {
            _allEntities.Clear();
            Instance = null;
        }

        /// <summary>保存管理器灵魂的原身份和已生成值。</summary>
        public override IEnumerator Save()
        {
            SaveMgr.Write(nameof(EquipMgr), nameof(Soul), Soul);
            var ids = SaveMgr.FormalCardIds(CardMgr.Instance);
            SaveMgr.Write(nameof(EquipMgr), "Equipment", GetAll().Where(item => ids.Contains(item.Id))
                .ToDictionary(item => item.Id, item => new SaveModel.EquipRecord(item.DefineId, item.DisplayName,
                    item.Size, item.Attack, item.Defend, item.Speed, item.Amount, item.FormList)));
            yield break;
        }

        /// <summary>读取灵魂数据并使用本次读档的新随机源。</summary>
        public override IEnumerator Load()
        {
            Soul = SaveMgr.Read<SoulData>(nameof(EquipMgr), nameof(Soul));
            foreach (var (id, _, row) in SaveMgr.ReadAttachments<SaveModel.EquipRecord>(nameof(EquipMgr), "Equipment"))
            {
                SaveMgr.RequireDefinition(EquipDefineMgr.Instance.Get(row.DefineId), id, row.DefineId);
                Add(id, new Equip
                {
                    Id = id, DefineId = row.DefineId, DisplayName = row.DisplayName, Size = row.Size,
                    Attack = row.Attack, Defend = row.Defend, Speed = row.Speed, Amount = row.Amount, FormList = row.FormList
                });
            }
            yield break;
        }

        /// <summary>日志输出</summary>
        public void Log()
        {
            LogMgr.Instance.Dbg("[EquipMgr] 装备运行时管理器 | Equip={0}", Count);
        }
    }
}
