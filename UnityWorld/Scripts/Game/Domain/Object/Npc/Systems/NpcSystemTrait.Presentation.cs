namespace UnityWorld.Game.Domain
{
    /// <summary>一对特质提供的关系数值。</summary>
    public sealed record TraitRelationContribution(TraitId Own, TraitId Target, float Value);

    public partial class NpcSystemTrait
    {
        /// <summary>读取观察者对目标的定向好感贡献。</summary>
        public IReadOnlyList<TraitRelationContribution> GetOpinion(int observer, int target)
            => GetRelations(observer, target, symmetric: false);

        /// <summary>读取两人之间的对称相性贡献。</summary>
        public IReadOnlyList<TraitRelationContribution> GetCompatibility(int first, int second)
            => GetRelations(first, second, symmetric: true);

        private IReadOnlyList<TraitRelationContribution> GetRelations(int first, int second, bool symmetric)
        {
            var result = new List<TraitRelationContribution>();
            var targets = ActiveDefinitions(second).ToArray();
            foreach (var own in ActiveDefinitions(first))
            foreach (var target in targets)
            {
                var table = symmetric ? own.Compatibility : own.Opinion;
                var values = table.Where(pair => Same(pair.Key, target.ID)).Select(pair => pair.Value);
                if (symmetric)
                    values = values.Concat(target.Compatibility.Where(pair => Same(pair.Key, own.ID)).Select(pair => pair.Value));
                float[] declared = values.Distinct().ToArray();
                if (declared.Length > 1)
                    throw new InvalidOperationException($"Trait {own.ID} 与 {target.ID} 的相性声明不一致。");
                if (declared.Length == 1)
                    result.Add(new(own.ID, target.ID, declared[0]));
            }
            return result;
        }

    }
}
