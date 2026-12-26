using UnityWorld.Core;

namespace UnityWorld.Game.Data
{
    public sealed partial class StoryDefineMgr
    {
        private readonly Dictionary<string, OptionDefine> options = [];

        /// <summary>按选项 ID 查询，未定义时返回空。</summary>
        public OptionDefine? GetOption(string id) => options.GetValueOrDefault(id);

        /// <summary>按加载顺序枚举所有选项。</summary>
        public IEnumerable<OptionDefine> GetAllOptions() => options.Values;

        // 先按故事声明的按钮顺序加入，再按选项定义顺序补充反向引用。
        private void BuildMergedOptions()
        {
            foreach (var story in GetAll())
            {
                foreach (var id in story.OptionIds)
                {
                    if (!options.ContainsKey(id))
                        LogMgr.Instance.Warn("[Story] {0} 引用了不存在的选项 {1}，已跳过", story.ID, id);
                    else if (!story.MergedOptionIds.Contains(id))
                        story.MergedOptionIds.Add(id);
                }
            }

            foreach (var option in options.Values)
            {
                foreach (var id in option.StoryIds)
                {
                    var story = Get(id);
                    if (story == null)
                        LogMgr.Instance.Warn("[Option] {0} 引用了不存在的故事 {1}，已跳过", option.ID, id);
                    else if (!story.MergedOptionIds.Contains(option.ID))
                        story.MergedOptionIds.Add(option.ID);
                }
            }
        }
    }
}
