using System.Collections;

    /// <summary>
    /// 数据管理器基础接口：统一加载入口
    /// </summary>
    public interface IDomainMgrBase
    {
        /// <summary>
        /// 管理器名称
        /// </summary>
        string Name { get; }

        /// <summary>
        /// 管理器描述
        /// </summary>
        string Desc { get; }

        /// <summary>
        /// 无耦合初始化
        /// </summary>
        void Init();
        /// <summary>
        /// 有耦合初始化
        /// </summary>
        void Begin();
        void Tick(float deltaTime);
        /// <summary>
        /// 帧更新
        /// </summary>
        void Update();

        /// <summary>
        /// 渲染更新
        /// </summary>
        void Render(float dt);

        /// <summary>
        /// 结束/销毁
        /// </summary>
        void End();

        /// <summary>
        /// 保存数据
        /// </summary>
        IEnumerator Save();

        /// <summary>
        /// 加载数据
        /// </summary>
        IEnumerator Load();

        /// <summary>两组管理器全部读完基础数据后，恢复跨系统的实例关联。</summary>
        void AfterLoad() { }

    }


public abstract class DomainMgrBase<T> : IDomainMgrBase where T:GameEntityBase
{
    public Dictionary<int, T> _allEntities { get; set; } = new();

    /// <summary>接入实例并报告是否登记成功。具体管理器可在写入前拒绝不满足接入条件的实例。</summary>
    public virtual bool Add(int id, T obj)
    {
        _allEntities.Add(id, obj);
        return true;
    }

    // NPC 覆写注销清理，保证经基类引用删除也会解除世界位置与成员。
    public virtual void Remove(int id)
    {
        _allEntities.Remove(id);
    }
    public T GetById(int id)
            => _allEntities.TryGetValue(id, out var npc) ? npc : null;

    public IEnumerable<T> GetAll() => _allEntities.Values;

    public abstract void Init();
    public abstract void Begin();
    public abstract void Tick(float deltaTime);
    public abstract void Update();
    public abstract void Render(float dt);
    public abstract void End();
    public abstract IEnumerator Save();
    public abstract IEnumerator Load();

    /// <summary>对象管理器可在全部基础数据就绪后重新绑定外部实例。</summary>
    public virtual void AfterLoad() { }

    public int Count => _allEntities.Count;

    public string Name => nameof(DomainMgrBase<T>);

    public string Desc => "";
}
