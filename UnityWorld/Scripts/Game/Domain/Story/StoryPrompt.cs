using UnityWorld.Game.Data;

namespace UnityWorld.Game.Domain
{
    /// <summary>一次显示遭遇。按钮提交时带回这个对象，不能只按故事编号作答。</summary>
    public sealed class StoryPrompt
    {
        /// <summary>界面只读的选项身份与文字。</summary>
        public sealed record Choice(string Id, string Text);

        /// <summary>收到本次事件的主体。</summary>
        public Npc Subject => Context.Subject;

        /// <summary>本次遭遇的世界内编号。</summary>
        public long EncounterId => Context.EncounterId;

        /// <summary>故事定义 ID。</summary>
        public string StoryId => Context.StoryId;

        /// <summary>从哪个池触发。</summary>
        public StoryPoolSource SourcePool => Context.SourcePool;

        /// <summary>发起本次探索的卡实例。</summary>
        public int? CardId => Context.CardId;

        /// <summary>事件标题。</summary>
        public string Title { get; }

        /// <summary>事件正文。</summary>
        public string Text { get; }

        /// <summary>按本次条件筛选后的选项，保持定义顺序。</summary>
        public IReadOnlyList<Choice> Options { get; private set; } = [];

        internal StoryContext Context { get; }
        internal Dictionary<string, StoryEffectEntry> Scripts { get; } = [];

        internal StoryPrompt(StoryDefine story, StoryContext context)
        {
            Context = context;
            Title = story.Title;
            Text = story.Text;
        }

        internal void Refresh()
        {
            var visible = new List<Choice>();
            foreach (var (id, script) in Scripts)
                if (script.CanRun(Context.ForOption(id)))
                    visible.Add(new Choice(id, script.Define.Text));
            Options = visible.AsReadOnly();
        }

        // 读回原来展示的选择，条件仍在玩家实际答复时由 TryChooseOption 复核。
        internal void RestoreOptions(string[] ids) =>
            Options = Array.AsReadOnly(ids.Select(id => new Choice(id, Scripts[id].Define.Text)).ToArray());

        internal string EmptyReason => Scripts.Count == 0
            ? $"故事 {StoryId} 没有关联有效选项。"
            : $"故事 {StoryId} 的 {Scripts.Count} 个选项均不满足条件。";

        internal void Release()
        {
            foreach (var script in Scripts.Values) script.Dispose();
            Scripts.Clear();
        }
    }
}
