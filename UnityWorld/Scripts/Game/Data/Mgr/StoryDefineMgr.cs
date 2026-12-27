namespace UnityWorld.Game.Data
{
    /// <summary>统一加载剧情目录，故事和选项各按自己的 ID 查询。</summary>
    public sealed partial class StoryDefineMgr : DefineMgrBase<StoryDefine>
    {
        /// <summary>当前数据集的故事和选项。</summary>
        public static StoryDefineMgr Instance { get; private set; }

        protected override bool RejectInvalidDefinitions => true;

        /// <summary>以指定的文件或剧情目录为加载入口。</summary>
        public StoryDefineMgr(string path) : base(path)
        {
            Instance = this;
        }

        /// <summary>逐条按 Type 分表，所有文件读完后再解析跨文件引用。</summary>
        public override void Load(string path)
        {
            options.Clear();
            LoadPath<StoryBaseDefine>(path, Register, SearchOption.AllDirectories);
            // 目标可在其他文件中。按事件总线的大小写规则建立映射，重复配置不能覆盖前一条。
            foreach (var story in GetAll())
                foreach (var trigger in story.Triggers)
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(trigger.Event, $"{story.ID}.Triggers.Event");
                    story.TriggerTargets.Add(trigger.Event, GetRequired(trigger.StoryId));
                }
            BuildMergedOptions();
        }

        private void Register(StoryBaseDefine define, string file)
        {
            define.ScriptPath = Path.Combine(Path.GetDirectoryName(file)!, "Lua", define.ID + ".lua");
            if (define is StoryDefine story) AddDefine(story, file);
            else options.Add(define.ID, (OptionDefine)define);
        }
    }
}
