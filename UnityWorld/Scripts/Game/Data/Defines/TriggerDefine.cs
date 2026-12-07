using System.Text.Json.Serialization;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 战斗触发事件的说明与制卡使用的拼装配置。
    /// </summary>
    public class TriggerDefine : DefineBase
    {
        /// <summary>事件的触发时机说明。</summary>
        [JsonPropertyName("desc")]
        public string Desc { get; set; } = "";

        /// <summary>本事件作为触发槽素材时使用的配置。</summary>
        [JsonPropertyName("Tca")]
        public TcaTriggerConfig Tca { get; set; } = new();

        /// <summary>冲突Tag列表（含这些Tag的节点不能与本节点同处一个Effect）</summary>
        [JsonPropertyName("conflictTags")]
        public List<string> ConflictTags { get; set; } = [];

        /// <summary>参数定义列表。可用 Subject 填写事件主语的范围。</summary>
        [JsonPropertyName("ParamDefs")]
        public List<APIParamDef> ParamDefs { get; set; } = [];
    }
}
