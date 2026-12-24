using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// NPC 修行数据系统：管理 NPC 的修行总数据（NpcCultivationData）
    /// 
    /// 职责：
    ///   - 管理 NpcCultivationData 的注册/查询（道途、寿元、属性、五行、功法数据、修炼进度）
    /// </summary>
    public class NpcSystemCultivation : NpcSystemBase<NpcCultivationData>
    {
        /// <summary>按角色编号保存的修行数据</summary>
        protected override Dictionary<int, NpcCultivationData> _dataTable { get; set; } = new();


        /// <summary>获取 NPC 的修行数据</summary>
        public NpcCultivationData? GetCultivation(int id)
            => _dataTable.TryGetValue(id, out var data) ? data : null;

        /// <summary>获取 NPC 的修行数据（通过 Npc 实体）</summary>
        public NpcCultivationData? GetCultivation(Npc npc)
            => GetCultivation(npc.Id);


        /// <summary>为 NPC 添加一个功法（通过 GongFa 实例，使用 gongFa.Id 操作索引）</summary>
        public void AddGongFa(NpcCultivationData data, GongFa gongFa)
        {
            data.GongFaData.AllSlotCardIds.Add(gongFa.Id);
            data.GongFaData.ActiveSlotCardIds.Add(gongFa.Id);
        }

        /// <summary>为 NPC 移除一个功法（通过 GongFa 实例，使用 gongFa.Id 操作索引）</summary>
        public void RemoveGongFa(NpcCultivationData data, GongFa gongFa)
        {
            data.GongFaData.AllSlotCardIds.Remove(gongFa.Id);
            data.GongFaData.ActiveSlotCardIds.Remove(gongFa.Id);
            data.PracticeData.NowGongFaCardIds.RemoveAll(id => id == gongFa.Id);
        }

        /// <summary>设置 NPC 当前修炼的功法（通过 GongFa 实例）</summary>
        public void SetNowGongFa(NpcCultivationData data, GongFa gongFa)
        {
            if (!data.GongFaData.ActiveSlotCardIds.Contains(gongFa.Id))
            {
                LogMgr.Instance.Warn("[NpcSystemCultivation] 无法设定当前功法 {0}，因为它未激活", gongFa.DefineId);
                return;
            }
            data.PracticeData.NowGongFaCardIds.Clear();
            data.PracticeData.NowGongFaCardIds.Add(gongFa.Id);
        }

        /// <summary>按角色持有的功法卡实例选择修炼目标，null 表示停练。</summary>
        public bool TrySetPracticeGongFa(Npc npc, int? cardId)
        {
            var held = NpcMgr.Instance.CardSystem.GetWorldData(npc);
            if (cardId is int id &&
                (GongFaMgr.Instance.GetById(id) is not { } method ||
                !held.AllCards.Any(card => card.Id == id && card.DefineId == method.DefineId)))
                return false;

            var selection = npc.PracticeData.NowGongFaCardIds;
            selection.Clear();
            if (cardId.HasValue) selection.Add(cardId.Value);
            return true;
        }

        /// <summary>出战道途变化后，更新角色持有的道途 Trait。</summary>
        internal bool SyncPracticePath(Npc npc, PracticePath path)
        {
            const string prefix = "PracticePath_";
            var traits = NpcMgr.Instance.TraitSystem;
            var desired = path == PracticePath.None ? null : $"{prefix}{path}";
            // 新道途必须先能授予。配置缺失或与现有特质冲突时，旧道途及其修正保持不变。
            if (desired != null && !traits.HasTrait(npc.Id, desired) && !traits.AddTrait(npc, desired))
                return false;
            foreach (var trait in traits.GetTraits(npc.Id))
                if (trait.Id.Value.StartsWith(prefix, StringComparison.Ordinal) && !string.Equals(trait.Id.Value, desired, StringComparison.OrdinalIgnoreCase))
                    traits.RemoveTrait(npc, trait.Id);
            return true;
        }

        /// <summary>主功法成功设置后，补齐空着的修炼选择。</summary>
        internal void SelectMainForPracticeIfEmpty(Npc npc, int cardId)
        {
            if (npc.PracticeData.NowGongFaCardIds.Count == 0)
                TrySetPracticeGongFa(npc, cardId);
        }
        /// <summary>
        /// NPC 诞生时：创建修行数据，应用预置属性和功法，从 Soul 计算五行亲和
        /// </summary>
        public override void OnEntityBorn(BirthContext context)
        {
            var npc = context.MainNpc;
            // 创建并注册修行数据
            // 初始功法也会立即解锁节点，先确定本角色今后如何领奖。
            var data = new NpcCultivationData { ChoosesCultivationRewards = context.AssemblySource == NpcAssemblySource.Player };
            data.PracticeData.CurrentRealmLevel = context.GetValue("InitCultivationLevel", 0);
            Register(npc, data);

            // 模板只覆盖明确填写的五行。闭关保留这份先天值，战斗修正只作用于属性系统。
            var affinity = new ElementalAffinity(npc.Soul);
            var initStat = context.Get<Dictionary<string, int>>("InitStat");
            if (initStat != null)
            {
                foreach (var (id, value) in initStat)
                {
                    switch (id)
                    {
                        case "AffinityJin": affinity.Jin = value; break;
                        case "AffinityMu": affinity.Mu = value; break;
                        case "AffinityShui": affinity.Shui = value; break;
                        case "AffinityHuo": affinity.Huo = value; break;
                        case "AffinityTu": affinity.Tu = value; break;
                        default: npc.Stats.SetBase(id, value); break;
                    }
                }
            }
            data.Affinity = affinity;
            npc.Stats.SetBase("AffinityJin", affinity.Jin);
            npc.Stats.SetBase("AffinityMu", affinity.Mu);
            npc.Stats.SetBase("AffinityShui", affinity.Shui);
            npc.Stats.SetBase("AffinityHuo", affinity.Huo);
            npc.Stats.SetBase("AffinityTu", affinity.Tu);
            
            // InitGongFa：从 NpcDefine 预配的功法列表，逐一装配
            var initGongFa = context.Get<List<InitGongFaEntry>>("InitGongFa");
            if (context.AssemblySource != NpcAssemblySource.Template && initGongFa != null && initGongFa.Count > 0)
            {
                foreach (var entry in initGongFa)
                {
                    CultivationMgr.Instance.AddCultivation(npc, entry.DefineId, entry.CurrentPoint, duringBirth: true);
                }
            }


        }

        /// <summary>保留角色修行数据的时步入口</summary>
        public override void OnTick(Npc npc, float deltaTime)
        {
            // 战外修炼在真实世界周结算。
        }
    }

    public partial class Npc
    {
        /// <summary>添加功法（接收 GongFa 实例）</summary>
        public void AddGongFa(GongFa gongFa) => NpcMgr.Instance.CultivationSystem.AddGongFa(CultivationData, gongFa);

        /// <summary>移除功法（接收 GongFa 实例）</summary>
        public void RemoveGongFa(GongFa gongFa) => NpcMgr.Instance.CultivationSystem.RemoveGongFa(CultivationData, gongFa);

        /// <summary>设置当前修炼功法（接收 GongFa 实例）</summary>
        public void SetNowGongFa(GongFa gongFa) => NpcMgr.Instance.CultivationSystem.SetNowGongFa(CultivationData, gongFa);

        /// <summary>选择自己持有的功法卡实例，传入 null 停练。</summary>
        public bool TrySetPracticeGongFa(int? cardId) => NpcMgr.Instance.CultivationSystem.TrySetPracticeGongFa(this, cardId);
    }
}
