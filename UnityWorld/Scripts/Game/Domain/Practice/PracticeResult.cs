namespace UnityWorld.Game.Domain
{
    /// <summary>一次正式收功的只读结果。基础与运转项为封顶前收益，功法与境界为实际入账量。</summary>
    public sealed record PracticeResult(int DurationWeeks, long BasePoints, long OperationPoints,
        int MethodGain, int RealmGain, StageSettlement Stage);
}
