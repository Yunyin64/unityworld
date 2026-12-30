using System.Collections;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;
using UnityWorld.Game.Save;
using UnityWorld.Game.World;

namespace UnityWorld.Tests;

/// <summary>独立的世界存读检查，不加载正式世界或玩家文件。</summary>
public static partial class WorldSaveTests
{
    /// <summary>所有档案和可能产生的相对路径日志均隔离在本次测试目录中。</summary>
    public static void Run()
    {
        Check(WorldMgr._domains.Count == 0 && WorldMgr._gameplays.Count == 0, "测试必须在独立进程内运行");
        string previous = Environment.CurrentDirectory;
        var fixture = Directory.CreateTempSubdirectory("UnityWorldSave-");
        try
        {
            Environment.CurrentDirectory = fixture.FullName;
            NamedRecords(Path.Combine(fixture.FullName, "records"));
            ManagerFlow(Path.Combine(fixture.FullName, "managers"));
            SystemTables();
            var definitions = new CardDefineMgr(fixture.FullName);
            definitions.AddDefine(new CardDefine { ID = "sword", Keywords = ["Passive"] }, "存档检查");
            TableScope();
            DataRoundTrip(Path.Combine(fixture.FullName, "data"));
            FieldChanges(Path.Combine(fixture.FullName, "changes"));
            InvalidRecords(Path.Combine(fixture.FullName, "invalid"));
            FileFailures(Path.Combine(fixture.FullName, "files"));
            WorldMgr.End();
            WorldRoundTrip(Path.Combine(fixture.FullName, "world"));
            PopulationRoundTrip(Path.Combine(fixture.FullName, "population"));
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            WorldMgr.End();
            fixture.Delete(true);
        }
        Console.WriteLine("WORLD_SAVE_OK");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("世界存档断言失败：" + message);
    }

    private static T Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException($"预期操作失败并报告 {typeof(T).Name}。");
    }

    private static SaveModel NewFile() => new()
    {
        World = new SaveModel.WorldRecord
        {
            RandomSeed = 73, ElapsedWeeks = 12, CurrentTick = 8, DeltaTime = .25f, TotalTime = 2,
            IssuedIds = [], LastPlaneId = 1,
            PlayerSectId = 7, ActiveNpcId = 11, TrainId = 22
        }
    };

    private static void NamedRecords(string directory)
    {
        var file = NewFile();
        var values = new Dictionary<int, int> { [13] = 42 };
        SaveMgr.WithRecords(file, true, () =>
        {
            SaveMgr.Write("First", "Values", values);
            values.Clear();
            SaveMgr.Write("First", "Empty", values);
            values.Add(23, 66);
            SaveMgr.Write("First", "Other", values);
            SaveMgr.Write("Second", "Values", 7);
            var duplicate = Reject<InvalidOperationException>(() => SaveMgr.Write("First", "Values", 1));
            Check(duplicate.Message.Contains("First.Values"), "重复写入指出管理器和成员");
            Reject<InvalidOperationException>(() => SaveMgr.Read<int>("Second", "Values"));
        });

        SaveMgr.WriteFile(directory, "数据表", file);
        SaveMgr.WithRecords(SaveMgr.ReadFile(directory, "数据表"), false, () =>
        {
            var first = SaveMgr.Read<Dictionary<int, int>>("First", "Values");
            var other = SaveMgr.Read<Dictionary<int, int>>("First", "Other");
            Check(first.Count == 1 && first[13] == 42 && other.Count == 1 && other[23] == 66,
                "同类型表各自保留提交时的键和值");
            Check(SaveMgr.Read<Dictionary<int, int>>("First", "Empty").Count == 0, "空表不丢失");
            Check(SaveMgr.Read<int>("Second", "Values") == 7, "不同管理器可使用相同成员名");
            var missing = Reject<InvalidDataException>(() => SaveMgr.Read<int>("First", "Missing"));
            Check(missing.Message.Contains("First.Missing"), "缺表指出管理器和成员");
            Reject<InvalidOperationException>(() => SaveMgr.Write("First", "Extra", 1));
        });
        Reject<InvalidOperationException>(() => SaveMgr.Read<int>("Second", "Values"));
    }

    private static void ManagerFlow(string directory)
    {
        const string slot = "探索前";
        WorldTime.Initialize(73);
        WorldTime.Advance(.25f);
        WorldTime.AdvanceWeek();
        var events = new List<string>();
        var domain = new Probe("Domain", events) { Value = 42 };
        var gameplay = new Probe("Gameplay", events) { Value = 17 };
        var log = new LogMgr(73);
        WorldMgr._domains.Add(log);
        log.Init();
        _ = new StatDefineMgr(directory);
        WorldMgr._domains.Add(new StatMgr(73));
        WorldMgr._domains.Add(domain);
        WorldMgr._gameplays.Add(gameplay);
        var actor = new Npc(11);
        var actions = new NpcSystemBehavior();
        actions.Register(actor, new NpcBehaviorData());

        void CheckIsolation()
        {
            Check(WorldMgr.IsSavingOrLoading, "存读回调期间世界暂停");
            WorldMgr.Tick(1);
            WorldTime.Advance(1);
            Check(Reject<InvalidOperationException>(() => WorldMgr.AdvanceWeek()).Message == WorldMgr.SaveBusyMessage,
                "世界过周在提交前被拒绝");
            Reject<InvalidOperationException>(() => WorldTime.AdvanceWeek());
            Reject<InvalidOperationException>(() => WorldMgr.Save(directory, slot, 7, 11, 22));
            Reject<InvalidOperationException>(() => WorldMgr.LoadRecords(directory, slot));
            Check(!actions.AddPrimary(actor.Id, new BehaviorData { BehaviorId = BehaviorMgr.WorkId, Duration = 1 }) && actions.IsIdle(actor.Id),
                "不能在采集或恢复过程中启动行动");
        }

        domain.During = CheckIsolation;
        WorldMgr.Save(directory, slot, 7, 11, 22);
        domain.Value = gameplay.Value = 0;
        var world = WorldMgr.LoadRecords(directory, slot);
        Check(world is { PlayerSectId: 7, ActiveNpcId: 11, TrainId: 22, RandomSeed: 73, CurrentTick: 1,
            ElapsedWeeks: 1, TotalTime: .25f, DeltaTime: .25f }, "记录采集时的世界、玩家组织、当前成员和培养");
        Check(events.SequenceEqual(new[] { "Domain.Save", "Gameplay.Save", "Domain.Loaded", "Gameplay.Loaded",
            "Domain.AfterLoad", "Gameplay.AfterLoad" }), "所有基础读取先于关联恢复，期间没有 Tick");
        Check(domain.Value == 42 && gameplay.Value == 17 && WorldTime.CurrentTick == 1 &&
            WorldTime.Calendar.ElapsedWeeks == 1, "两组均执行到末次迭代且时钟未改变");
        Check(SaveMgr.ReadFile(directory, slot).Managers.Count == 2 && !Directory.Exists("Logs"),
            "诊断日志既不进入世界记录，也不另写日志文件");

        events.Clear();
        gameplay.During = () => throw new InvalidOperationException("中断管理器迭代");
        Check(Reject<InvalidOperationException>(() => WorldMgr.Save(directory, slot, 7, 11, 22)).Message == "中断管理器迭代",
            "保存中断保留原错误");
        Check(Reject<InvalidOperationException>(() => WorldMgr.LoadRecords(directory, slot)).Message == "中断管理器迭代" &&
            !events.Any(e => e.EndsWith(".AfterLoad")), "读取中断不能进入关联恢复");
        Check(!WorldMgr.IsSavingOrLoading && actions.AddPrimary(actor.Id, new BehaviorData { BehaviorId = BehaviorMgr.WorkId, Duration = 1 }),
            "中断后释放操作，角色可以重新行动");
        Check(actions.InterruptPrimary(actor.Id), "恢复空闲状态");
        gameplay.During = null;
        WorldMgr.Save(directory, slot, 7, 11, 22);
        WorldMgr.LoadRecords(directory, slot);
        Check(!WorldMgr.IsSavingOrLoading && events.Last() == "Gameplay.AfterLoad", "中断后可再次完整存读");
        domain.During = null;
    }

    private static void FileFailures(string directory)
    {
        const string slot = "重试";
        Check(SaveMgr.ListSlots(directory).Length == 0, "首次保存前没有存档");
        WorldMgr.Save(directory, slot, 7, 11, 22, overwrite: false);
        string path = Directory.GetFiles(directory).Single();
        Check(WorldMgr.LoadRecords(directory, slot).ActiveNpcId == 11, "首次写入可读");
        Reject<IOException>(() => WorldMgr.Save(directory, slot, 7, 33, 44, overwrite: false));
        Check(WorldMgr.LoadRecords(directory, slot).ActiveNpcId == 11, "新建同名手动档不会覆盖已有进度");
        WorldMgr.Save(directory, slot, 7, 33, 44, overwrite: true);
        Check(WorldMgr.LoadRecords(directory, slot).ActiveNpcId == 33, "成功覆盖后读到新档");
        byte[] original = File.ReadAllBytes(path);

        // 未初始化的 JsonElement 在写出阶段失败，此时临时文件已经创建。
        var broken = SaveMgr.ReadFile(directory, slot);
        broken.Managers.Add("Broken", new() { ["Value"] = default });
        Reject<InvalidOperationException>(() => SaveMgr.WriteFile(directory, slot, broken));
        Check(File.ReadAllBytes(path).SequenceEqual(original) && Directory.GetFiles(directory).Length == 1,
            "序列化中断时清理临时文件并保留原档");

        if (OperatingSystem.IsWindows())
        {
            // Windows 不允许替换未共享删除权限的打开文件。
            using var held = File.OpenRead(path);
            var error = Reject<Exception>(() => WorldMgr.Save(directory, slot, 7, 55, 66));
            Check(error is IOException or UnauthorizedAccessException, "目标被占用时报告文件替换失败");
        }
        else
        {
            // 允许重命名已打开文件的平台，用不可替换的目录制造提交失败。
            Directory.CreateDirectory(Path.Combine(directory, "占用.save.json"));
            var error = Reject<Exception>(() => WorldMgr.Save(directory, "占用", 7, 55, 66));
            Check(error is IOException or UnauthorizedAccessException, "目标为目录时拒绝替换");
        }
        Check(!WorldMgr.IsSavingOrLoading && File.ReadAllBytes(path).SequenceEqual(original) &&
            Directory.GetFiles(directory).Length == 1, "替换失败后原档可用且没有临时文件");

        File.WriteAllText(path + ".tmp", "未完成");
        File.WriteAllText(Path.Combine(directory, "other.json"), "{}");
        Check(SaveMgr.ListSlots(directory).SequenceEqual(new[] { slot }), "列表只收正式档");
        Reject<ArgumentException>(() => WorldMgr.Save(directory, "../越界", 7, 11, 22));
        File.WriteAllBytes(Path.Combine(directory, "截断.save.json"), original[..^1]);
        var invalid = Reject<InvalidDataException>(() => WorldMgr.LoadRecords(directory, "截断"));
        Check(invalid.Message.Contains("截断") && !WorldMgr.IsSavingOrLoading, "截断文件指出档名并解除暂停");
        Check(WorldMgr.LoadRecords(directory, slot).TrainId == 44, "坏档不影响随后读取原档");

        string oldPath = Path.Combine(directory, "旧档.save.json");
        File.WriteAllText(oldPath, """{"Format":"UnityWorld.Save/1"}""");
        File.SetLastWriteTimeUtc(oldPath, File.GetLastWriteTimeUtc(path).AddDays(1));
        var listed = SaveMgr.ListSlotInfo(directory);
        Check(listed.Length == 3 && listed[0].Name == "旧档" &&
            listed.Single(item => item.Name == slot).ByteCount == original.Length,
            "按最近保存时间排列，旧档和截断文件仍可选择，临时文件不出现");
        var selected = listed[0];
        Reject<ArgumentException>(() => SaveMgr.DeleteSlot(directory, selected with { Name = "../越界" }));
        File.AppendAllText(oldPath, " ");
        Reject<IOException>(() => SaveMgr.DeleteSlot(directory, selected));
        Check(File.Exists(oldPath), "确认期间文件被更改时不删除");
        SaveMgr.DeleteSlot(directory, SaveMgr.ListSlotInfo(directory).Single(item => item.Name == "旧档"));
        SaveMgr.DeleteSlot(directory, listed.Single(item => item.Name == "截断"));
        Check(SaveMgr.ListSlots(directory).SequenceEqual([slot]) && File.ReadAllBytes(path).SequenceEqual(original),
            "清理旧档和坏档不影响相邻的有效档");
        SaveMgr.DeleteSlot(directory, listed.Single(item => item.Name == slot));
        Check(SaveMgr.ListSlotInfo(directory).Length == 0 && File.Exists(path + ".tmp") &&
            File.Exists(Path.Combine(directory, "other.json")), "删完最后一份档案只留下无关文件");
    }

    // 分别放进两组清单，最后一次 MoveNext 才真正提交或取回记录。
    private sealed class Probe(string name, List<string> events) : IDomainMgrBase, IGameplayMgrBase
    {
        public string Name => name;
        public string Desc => "存档调度检查";
        internal int Value;
        internal Action During;

        public IEnumerator Save()
        {
            events.Add(Name + ".Save");
            yield return null;
            During?.Invoke();
            yield return null;
            SaveMgr.Write(Name, nameof(Value), Value);
        }

        public IEnumerator Load()
        {
            yield return null;
            During?.Invoke();
            yield return null;
            Value = SaveMgr.Read<int>(Name, nameof(Value));
            events.Add(Name + ".Loaded");
        }

        public void AfterLoad() => events.Add(Name + ".AfterLoad");
        public void Tick(float deltaTime) => events.Add(Name + ".Tick");
        public void Init() { }
        public void Begin() { }
        public void Update() { }
        public void Render(float dt) { }
        public void End() { }
        public void Log() { }
    }
}
