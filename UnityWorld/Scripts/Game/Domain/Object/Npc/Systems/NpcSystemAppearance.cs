using UnityWorld.Core;
using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>生成基础外观，按当前持有特质合成显示外观。</summary>
    public sealed class NpcSystemAppearance : NpcSystemBase<NpcAppearanceData>
    {
        /// <summary>按角色编号保存的基础外观。</summary>
        protected override Dictionary<int, NpcAppearanceData> _dataTable { get; set; } = new();

        /// <summary>按角色种族、性别和模板生成基础外观。</summary>
        public override void OnEntityBorn(BirthContext context)
        {
            var npc = context.MainNpc;
            string template = context.GetValue("AppearanceTemplate");
            string rig = NpcAppearanceCatalog.RigFor(npc.GetNpcType(), npc.GetGender(), template, npc.Id);
            var catalog = GameDataMgr.Instance?.Appearance ?? NpcAppearanceCatalog.Default;
            var appearance = catalog.Resolve(rig, context.Get<Dictionary<string, string>>("Appearance"), npc.Id,
                issue => LogMgr.Instance?.Warn("[NpcAppearance] {0}/{1}：{2}", template, issue.Slot, issue.Message));
            appearance.Height = npc.Soul.Random(155f, 190f);
            Register(npc, appearance);
        }

        /// <summary>外观随角色数据变化即时求值。</summary>
        public override void OnTick(Npc npc, float deltaTime) { }

        /// <summary>根据角色的基础外观与有效特质，返回独立的外观副本。</summary>
        public NpcAppearanceData GetAppearance(int npcId, NpcTraitData traits)
        {
            var result = GetData(npcId).Clone();
            var catalog = GameDataMgr.Instance?.Appearance ?? NpcAppearanceCatalog.Default;
            var overlays = NpcMgr.Instance.TraitSystem.ActiveDefinitions(traits)
                .OrderBy(define => define.ID, StringComparer.Ordinal)
                .SelectMany(define => define.Appearance)
                .Where(item => string.Equals(item.Rig, result.Rig, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(item => item.Priority);
            // 同槽按优先级取第一个有效部件，缺失的部件让位给下一项。
            var claimedSlots = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in overlays)
            {
                var part = catalog.Find(result.Rig, item.Address);
                if (part != null && part.Slot == item.Slot && claimedSlots.Add(part.Slot))
                    result.Parts[part.Slot] = new(part.Address, part.SourceId);
            }
            return result;
        }
    }
}
