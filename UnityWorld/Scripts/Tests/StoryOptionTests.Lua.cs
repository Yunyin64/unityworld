using System.Text.Json;
using UnityWorld.Core;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests;

public static partial class StoryOptionTests
{
    internal static string WriteFixture(string root)
    {
        string source = Path.Combine(AppContext.BaseDirectory, "Data");
        string data = Path.Combine(root, "Data");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(data, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        var definitions = new List<StoryBaseDefine>();
        var cases = Directory.CreateDirectory(Path.Combine(data, "Story", "Trial")).FullName;
        WriteBattleTriggers(cases);
        var study = Directory.CreateDirectory(Path.Combine(data, "Story", "Cave", "Study")).FullName;
        void Script(string directory, string id, string code)
        {
            var folder = Directory.CreateDirectory(Path.Combine(directory, "Lua"));
            File.WriteAllText(Path.Combine(folder.FullName, id + ".lua"), code);
        }
        void Story(string id, string code, params string[] choices)
        {
            definitions.Add(new StoryDefine { ID = id, IsHide = choices.Length == 0, Title = id, Text = id, OptionIds = [.. choices] });
            Script(cases, id, code);
        }
        void Option(string id, string code, params string[] inject)
        {
            definitions.Add(new OptionDefine { ID = id, Text = id, StoryIds = [.. inject] });
            Script(cases, id, code);
        }

        Story("blocked", """
            return {
                CanTrigger = function(self, ctx) return false end,
                Apply = function(self, ctx) error("不合格故事被执行") end
            }
            """);
        Story("hidden", """
            local t = {}
            function t:Apply(ctx)
                GiveTrait(ctx, ctx.SubjectId, "story_mark")
                assert(NpcHasTrait(ctx, "story_mark"))
                RemoveTrait(ctx, ctx.SubjectId, "story_mark")
                TriggerEvent(ctx, "test.hidden")
            end
            return t
            """);
        Story("grant", """
            local t = {}
            function t:Apply(ctx)
                GiveTrait(ctx, ctx.SubjectId, "story_mark")
                AddToKarmaPool(ctx, ctx.SubjectId, "hidden", 1)
                assert(ctx.StoryId == "grant" and ctx.OptionId == nil)
                TriggerEvent(ctx, "test.grant")
            end
            return t
            """, "plain", "chain");
        Story("shared", "return {}", "plain");
        File.WriteAllText(Path.Combine(cases, "Visits.json"), """
            [{"Type":"Story","ID":"visit","IsHide":false,"Title":"来访","Text":"道友来访",
              "OptionIds":["plain","marked"],"Actions":[{"Action":"TriggerEvent","EventName":"test.visit.json"}]}]
            """);
        Script(cases, "visit", """
            return {
                CanTrigger = function(self, ctx)
                    return NpcHasTrait(ctx, "story_mark")
                end,
                Apply = function(self, ctx)
                    TriggerEvent(ctx, "test.visit.lua")
                end
            }
            """);
        Story("only_marked", "return {}", "marked");
        Option("marked", """
            return {
                CanChoose = function(self, ctx) return NpcHasTrait(ctx, "story_mark") end,
                Apply = function(self, ctx) RemoveTrait(ctx, ctx.SubjectId, "story_mark") end
            }
            """);
        Story("nested", """
            return { Apply = function(self, ctx) TriggerStory(ctx, "shared") end }
            """, "plain");
        Story("empty", "return {}", "impossible");
        Story("broken", "return {}", "error_choice");
        Story("no_bool", "return { CanTrigger = function(self, ctx) end }");
        Story("wrong_bool", "return { CanTrigger = function(self, ctx) return 1 end }");
        Story("impure", """
            return { CanTrigger = function(self, ctx)
                AddToKarmaPool(ctx, ctx.SubjectId, "hidden", 1)
                return true
            end }
            """);
        Story("next", """
            return { Apply = function(self, ctx)
                assert(ctx.StoryId == "next")
                ctx.Rng:Range(0, 10)
                TriggerEvent(ctx, "test.next")
            end }
            """, "plain");
        Story("later", """
            return { CanTrigger = function(self, ctx)
                assert(ctx.Rng == nil)
                return NpcHasTrait(ctx, "story_mark")
            end }
            """);
        Option("plain", """
            local t = {}
            function t:Apply(ctx)
                assert(self.used == nil)
                self.used = true
                TriggerEvent(ctx, "test.plain")
            end
            return t
            """);
        Option("special", """
            local t = {}
            function t:CanChoose(ctx)
                assert(ctx.Rng == nil)
                assert(NpcStatAbove(ctx, "JiYuan", 0))
                assert(not NpcStatAbove(ctx, "JiYuan", 999))
                return NpcStatAbove(ctx, "JiYuan", 10) and NpcHasTrait(ctx, "story_mark")
            end
            function t:Apply(ctx)
                RemoveTrait(ctx, ctx.SubjectId, "story_mark")
                assert(not NpcHasTrait(ctx, "story_mark"))
                AddToKarmaPool(ctx, ctx.SubjectId, "hidden", 1)
                assert(ctx.StoryId == "grant" and ctx.OptionId == "special")
                TriggerEvent(ctx, "test.special")
            end
            return t
            """, "grant", "shared");
        Option("chain", """
            local t = {}
            function t:Apply(ctx)
                TriggerEvent(ctx, "test.reenter")
                TriggerStory(ctx, "next")
                assert(ctx.StoryId == "grant" and ctx.OptionId == "chain")
            end
            return t
            """);
        Option("impossible", """
            return { CanChoose = function() return false end, Apply = function() error("禁止执行") end }
            """);
        Script(study, "error_choice", """return { Apply = function() error("test.option.failure") end }""");
        File.WriteAllText(Path.Combine(study, "Study.json"), """
            [{"Type":"Story","ID":"study","IsHide":false,"Title":"山中洞府","Text":"得见残卷","OptionIds":["read","plain"],
              "Conditions":[{"Condition":"NpcStatAbove","StatId":"JiYuan","Threshold":9.5},
                            {"Condition":"NpcHasTrait","TraitId":"story_mark"}],
              "Actions":[{"Action":"RemoveTrait","TraitId":"story_mark"},
                         {"Action":"AddToKarmaPool","StoryId":"hidden","Weight":1}]}]
            """);
        Script(study, "study", """
            return {
                CanTrigger = function(self, ctx)
                    assert(ctx.Rng == nil and NpcHasTrait(ctx, "story_mark"))
                    return NpcStatAbove(ctx, "JiYuan", 10)
                end,
                Apply = function(self, ctx)
                    assert(ctx.StoryId == "study" and not NpcHasTrait(ctx, "story_mark"))
                    GiveTrait(ctx, ctx.SubjectId, "story_mark")
                end
            }
            """);
        File.WriteAllText(Path.Combine(study, "Mixed.json"), """
            [{"Type":"Option","ID":"read","Text":"参悟","Conditions":[{"Condition":"NpcHasTrait","TraitId":"story_mark"}],
              "Actions":[{"Action":"AddGongFaProgress","Amount":20},{"Action":"RemoveTrait","TraitId":"story_mark"}]},
             {"Type":"Option","ID":"error_choice","Text":"中断","Actions":[{"Action":"TriggerEvent","EventName":"test.once"},
                                                      {"Action":"TriggerEvent","EventName":"test.beforeError"}]}]
            """);
        Script(study, "read", """
            return {
                CanChoose = function(self, ctx)
                    assert(ctx.Rng == nil and NpcHasTrait(ctx, "story_mark"))
                    return true
                end,
                Apply = function(self, ctx)
                    assert(ctx.OptionId == "read" and not NpcHasTrait(ctx, "story_mark"))
                    assert(AddGongFaProgress(ctx, 10) == 3)
                end
            }
            """);
        File.WriteAllText(Path.Combine(cases, "Cases.json"), JsonSerializer.Serialize(definitions));
        File.WriteAllText(Path.Combine(data, "Trait", "StoryTest.json"),
            """[{"ID":"story_mark","Type":"Npc","Category":"测试","DisplayName":"试炼印记"}]""");
        return data;
    }

    private static void ScriptContract(string data, string root)
    {
        foreach (var malformed in new[] { """{"Type":"Story","ID":"bad_conditions","Conditions":null}""", """{"Type":"Story","ID":"bad_actions","Actions":[null]}""" })
        {
            var definition = JsonSerializer.Deserialize<StoryBaseDefine>(malformed)!;
            Fails(() => StoryEffectFunc.Validate(definition), nameof(NullReferenceException), "StoryEffectFunc.Validate");
        }

        void Reject(string call, string error, string detail, string list = "Actions")
        {
            var json = $$"""{"Type":"Story","ID":"invalid_api","{{list}}":[{{call}}]}""";
            Fails(() => StoryEffectFunc.Validate(JsonSerializer.Deserialize<StoryBaseDefine>(json)!), error, detail);
        }
        Reject("""{"Action":"UnknownAction"}""", nameof(KeyNotFoundException), "UnknownAction");
        Reject("""{"Action":"NpcHasTrait","TraitId":"story_mark"}""", nameof(KeyNotFoundException), "NpcHasTrait");
        Reject("""{"Condition":"AddGongFaProgress","Amount":20}""", nameof(KeyNotFoundException), "AddGongFaProgress", "Conditions");
        Reject("""{"Amount":20}""", nameof(KeyNotFoundException), "Action");
        Reject("""{"Action":"AddGongFaProgress"}""", nameof(KeyNotFoundException), "Amount");
        Reject("""{"Action":"AddGongFaProgress","Amount":"20"}""", nameof(JsonException), "System.Int32");
        Reject("""{"Action":"AddGongFaProgress","Amount":20,"Other":1}""", nameof(KeyNotFoundException), "Other");
        Reject("""{"Action":"AddGongFaProgress","Amount":20,"Result":0}""", nameof(KeyNotFoundException), "Result");

        var export = Path.Combine(root, "export");
        APIMgr.Instance.ExportLua(export);
        foreach (var file in new[] { "Global_Action.lua", "Npc_Action.lua", "Npc_Condition.lua" })
        {
            string Read(string path) => File.ReadAllText(Path.Combine(path, file)).ReplaceLineEndings("\n").TrimEnd();
            Check(Read(export) == Read(Path.Combine(data, "LuaScripts")), file + " 与 APIMgr 导出一致");
        }
        var script = Path.Combine(data, "Story", "Trial", "Lua", "plain.lua");
        string saved = File.ReadAllText(script);
        try
        {
            File.Move(script, script + ".bak");
            Fails(StoryMgr.Instance.Begin, "plain.lua");
            File.WriteAllText(script, "return 2");
            Fails(StoryMgr.Instance.Begin, nameof(InvalidCastException), "LuaTable");
            File.WriteAllText(script, "return {}");
            Fails(StoryMgr.Instance.Begin, nameof(KeyNotFoundException), "Apply");
            File.WriteAllText(script, "return {Apply=1}");
            Fails(StoryMgr.Instance.Begin, nameof(InvalidCastException), "LuaFunction");
            File.WriteAllText(script, "return {CanChoose=true,Apply=function() end}");
            Fails(StoryMgr.Instance.Begin, nameof(InvalidCastException), "LuaFunction");
            File.WriteAllText(script, "error('test.broken.file')");
            Fails(StoryMgr.Instance.Begin, "test.broken.file", "plain.lua");
            File.WriteAllText(script, "return { Apply = function() error('不能在预检时执行') end }");
            StoryMgr.Instance.Begin();
        }
        finally { File.WriteAllText(script, saved); }

        var npc = NpcMgr.Instance.Birth(new BirthContext());
        var mgr = StoryMgr.Instance;
        Fails(() => mgr.TriggerStory("no_bool", npc), "Enumerable.Single", "StoryEffectFunc.CanRun");
        Fails(() => mgr.TriggerStory("wrong_bool", npc), nameof(InvalidCastException), "System.Boolean");
        Fails(() => mgr.TriggerStory("impure", npc), "Condition", "AddToKarmaPool");
        Check(mgr.KarmaCount(npc.Id) == 0 && mgr.GetPending(npc) == null, "错误条件不能修改池或产生遭遇");
        NpcMgr.Instance.Remove(npc.Id);
    }
}
