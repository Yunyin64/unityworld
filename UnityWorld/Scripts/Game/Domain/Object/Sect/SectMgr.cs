using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Save;

namespace UnityWorld.Game.Domain
{
    /// <summary>统一管理本局组织的实例、基础资料和成员名册。</summary>
    public sealed class SectMgr : DomainMgrBase<Sect>, ISoulBase
    {
        private Dictionary<int, string> pending = [];

        /// <summary>当前世界的组织管理器。</summary>
        public static SectMgr Instance { get; private set; }

        /// <summary>为新组织分配世界实例编号。</summary>
        public SoulData Soul { get; private set; }

        /// <summary>按组织编号保存基础资料。</summary>
        public SectSystemData DataSystem { get; } = new();

        /// <summary>按组织编号管理成员关系。</summary>
        public SectSystemMember MemberSystem { get; } = new();

        /// <summary>从现有名册查出此人加入的全部组织。</summary>
        public Sect[] GetByMember(int npcId) => GetAll().Where(sect => sect.HasMember(npcId)).ToArray();

        internal SectMgr(int seed)
        {
            Soul = new SoulData(seed);
            Instance = this;
        }

        /// <summary>从定义创建空名册组织，成员由调用方随后接收。</summary>
        public Sect Create(string defineId)
        {
            var define = SectDefineMgr.Instance.Require(defineId);
            return Register(new Sect(Soul.NewId(), define.ID), DataSystem.CreateData(define), new());
        }

        /// <summary>接入尚未登记的组织并装配初始资料，拒绝编号不符或重复接入。</summary>
        public override bool Add(int id, Sect sect)
        {
            if (id != sect.Id || GetById(id) != null) return false;
            Register(sect, DataSystem.CreateData(SectDefineMgr.Instance.Require(sect.DefineId)), new());
            return true;
        }

        private Sect Register(Sect sect, SectBaseData data, SectMemberData members)
        {
            sect.Stats = StatMgr.Instance.CreateBlock(sect.Id, typeof(Sect));
            DataSystem.Register(sect, data);
            MemberSystem.Register(sect, members);
            base.Add(sect.Id, sect);
            return sect;
        }

        /// <summary>注销组织和名册，修士仍由 NPC 管理器持有。</summary>
        public override void Remove(int id)
        {
            if (GetById(id) == null) return;
            MemberSystem.Unregister(id);
            DataSystem.Unregister(id);
            StatMgr.Instance.RemoveBlock(id, typeof(Sect));
            base.Remove(id);
        }

        /// <summary>管理器初始化时不自动创建玩家组织。</summary>
        public override void Init() { }
        /// <summary>正式开局才绑定玩家组织。</summary>
        public override void Begin() { }
        /// <summary>组织资料和名册无需逐帧更新。</summary>
        public override void Tick(float deltaTime) { }
        /// <summary>本系统没有帧末操作。</summary>
        public override void Update() { }
        /// <summary>组织不直接参与渲染。</summary>
        public override void Render(float dt) { }

        /// <summary>清理本局组织、两张系统表和未接入的读档记录。</summary>
        public override void End()
        {
            foreach (int id in _allEntities.Keys.ToArray()) Remove(id);
            pending.Clear();
            if (ReferenceEquals(Instance, this)) Instance = null;
        }

        /// <summary>保存组织的编号、定义、属性和两张系统表。</summary>
        public override IEnumerator Save()
        {
            SaveMgr.ValidateSects(this);
            SaveMgr.Write(nameof(SectMgr), nameof(Soul), Soul);
            SaveMgr.Write(nameof(SectMgr), "Sects", GetAll().ToDictionary(sect => sect.Id, sect => sect.DefineId));
            SaveMgr.Write(nameof(SectMgr), "Stats", GetAll().ToDictionary(sect => sect.Id, sect => sect.Stats.SaveEntries()));
            SaveMgr.WriteAllTables(this);
            yield break;
        }

        /// <summary>暂存组织身份和对应资料，等待所有修士完成登记。</summary>
        public override IEnumerator Load()
        {
            Soul = SaveMgr.Read<SoulData>(nameof(SectMgr), nameof(Soul));
            pending = SaveMgr.ReadTable<string>(nameof(SectMgr), "Sects");
            SaveMgr.ReadAllTables(this, pending.Keys.ToHashSet());
            yield break;
        }

        /// <summary>按原编号与名册接回组织，不调用新局、出生或培养入口。</summary>
        public override void AfterLoad()
        {
            var stats = SaveMgr.ReadStats(nameof(SectMgr), pending.Keys.ToHashSet());
            foreach (var (id, defineId) in pending)
            {
                var sect = Register(new Sect(id, defineId), DataSystem.PendingData[id], MemberSystem.PendingData[id]);
                sect.Stats.RestoreEntries(stats[id]);
            }
            SaveMgr.ValidateSects(this);
            pending.Clear();
        }
    }
}
