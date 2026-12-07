# 对象结构与 C# 写法

领域对象采用同一条主干。`XXXMgr` 管实例和系统，`XXXSystemYYY` 按实例 ID 管一类运行时数据，`XXX` 提供对外入口。配置侧由 `XXXDefineMgr` 管理 `XXXDefine`，创建时把定义转换成初始状态。`XXX` 代表对象名，`YYY` 代表系统职责。

现有代码已经具备这条主干。统一结构时，先定每层提供哪些入口、调用方从哪层进入、真正执行操作的是哪一层。这样新增对象时有一份方法清单，重构时能找出缺少或重复的入口。

## 结构树

```text
对象模块 XXX
├── 配置
│   └── XXXDefineMgr
│       └── XXXDefine                 按定义 ID 管理
└── 运行时
    ├── XXXMgr
    │   ├── XXX                       按实例 ID 登记
    │   └── XXXSystemYYY
    │       └── XXXYYYData             按实例 ID 持有
    ├── XXXSystemBase<T>              可选，复用系统行为
    └── XXXContext                    可选，传递一次装配的输入
```

## 方法与写法树

接口已经规定的方法随接口落实。装配、时步和快照等额外入口，按对象实际提供的能力添加。

- **配置**
  - **`XXXDefine`** 保存创建参数、默认值和配置约束。
    - 每种运行时对象实例类型配对应的 `XXXDefine`。
    - 定义的 `ID` 标识一份配置，实例的 `Id` 标识一次创建的对象。同一个定义可以创建多份独立实例。
    - `DefineBase` 提供定义字段。具体 Define 在有专属约束时可以提供 `Validate()`，需要转换时已有纯转换方法的写法。字段、类型或规则发生变化时，配置、模板和测试数据一起对齐当前 C# 结构。
  - **`XXXDefineMgr`** 负责加载、索引和查询定义。
    - `IDataMgrBase<T>` 已规定 `Load()`、`Get()`、`GetAll()`、`Contains()`、`Query()`。`DefineMgrBase<T>` 提供这些实现以及可选的加载后钩子 `OnLoaded()`。`GameDataMgr` 组织加载。
- **运行时**
  - **`XXXMgr`** 管理实例登记、装配顺序与清理。
    - 对外提供创建、按 ID 查询、枚举和移除入口。创建、接入已有实例和移除统一走完整流程。即使入口叫 `Add()`，也要完成该对象需要的初始化、系统登记和实例登记。移除入口负责清理关联的系统数据并注销实例。
    - 基类的 `Add()` 和 `Remove()` 只操作实例索引。直接写索引是完整流程内部的步骤。只有本体登记要处理的简单对象，登记本体就是完整的接入流程，注销本体就是完整的移除流程。
    - `DomainMgrBase<T>` 提供 `GetById()` 和 `GetAll()` 等查询入口。
    - `IDomainMgrBase` 提供 `Init()`、`Begin()`、`Tick()`、`Update()`、`Render()`、`End()`、`Save()`、`Load()`。新实现的 `IDomainMgrBase` 在 `WorldMgr.Initialize()` 中注册，`End()` 清理事件监听。
  - **`XXX`** 提供对象身份及调用入口。
    - 需要在相关文件补方法时，主文件声明 `partial class XXX`。数据文件可以在主数据类下方补一段 `partial XXX`，就近放读取方法和派生属性。
    - 一个对象需要对外提供领域操作时，可以在对应系统文件里用 `partial XXX` 提供入口，把实际操作委托给系统。调用方从 `XXX` 进入。
    - 继承 `GameEntityBase` 时，实现 `ToString()` 和 `LogAllInfo()`。
  - **`XXXSystemYYY`** 管一类状态及其规则。
    - 由 `XXXMgr` 持有。用 `Register()`、`GetData()`、`Unregister()` 按 `XXX.Id` 管 `XXXYYYData`。针对该职责的领域操作由具体系统执行。
    - 已有数据时，由创建方调用 `Register()`。系统本身负责创建逻辑时，可提供 `OnEntityBorn()` 这样的初始化入口。创建顺序由 `XXXMgr` 组织。
    - **`XXXYYYData`** 保存一个实例在这项职责下的状态。
      - 可提供读取本份数据的派生属性和简单计算。实现 `IDomainDataBase` 时，`Log()` 输出本块，`Clone()` 复制本块。整对象快照是另一个入口，现有代码按功能提供。
  - **`XXXSystemBase<T>`** 在多个同类系统之间复用公共行为。
    - 现有泛型基类复用 `Register()`、`GetData()`、`Unregister()`。也有具体系统直接实现相同职责。
    - `OnTick()` 随 `ISystemBase<T>` 接口实现。`OnEntityBorn()` 是部分系统基类的装配扩展。
  - **`XXXContext`** 在一次装配过程中传递共用输入。
    - 多个装配步骤共享输入时，可以由创建调用链准备 `XXXContext`，`XXXMgr` 组织各系统从初始化入口接收。当前也有直接传配置或数据的创建路径。
    - 可携带装配来源、目标实例和初始化参数。采用 `ContextBase` 时，准备输入的一方用 `Set()`，消费输入的一方用 `Get()` 或 `GetValue()`。
- **日志**
  - **`ToString()`** 用于显示对象的简短身份。`GameEntityBase` 要求实现这个方法。
  - **`LogAllInfo()`** 是 `GameEntityBase` 的实例诊断入口。现有实现可以在这里组合多个数据块的 `Log()`。
  - **`Log()`** 在实现 `IDomainDataBase` 的数据类中负责打印本块信息。现有数据块常用 `┌──`、`│`、`└──` 分段。`XXXMgr.Log()` 是按需提供的汇总入口，通常输出实例数量等概况。
  - **`LogMgr`** 提供 `Dbg`、`Warn`、`Err`。消息开头形如 `[XXXMgr]` 的标签可以被日志系统识别。
- **公用写法**
  - 文件名对应主类名。数据文件里补 `partial XXX` 时，文件的主类仍是对应的 `XXXYYYData`。
  - 领域代码使用 `UnityWorld.Game.Domain`，配置代码使用 `UnityWorld.Game.Data`。沿用项目的 4 空格缩进、`using` 排序与命名风格，公开成员写 `<summary>`。
  - 遍历时需要移除元素，先收集待移除项再处理。新增随机逻辑使用 `Rng`。重构在原 `.cs` 文件上修改。

基础契约可查阅 [项目约束](../../../AGENTS.md)、[GameEntityBase](../../Scripts/Core/Base/GameEntityBase.cs)、[IDomainDataBase](../../Scripts/Core/Base/Interface/IDomainDataBase.cs)、[IDomainMgrBase](../../Scripts/Core/Base/Interface/IDomainMgrBase.cs)、[ISystemBase](../../Scripts/Core/Base/Interface/ISystemBase.cs) 和 [IDataMgrBase](../../Scripts/Core/Base/Interface/IDataMgrBase.cs)。

例如读取 42 号对象的某项状态，`XXXMgr.GetById(42)` 负责找到对象，`XXX` 上与这项状态相关的读取方法负责提供调用入口，`XXXSystemYYY.GetData(42)` 负责找到该项数据。新增一块 `YYY` 时，要决定它应在 `XXX` 上提供哪些操作，以及哪些入口仅供系统之间调用。

## 待评估的结构分歧

1. **需要把 `XXXDefine` 整理成创建时用的参数时，这段方法放在哪？** 现有代码有定义自身转换、定义管理器转换和装配时直接读取三种写法。可以统一方法归属，也可以让纯转换和跨系统装配分别就近处理。
