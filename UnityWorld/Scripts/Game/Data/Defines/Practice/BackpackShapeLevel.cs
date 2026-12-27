using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>一级以后的功法背包引用。</summary>
    public sealed class BackpackShapeLevel
    {
        /// <summary>大于一级且在同一功法内唯一。</summary>
        public int Level { get; set; }

        /// <summary>共享背包形状 ID。</summary>
        public string BackpackShape { get; set; } = "";

        /// <summary>保留附加字段，供校验识别误填的布局。</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }
}
