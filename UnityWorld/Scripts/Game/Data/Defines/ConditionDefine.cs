using System.Text.Json.Serialization;
using UnityWorld.Core;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// 战斗条件目录中的素材定义，保存参数、Lua 表达式及制卡使用的拼装配置。
    /// </summary>
    public class ConditionDefine : DefineBase
    {
        /// <summary>本条件作为效果拼装素材时使用的配置。</summary>
        [JsonPropertyName("Tca")]
        public TcaAssemblyConfig Tca { get; set; } = new();

        /// <summary>描述模板，用{ParamName}插值</summary>
        [JsonPropertyName("Desc")]
        public string Desc { get; set; } = "";

        /// <summary>冲突Tag列表</summary>
        [JsonPropertyName("ConflictTags")]
        public List<string> ConflictTags { get; set; } = [];

        /// <summary>参数定义列表</summary>
        [JsonPropertyName("ParamDefs")]
        public List<APIParamDef> ParamDefs { get; set; } = [];

        /// <summary>Lua条件表达式模板，用{ParamName}占位</summary>
        [JsonPropertyName("LuaTemplate")]
        public string LuaTemplate { get; set; } = "";
    }

}
