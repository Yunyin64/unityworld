using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>故事监听的一条通知。具体效果由目标故事在轮到它时执行。</summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class StoryTrigger
    {
        /// <summary>世界事件名。</summary>
        public required string Event { get; init; }

        /// <summary>收到事件后进入本人队尾的故事定义编号。</summary>
        public required string StoryId { get; init; }
    }
}
