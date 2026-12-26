namespace UnityWorld.Game.Data
{
    /// <summary>一轮培养的初始配置。未指定起始周时沿用创建时的世界日期。</summary>
    public sealed class TrainDefine : DefineBase
    {
        /// <summary>从世界历起点算起的周数，不计入本轮耗时。</summary>
        public long? StartWeek { get; set; }

        /// <summary>指定时为本轮开启不放回的劫缘池，并加入此事件。</summary>
        public string? OpeningStoryId { get; set; }
    }
}
