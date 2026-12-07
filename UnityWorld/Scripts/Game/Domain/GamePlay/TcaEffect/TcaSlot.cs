using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnityWorld.Game.Domain
{
    /// <summary>一条效果中的一个槽，保存本次选中的素材和填入的参数。</summary>
    public sealed class TcaSlot
    {
        /// <summary>本槽所需的素材类型。</summary>
        [JsonConverter(typeof(JsonStringEnumConverter<APIType>))]
        public APIType Kind { get; set; } = APIType.None;

        /// <summary>选中的素材定义 ID。空字符串表示这个槽还没填。</summary>
        public string TemplateId { get; set; } = "";

        /// <summary>本槽按参数名保存的实际值，例如灼烧的 Count 为数字 3。</summary>
        public Dictionary<string, JsonElement> Parameters { get; set; } = [];
    }
}
