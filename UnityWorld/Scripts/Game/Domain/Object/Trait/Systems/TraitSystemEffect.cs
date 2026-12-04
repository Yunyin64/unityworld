namespace UnityWorld.Game.Domain
{
    /// <summary>
    /// Trait 效果系统：到期时调用对应对象的移除入口。
    /// </summary>
    public class TraitSystemEffect : TraitSystemBase
    {

        /// <summary>到期时移除仍由该对象持有的同一实例。</summary>
        public override void OnTick(Trait trait, float deltaTime)
        {
            var traits = TraitMgr.Instance!;
            if (trait.RemainingWeeks == 0 && ReferenceEquals(traits.GetTrait(trait.OwnerType, trait.OwnerId, trait.Id), trait))
                RemoveExpired(trait);
        }

        internal static void RemoveExpired(Trait trait)
        {
            if (trait.OwnerType == nameof(Npc))
            {
                var npcs = NpcMgr.Instance;
                npcs.TraitSystem.RemoveTrait(npcs.GetById(trait.OwnerId), trait.Id);
                return;
            }
            TraitMgr.Instance!.RemoveTrait(trait.OwnerType, trait.OwnerId, trait.Id);
        }
    }
}
