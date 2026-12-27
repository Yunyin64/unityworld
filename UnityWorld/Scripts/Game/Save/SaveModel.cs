using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Domain;

namespace UnityWorld.Game.Save
{
    /// <summary>一次手动保存的世界记录和各管理器提交的独立数据。</summary>
    public sealed class SaveModel
    {
        /// <summary>当前手动存档的文件格式。</summary>
        public const string CurrentFormat = "UnityWorld.Save/1";

        /// <summary>文件必须显式带有格式标识，缺失时不能沿用新档默认值。</summary>
        [JsonRequired]
        public string Format { get; init; } = CurrentFormat;

        /// <summary>世界时钟和受控角色。个人培养的日期由培养管理器保存。</summary>
        public required WorldRecord World { get; init; }

        /// <summary>先按管理器再按成员索引，两个同类型的数据表各有自己的位置。</summary>
        [JsonRequired]
        public Dictionary<string, Dictionary<string, JsonElement>> Managers { get; init; } = new();

        // 只拆出运行时对象的身份和所属关系。地块实体本身不引用位面，直接保存其数据。
        internal sealed record PlaneRecord(PlaneId Id, string Name, PlaneTypes.PlaneKind Kind,
            PlaneTypes.PlaneState State, int Width, int Height, float TimeFlowRate, TileAura AuraBonus,
            long NextBirthOrder, Tile[] Tiles);

        internal sealed record RegionRecord(int Id, int PlaneId, string DefineId, int GenerationIndex,
            TileId Anchor, bool IsFixed, TileId[] OwnedTiles);

        // 所属位面、坐标和格内主次顺序都以地块的 LandMarkIds 为准。
        internal sealed record LandMarkRecord(int Id, string DefineId, bool IsActive);

        // 装备定义与承载它的卡牌定义可以不同，保留实例已经变化的数值和招式顺序。
        internal sealed record EquipRecord(string DefineId, string DisplayName, int Size, int Attack,
            int Defend, float Speed, int Amount, List<string> FormList);

        internal sealed record BehaviorRecord(ActionRecord? Primary, ActionRecord[] Secondary);

        internal sealed record FateRecord(float Time, string[] Stories);
        internal sealed record KarmaRecord(KarmaEntry[] Entries, string? OpeningId, string[]? Drawn);
        // 当前事件已执行，保留当时呈现的选项。队列只通过了触发条件，尚没有可见选项。
        internal sealed record StoryRecord(long Id, string DefineId, StoryPoolSource Source, float Time,
            int? CardId, int ActionCount, string[]? VisibleOptions);
        internal sealed record NpcStoryRecord(FateRecord[] Fate, KarmaRecord Karma,
            StoryRecord? Current, StoryRecord[] Waiting);

        // 仙苗编号只在同一期内唯一。已招仙苗保留入世前资料，不能从今天的修士反推。
        internal sealed record CandidateRecord(int Era, int Id, string Surname, string GivenName, string DaoTitle,
            int SoulSeed, NpcTypes.Gender Gender, NpcAppearanceData Appearance, string[] Traits, int BonusCount,
            Dictionary<string, float> BaseStats, Dictionary<string, float> Stats);

        internal sealed record RosterRecord(int Era, string EraId, string PoolId, Dictionary<string, int> Allocated,
            Dictionary<string, int> BonusAllocated, CandidateRecord[] Candidates);

        internal sealed record TalentRecord(RosterRecord? Roster, Dictionary<int, CandidateRecord> Recruits);

        // 周行动由过周推进，没有秒制截止时间。无需把运行时的正无穷写入 JSON。
        internal sealed record ActionRecord(string BehaviorId, bool Weekly, int PlaneId, TileId From,
            TileId? Target, double Progress, long ProcessedWeeks, float? Duration, float Elapsed,
            bool UsesRandom, TriggerRecord[] Entries);

        internal sealed record TriggerRecord(string StoryId, List<string> Tags, BehaviorStoryTrigger Trigger,
            float Chance, float Delay, bool HasTriggered);

        /// <summary>CardMgr 按原卡号提交的身份信息。定义和父卡在实例自身，不能从 CardBaseData 推断。</summary>
        public sealed class CardRecord
        {
            /// <summary>当前配置目录中必须存在的卡牌定义。</summary>
            public required string DefineId { get; init; }
            /// <summary>招式指向所属装备，独立卡指向自身。</summary>
            public required int ParentCardId { get; init; }
        }

        /// <summary>无需装配游戏对象就能读取的世界信息。</summary>
        public sealed class WorldRecord
        {
            /// <summary>世界生成种子。</summary>
            public required int RandomSeed { get; init; }
            /// <summary>本局已发放的实例编号，包括尚有历史引用的已离场对象。</summary>
            public required int[] IssuedIds { get; init; }
            /// <summary>最近一次分配副位面时的计数，独立于仍在场的位面数量。</summary>
            public required int LastPlaneId { get; init; }
            /// <summary>世界周历已过周数。</summary>
            public required long ElapsedWeeks { get; init; }
            /// <summary>物理时钟已执行的步数。</summary>
            public required int CurrentTick { get; init; }
            /// <summary>最近一个物理步长，单位为秒。</summary>
            public required float DeltaTime { get; init; }
            /// <summary>物理时钟累计秒数。</summary>
            public required float TotalTime { get; init; }
            /// <summary>本局受控修士的实例编号。</summary>
            public required int PlayerId { get; init; }
            /// <summary>玩家当前这轮培养的实例编号。</summary>
            public required int TrainId { get; init; }
        }
    }
}
