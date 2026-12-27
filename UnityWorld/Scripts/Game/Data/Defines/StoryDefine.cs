using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>故事定义。隐形事件执行后结束，显示事件还需等待选择。</summary>
    public class StoryDefine : StoryBaseDefine
    {
        /// <summary>是否省略展示和选项。</summary>
        public bool IsHide { get; set; } = true;

        /// <summary>显示事件的标题。</summary>
        public string Title { get; set; } = "";

        /// <summary>按展示顺序声明的选项 ID。</summary>
        public List<string> OptionIds { get; set; } = [];

        /// <summary>按当前故事收到的事件选择后续故事。每个事件只指向一个故事。</summary>
        public List<StoryTrigger> Triggers { get; set; } = [];

        internal Dictionary<string, StoryDefine> TriggerTargets { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>两张表合并后的归属关系，未按角色筛选。</summary>
        [JsonIgnore]
        public List<string> MergedOptionIds { get; } = [];
    }
}
