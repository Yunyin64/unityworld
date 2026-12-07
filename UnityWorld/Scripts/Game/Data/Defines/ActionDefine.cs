using System.Text.Json.Serialization;
using UnityWorld.Core;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// Action（效果动作）模板定义
    /// 包含参数化定义，用于自动/半自动组卡时的强度计算与Lua代码生成
    /// </summary>
    public class ActionDefine : DefineBase
    {
        /// <summary>本动作作为效果拼装素材时使用的配置。</summary>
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

        /// <summary>Lua调用模板，用{ParamName}占位</summary>
        [JsonPropertyName("LuaTemplate")]
        public string LuaTemplate { get; set; } = "";
    }

}
