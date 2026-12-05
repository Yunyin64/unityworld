namespace UnityWorld.Game.Data
{
    /// <summary>世界与离线编辑器使用的关键词定义目录。</summary>
    public sealed class KeywordDefineMgr : DefineMgrBase<KeywordDefine>
    {
        /// <summary>读取指定玩法目录下的关键词定义文件。</summary>
        public KeywordDefineMgr(string path) : base(path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException($"缺少关键词定义文件：{path}", path);
        }

        protected override bool RejectInvalidDefinitions => true;

        protected override void OnLoaded()
        {
            foreach (var definition in GetAll())
            {
                if (string.IsNullOrWhiteSpace(definition.Script))
                    throw new InvalidDataException($"KeywordDefines.json 中的关键词 {definition.ID} 缺少 Script。");
            }
        }
    }
}
