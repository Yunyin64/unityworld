using System.Text.Json;

namespace UnityWorld.Game.Data
{
    /// <summary>
    /// Condition 定义数据管理器
    /// </summary>
    public class ConditionDefineMgr : DefineMgrBase<ConditionDefine>
    {
        public static ConditionDefineMgr Instance { get; private set; }

        public ConditionDefineMgr(string path) : base(path)
        {
            Instance = this;
        }

        // 正式加载和离线制卡各用自己本次读取的目录，参数保存稳定 ID，卡面只显示名称。
        internal static void BindParameterChoices(IEnumerable<ConditionDefine> conditions, JsonElement settings,
            IEnumerable<(string ID, string DisplayName)> cards)
        {
            foreach (var condition in conditions)
            foreach (var parameter in condition.ParamDefs)
            {
                if (parameter.Type == "StageNpcFlag")
                {
                    var flags = settings.EnumerateArray().Single(row => row.GetProperty("Key").ValueEquals("StageNpcFlags"))
                        .GetProperty("ListValue").EnumerateArray().Where(row => row.GetProperty("Type").ValueEquals("Long"));
                    foreach (var flag in flags)
                    {
                        var id = flag.GetProperty("ID");
                        string label = flag.GetProperty("DisplayName").GetString()!;
                        parameter.Value.Add(id.Clone());
                        parameter.Labels.Add(label);
                        condition.Explain += $"\n{label}（{id.GetString()}） {flag.GetProperty("Desc").GetString()}";
                    }
                }
                else if (parameter.Type == "CardDefine")
                {
                    foreach (var card in cards.OrderBy(card => card.DisplayName, StringComparer.Ordinal)
                        .ThenBy(card => card.ID, StringComparer.Ordinal))
                    {
                        parameter.Value.Add(JsonSerializer.SerializeToElement(card.ID));
                        parameter.Labels.Add(card.DisplayName);
                    }
                }
            }
        }
    }
}
