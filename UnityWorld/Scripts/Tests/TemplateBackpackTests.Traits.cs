using UnityWorld.Core;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnityWorld.Game.Data;
using UnityWorld.Game.Domain;

namespace UnityWorld.Tests
{
    /// <summary>验证初始特质、外观和特质卡移除。</summary>
    public static partial class TemplateBackpackTests
    {
        private static void GlobalInitialTraitCounts()
        {
            var manager = NpcMgr.Instance;
            var traits = manager.TraitSystem;
            var original = GlobalSettingMgr.Instance!;
            var fixtureRoot = Directory.CreateTempSubdirectory("npc-trait-quota-");
            var fixtureData = fixtureRoot.CreateSubdirectory("Data");
            string fixturePath = Path.Combine(fixtureData.FullName, "GlobalSetting.json");
            var settings = new GlobalSettingMgr(fixtureRoot.FullName);
            var actors = new List<Npc>();
            try
            {
                File.WriteAllText(fixturePath, """[{"Key":"InitialCardIds","ListValue":["Behavior_heal","Behavior_heal","card_jin_needle"]},{"Key":"InitialTraitCounts","ListValue":[{"Category":"personality","Count":1}]}]""");
                settings.Init();
                manager.Init();
                var generated = manager.AssembleGenerated(new NpcDefine { ID = "generated-trait-quota" });
                actors.Add(generated);
                Check(traits.GetTraits(generated.Id, "personality").Count == 1, "普通 NPC 按全局配置补一项性格");

                var preset = new NpcDefine { ID = "preset-trait-quota", InitialTraits = ["brave"] };
                var generatedWithPreset = manager.AssembleGenerated(preset);
                actors.Add(generatedWithPreset);
                Check(traits.GetTraits(generatedWithPreset.Id, "personality").Count == 1 && generatedWithPreset.HasTrait("brave"),
                    "预设性格占用生成名额");

                var player = manager.AssembleGenerated(new NpcDefine { ID = "player-without-trait-quota" }, NpcAssemblySource.Player);
                actors.Add(player);
                var template = manager.Assemble(Basic());
                actors.Add(template);
                Check(traits.GetTraits(player.Id, "personality").Count == 0 && traits.GetTraits(template.Id, "personality").Count == 0,
                    "手工装配的玩家和试战模板不从全局配置补抽");

                // 初始持卡与特质配额独立，临时模板也应持有，且同名行为卡不能合并。
                foreach (var actor in actors)
                {
                    var actions = BehaviorMgr.Instance.GetCards(actor.Id);
                    Check(actions.Select(action => action.DefineId).SequenceEqual(["Behavior_heal", "Behavior_heal"])
                        && actions.Select(action => action.Id).Distinct().Count() == 2
                        && actions.All(action => action.OwnerId == actor.Id && actor.GetAllCardIds().Contains(action.Id)),
                        "每种出生来源都按配置获得两张独立的疗伤卡");
                    Check(actor.GetAllCards().Count(card => card.DefineId == "card_jin_needle") == 1
                        && actor.GetStageCardSnapshot().AllCards.All(card => !card.IsBehaviorCard && card.DefineId != "card_jin_needle"),
                        "普通初始牌与行为牌仅持有，不自动占用模板摆位或候补位置");
                }

                Check(traits.AddTrait(generatedWithPreset, "generous") && traits.GetTraits(generatedWithPreset.Id, "personality").Count == 2,
                    "后天获得性格不占用生成配额");
            }
            finally
            {
                foreach (var actor in actors) manager.Remove(actor.Id);
                settings.End();
                original.Init();
                manager.Init();
                File.Delete(fixturePath);
                fixtureData.Delete();
                fixtureRoot.Delete();
            }
        }

        private static void PersonalityTraitsPreserveOriginalValues()
        {
            var manager = NpcMgr.Instance;
            var npc = manager.Assemble(Basic());
            try
            {
                var personality = manager.PersonalitySystem.GetData(npc.Id);
                float[] ReadPersonality() =>
                [
                    npc.GetBoldness(), npc.GetCompassion(), npc.GetGreed(), npc.GetHonor(),
                    npc.GetRationality(), npc.GetSociability(), npc.GetVengefulness(), npc.GetZeal()
                ];

                var original = ReadPersonality();
                Check(manager.TraitSystem.AddTrait(npc, "brave") && ReadPersonality().SequenceEqual(original),
                    "持有勇敢时八维性格沿用出生值");
                Check(ReferenceEquals(personality, manager.PersonalitySystem.GetPersonality(npc.Id)),
                    "性格系统返回角色原有性格数据");
                Check(manager.TraitSystem.RemoveTrait(npc, "brave") && ReadPersonality().SequenceEqual(original),
                    "移除勇敢时八维性格沿用出生值");
            }
            finally
            {
                manager.Remove(npc.Id);
            }
        }

        private static void TraitAppearanceUsesBaseLook()
        {
            var manager = NpcMgr.Instance;
            var low = TraitDefineMgr.Instance.Get("brave");
            var high = TraitDefineMgr.Instance.Get("generous");
            var originalLow = low.Appearance;
            var originalHigh = high.Appearance;
            var npc = manager.Assemble(Basic());
            try
            {
                var basis = manager.AppearanceSystem.GetData(npc.Id);
                var original = basis.Parts["hairFront"];
                var alternatives = GameDataMgr.Instance.Appearance.Parts(basis.Rig)
                    .Where(part => part.Slot == "hairFront" && part.Address != original.Address).Take(2).ToArray();
                low.Appearance = [new(basis.Rig, "hairFront", alternatives[0].Address, 1)];
                high.Appearance = [new(basis.Rig, "hairFront", alternatives[1].Address, 2)];
                Check(manager.TraitSystem.AddTrait(npc, low.ID) && manager.TraitSystem.AddTrait(npc, high.ID),
                    "为同一插槽挂两个外观贡献");
                Check(npc.AppearanceData.Parts["hairFront"].Address == alternatives[1].Address &&
                    basis.Parts["hairFront"] == original, "按优先级显示且基础外观保留");

                manager.TraitSystem.RemoveTrait(npc, high.ID);
                Check(npc.AppearanceData.Parts["hairFront"].Address == alternatives[0].Address, "撤销后露出剩余外观");
                manager.TraitSystem.RemoveTrait(npc, low.ID);
                Check(npc.AppearanceData.Parts["hairFront"] == original, "撤销最后一项后恢复基础外观");
            }
            finally
            {
                low.Appearance = originalLow;
                high.Appearance = originalHigh;
                manager.Remove(npc.Id);
            }
            Check(!manager.AppearanceSystem.Contains(npc.Id), "注销角色时注销基础外观");
        }

        private static void TraitCardUsesNormalRemoval()
        {
            var manager = NpcMgr.Instance;
            var trait = TraitDefineMgr.Instance.Get("brave");
            var configuredCards = trait.Cards;
            Npc? npc = null;
            try
            {
                trait.Cards = ["card_jin_slash"];
                var template = Basic();
                template.InitialTraits = [trait.ID];
                npc = manager.Assemble(template);
                var owned = npc.GetAllCards().First(card => card.DefineId == "card_jin_slash");
                Check(npc.HasTrait(trait.ID) && manager.TraitSystem.GetGrantedCardIds(npc.Id, trait.ID).Count == 1,
                    "模板出生回调授予初始 Trait 和它附带的卡");
                Check(manager.TraitSystem.RemoveTrait(npc, trait.ID) &&
                    npc.GetBackpackCardPosition(owned.Id) == new BackpackPosition(1, 1),
                    "失去未装配的 Trait 卡时保留配装");
                Check(manager.TraitSystem.AddTrait(npc, trait.ID), "Trait 赋予同定义的独立卡实例");
                int granted = manager.TraitSystem.GetGrantedCardIds(npc.Id, trait.ID).Single();
                var main = npc.GetMainGongFa();
                Check(npc.PlaceBackpackCard(granted, 2, 1).Success, "附带卡已实际入场");
                Check(manager.TraitSystem.RemoveTrait(npc, trait.ID) &&
                    !npc.GetAllCardIds().Contains(granted) && CardMgr.Instance.GetById(granted) == null &&
                    npc.GetBackpackCardPosition(owned.Id) == new BackpackPosition(1, 1) &&
                    npc.GetBackpackSnapshot().GetPosition(granted) == null && !npc.GetFieldIds().Contains(granted) &&
                    main != null && npc.GetMainGongFa()?.Id == main.Id && npc.HasTrait("PracticePath_Ling"),
                    "只收回特质授予的上场实例，同名卡位置、主功法和道途保留");
                Check(npc.ValidateBackpackLayout().Success && StageNpc.CreateStageNpc(npc) != null, "特质到期后仍可直接进战");
            }
            finally
            {
                trait.Cards = configuredCards;
                if (npc != null) manager.Remove(npc.Id);
            }
        }
    }
}
