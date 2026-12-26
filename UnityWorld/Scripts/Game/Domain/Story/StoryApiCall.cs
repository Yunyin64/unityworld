using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnityWorld.Game.Domain
{
    /// <summary>JSON 中的一次世界 API 调用。启动时按签名绑定常量，执行时再取本次修士。</summary>
    public sealed class StoryApiCall
    {
        /// <summary>Condition 或 Action 指定函数，其余字段与 API 的输入参数同名。</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement> Fields { get; set; } = [];

        private static readonly Dictionary<string, Type> parameterTypes = new()
        {
            ["String"] = typeof(string), ["Int"] = typeof(int),
            ["Float"] = typeof(float), ["Bool"] = typeof(bool)
        };

        private string function;
        private string? subjectKey;
        private readonly Dictionary<string, object> arguments = [];

        internal void Bind(APIType kind)
        {
            string key = kind.ToString();
            function = Fields[key].GetString()!;
            var api = APIMgr.Instance.WorldApis[(kind, function)];
            var inputs = api.ParamsList.Where(p => p.Name != "Result").ToDictionary(p => p.Name);

            arguments.Clear();
            subjectKey = null;
            // 绑定所有必填参数和实际填写的可选参数。名称来自签名，值来自本条配置。
            var required = inputs.Values.Where(p => !p.IsOptional).Select(p => p.Name);
            foreach (var name in required.Union(Fields.Keys.Where(field => field != key)))
            {
                // 现有修士动作分别用 int 和 SubjectId 接收实例编号。省略时取本次修士。
                if (name is ("int" or "SubjectId") && !Fields.ContainsKey(name))
                    subjectKey = name;
                else
                    arguments.Add(name, Fields[name].Deserialize(parameterTypes[inputs[name].Type])!);
            }
        }

        internal void Execute(StoryContext context)
        {
            if (subjectKey != null) context.Set(subjectKey, context.SubjectId);
            foreach (var (key, value) in arguments) context.Set(key, value);
            APIMgr.Instance.Execute(function, context);
        }
    }
}
