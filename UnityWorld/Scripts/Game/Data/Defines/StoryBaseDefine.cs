using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Data
{
    /// <summary>事件与选项的共享定义。固定条件和动作写在这里，同 ID Lua 可追加逻辑。</summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "Type")]
    [JsonDerivedType(typeof(StoryDefine), "Story")]
    [JsonDerivedType(typeof(OptionDefine), "Option")]
    public abstract class StoryBaseDefine : DefineBase, IJsonOnDeserialized
    {
        // 由定义所在目录决定，即使选项被其他目录的故事引用，也只读取自己的脚本。
        internal string ScriptPath { get; set; }

        /// <summary>事件正文或选项按钮文字。</summary>
        public string Text { get; set; } = "";

        /// <summary>按声明顺序全部通过后，才检查脚本条件。</summary>
        public List<StoryApiCall> Conditions { get; set; } = [];

        /// <summary>按声明顺序执行完毕后，再执行脚本的 Apply。</summary>
        public List<StoryApiCall> Actions { get; set; } = [];

        // 收齐字段后再报告多余的配置，即使 ID 写在错误字段后面也能定位。
        [JsonInclude, JsonExtensionData]
        private Dictionary<string, JsonElement>? unknownFields { get; set; }

        void IJsonOnDeserialized.OnDeserialized()
        {
            if (string.IsNullOrWhiteSpace(ID))
                throw new JsonException("定义缺少 ID。");
            if (ID.IndexOfAny(['/', '\\', ':']) >= 0)
                throw new JsonException($"{ID} 必须是文件名，不能指定脚本路径。");
            if (unknownFields is { Count: > 0 })
                throw new JsonException($"{ID} 不能配置 {string.Join("、", unknownFields.Keys)}。");
            if (this is StoryDefine { OptionIds: null } or OptionDefine { StoryIds: null })
                throw new JsonException($"{ID} 的选项或故事关联必须是数组。");
            if (this is StoryDefine { IsHide: true }) return;
            if (this is StoryDefine story && string.IsNullOrWhiteSpace(story.Title))
                throw new JsonException($"{ID} 缺少 Title。");
            if (string.IsNullOrWhiteSpace(Text))
                throw new JsonException($"{ID} 缺少 Text。");
        }
    }
}
