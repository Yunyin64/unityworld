namespace UnityWorld.Game.Data
{
    /// <summary>选项定义，可由多个故事共用。</summary>
    public class OptionDefine : StoryBaseDefine
    {
        /// <summary>将选项反向加入这些故事。</summary>
        public List<string> StoryIds { get; set; } = [];
    }
}
