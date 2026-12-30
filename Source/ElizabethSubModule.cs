using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace ElizabethOfYork
{
    public class ElizabethSubModule : MBSubModuleBase
    {
        private const string ElizabethId = "dadg_lord_1_5";
        private static bool _patched;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            ApplyHarmonyPatches();
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            if (gameStarterObject is CampaignGameStarter starter)
            {
                starter.AddBehavior(new ElizabethBehavior());
            }
        }

        private static void ApplyHarmonyPatches()
        {
            if (_patched)
            {
                return;
            }
            _patched = true;

            Harmony harmony = new Harmony("com.elizabethofyork.marriageguard");

            MethodInfo suitable = AccessTools.Method(
                typeof(DefaultMarriageModel),
                nameof(DefaultMarriageModel.IsCoupleSuitableForMarriage),
                new[] { typeof(Hero), typeof(Hero) });
            if (suitable != null)
            {
                harmony.Patch(
                    suitable,
                    postfix: new HarmonyMethod(typeof(ElizabethSubModule), nameof(IsCoupleSuitable_Postfix)));
            }

            MethodInfo chance = AccessTools.Method(
                typeof(DefaultMarriageModel),
                nameof(DefaultMarriageModel.NpcCoupleMarriageChance),
                new[] { typeof(Hero), typeof(Hero) });
            if (chance != null)
            {
                harmony.Patch(
                    chance,
                    postfix: new HarmonyMethod(typeof(ElizabethSubModule), nameof(NpcCoupleMarriageChance_Postfix)));
            }
        }

        private static bool IsBlockedNpcMarriage(Hero firstHero, Hero secondHero)
        {
            bool hasElizabeth =
                (firstHero != null && string.Equals(firstHero.StringId, ElizabethId, StringComparison.Ordinal))
                || (secondHero != null && string.Equals(secondHero.StringId, ElizabethId, StringComparison.Ordinal));
            if (!hasElizabeth)
            {
                return false;
            }
            return firstHero != Hero.MainHero && secondHero != Hero.MainHero;
        }

        private static void IsCoupleSuitable_Postfix(Hero firstHero, Hero secondHero, ref bool __result)
        {
            if (__result && IsBlockedNpcMarriage(firstHero, secondHero))
            {
                __result = false;
            }
        }

        private static void NpcCoupleMarriageChance_Postfix(Hero firstHero, Hero secondHero, ref float __result)
        {
            if (__result > 0f && IsBlockedNpcMarriage(firstHero, secondHero))
            {
                __result = 0f;
            }
        }
    }

    internal sealed class ElizabethBehavior : CampaignBehaviorBase
    {
        private const string ElizabethId = "dadg_lord_1_5";
        private const string BetrothedKey = "ELIZABETH_YORK_BETROTHED";
        private const string WeddingOfferedKey = "ELIZABETH_YORK_WEDDING_OFFERED";

        private bool _betrothed;
        private bool _weddingOffered;

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(
                this, new Action<CampaignGameStarter>(this.OnSessionLaunched));
            CampaignEvents.HeroComesOfAgeEvent.AddNonSerializedListener(
                this, new Action<Hero>(this.OnHeroComesOfAge));
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(
                this, new Action(this.OnDailyTick));
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData(BetrothedKey, ref this._betrothed);
            dataStore.SyncData(WeddingOfferedKey, ref this._weddingOffered);
        }

        private static Hero FindElizabeth()
        {
            return Hero.FindFirst(
                h => h != null && string.Equals(h.StringId, ElizabethId, StringComparison.Ordinal));
        }

        private static bool IsElizabethGuardian(Hero speaker, Hero elizabeth)
        {
            if (speaker == null || elizabeth == null || speaker == Hero.MainHero || speaker == elizabeth)
            {
                return false;
            }
            if (!elizabeth.IsAlive || elizabeth.Spouse != null || Hero.MainHero.Spouse != null)
            {
                return false;
            }
            if (elizabeth.MapFaction != null && Hero.MainHero.MapFaction != null
                && FactionManager.IsAtWarAgainstFaction(Hero.MainHero.MapFaction, elizabeth.MapFaction))
            {
                return false;
            }
            bool isFather = elizabeth.Father == speaker;
            bool isClanLeader = elizabeth.Clan != null && speaker.Clan == elizabeth.Clan && speaker.IsClanLeader;
            return isFather || isClanLeader;
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            // Propose betrothal to her father or clan leader while she is unmarried
            starter.AddPlayerLine(
                "elizabeth_propose_betrothal",
                "hero_main_options",
                "elizabeth_betrothal_reply",
                "{=!}I wish to propose a betrothal to Princess Elizabeth of York.",
                () =>
                {
                    if (_betrothed)
                    {
                        return false;
                    }
                    Hero elizabeth = FindElizabeth();
                    return IsElizabethGuardian(Hero.OneToOneConversationHero, elizabeth);
                },
                null,
                100);

            starter.AddDialogLine(
                "elizabeth_betrothal_accept",
                "elizabeth_betrothal_reply",
                "hero_main_options",
                "{=!}House York gladly accepts. You have my word — Princess Elizabeth is betrothed to you.",
                () => Clan.PlayerClan != null && Clan.PlayerClan.Tier >= 3,
                () =>
                {
                    _betrothed = true;
                    _weddingOffered = false;
                    InformationManager.DisplayMessage(new InformationMessage(
                        "You are now betrothed to Princess Elizabeth of York.",
                        Colors.Green));
                },
                100);

            starter.AddDialogLine(
                "elizabeth_betrothal_refuse",
                "elizabeth_betrothal_reply",
                "hero_main_options",
                "{=!}Princess Elizabeth is of royal blood. Return when your clan has proven its renown (Clan Tier 3 or above).",
                () => Clan.PlayerClan == null || Clan.PlayerClan.Tier < 3,
                null,
                100);

            // Check betrothal status while waiting for her to come of age
            starter.AddPlayerLine(
                "elizabeth_check_betrothal",
                "hero_main_options",
                "elizabeth_check_betrothal_reply",
                "{=!}How fares my betrothed, Princess Elizabeth of York?",
                () =>
                {
                    if (!_betrothed)
                    {
                        return false;
                    }
                    Hero elizabeth = FindElizabeth();
                    return elizabeth != null && elizabeth.Age < 18f
                        && IsElizabethGuardian(Hero.OneToOneConversationHero, elizabeth);
                },
                () =>
                {
                    Hero elizabeth = FindElizabeth();
                    int yearsLeft = Math.Max(1, (int)Math.Ceiling(18f - (elizabeth?.Age ?? 0f)));
                    MBTextManager.SetTextVariable("ELIZABETH_AGE", ((int)(elizabeth?.Age ?? 0f)).ToString());
                    MBTextManager.SetTextVariable("ELIZABETH_WAIT", yearsLeft.ToString());
                },
                100);

            starter.AddDialogLine(
                "elizabeth_check_betrothal_reply",
                "elizabeth_check_betrothal_reply",
                "hero_main_options",
                "{=!}She is {ELIZABETH_AGE} years old now. In about {ELIZABETH_WAIT} year(s), when she comes of age, we shall hold the wedding.",
                null,
                null,
                100);

            // Fulfill betrothal via dialogue if she is already 18+
            starter.AddPlayerLine(
                "elizabeth_fulfill_betrothal",
                "hero_main_options",
                "elizabeth_fulfill_betrothal_reply",
                "{=!}Princess Elizabeth has come of age. I am ready to fulfill our betrothal.",
                () =>
                {
                    if (!_betrothed)
                    {
                        return false;
                    }
                    Hero elizabeth = FindElizabeth();
                    return elizabeth != null && elizabeth.Age >= 18f
                        && IsElizabethGuardian(Hero.OneToOneConversationHero, elizabeth);
                },
                null,
                100);

            starter.AddDialogLine(
                "elizabeth_fulfill_betrothal_reply",
                "elizabeth_fulfill_betrothal_reply",
                "close_window",
                "{=!}Then let the vows be spoken today! May House York and your house prosper together.",
                null,
                () =>
                {
                    Hero elizabeth = FindElizabeth();
                    if (elizabeth != null && elizabeth.IsAlive && elizabeth.Spouse == null && Hero.MainHero.Spouse == null)
                    {
                        MarriageAction.Apply(Hero.MainHero, elizabeth, true);
                        _betrothed = false;
                    }
                },
                100);

            AddElizabethDialogue(starter);
        }

        private static bool IsTalkingToElizabeth()
        {
            Hero speaker = Hero.OneToOneConversationHero;
            return speaker != null && string.Equals(speaker.StringId, ElizabethId, StringComparison.Ordinal);
        }

        private void AddElizabethDialogue(CampaignGameStarter starter)
        {
            const string hub = "hero_main_options";

            AddElizabethQuestion(starter, hub, "elizabeth_qa_father", 210,
                "{=!}What is it like being Edward IV's eldest daughter?",
                "{=!}People look at me and see a crown's bargain before they see a person. My father is tall as an oak and laughs like thunder when he wins, yet I have seen him stare at maps until the candles burn down to grease. Being his eldest means learning early that love and policy wear the same face.",
                () => IsTalkingToElizabeth());

            AddElizabethQuestion(starter, hub, "elizabeth_qa_mother", 209,
                "{=!}Tell me about your mother, Queen Elizabeth.",
                "{=!}The old lords whisper that she bewitched my father, because they cannot bear a woman who refuses to kneel. She taught me to keep my back straight when the wolves are at the door, and never to weep where anyone can count the tears.",
                () => IsTalkingToElizabeth());

            AddElizabethQuestion(starter, hub, "elizabeth_qa_roses", 208,
                "{=!}What do you make of this endless war of roses?",
                "{=!}White rose, red rose — both drink the same blood when the banners go up. My uncles and cousins have died for shades of cloth. Sometimes I think the only peace left in this realm will come when someone gathers both roses into one hand and refuses to let them tear each other apart.",
                () => IsTalkingToElizabeth());

            AddElizabethQuestion(starter, hub, "elizabeth_qa_court", 207,
                "{=!}You have seen the court from behind stone walls.",
                "{=!}I have spent enough nights in abbey stone and quiet chambers to know every prayer by heart. When you grow up with guards outside your door, you learn to listen to footsteps. You learn which lords smile because they mean it, and which smile because they are counting your brothers.",
                () => IsTalkingToElizabeth());

            AddElizabethQuestion(starter, hub, "elizabeth_qa_future", 206,
                "{=!}What do you wish for the future?",
                "{=!}A house that does not burn every ten winters, and children who do not have to flee in the dark before they can read. Give me a steady hearth and a lord who keeps his word, and I will give him a name that half of England still remembers.",
                () => IsTalkingToElizabeth());

            AddElizabethQuestion(starter, hub, "elizabeth_qa_betrothed", 205,
                "{=!}What do you think of our betrothal?",
                "{=!}A princess rarely gets a say in whose ring she wears, yet I have watched how you carry yourself. Keep faith with my house, and when the time comes, I will stand beside you not as a hostage, but as your partner.",
                () => IsTalkingToElizabeth() && _betrothed && Hero.OneToOneConversationHero.Spouse == null);

            AddElizabethQuestion(starter, hub, "elizabeth_qa_married", 204,
                "{=!}Do you ever miss the court of York?",
                "{=!}I miss my sisters' laughter in the solar, and the bells of Westminster at dusk. But a queen's court is made of whispers and knives, and here I know whose hand holds mine. You kept your promise, my lord — that is worth more than velvet.",
                () => IsTalkingToElizabeth() && Hero.OneToOneConversationHero.Spouse == Hero.MainHero);
        }

        private static void AddElizabethQuestion(
            CampaignGameStarter starter,
            string hub,
            string id,
            int priority,
            string question,
            string answer,
            Func<bool> condition)
        {
            string answerToken = id + "_answer";
            starter.AddPlayerLine(
                id,
                hub,
                answerToken,
                question,
                () => condition(),
                null,
                priority);
            starter.AddDialogLine(
                answerToken,
                answerToken,
                hub,
                answer,
                null,
                null,
                priority);
        }

        private void OnHeroComesOfAge(Hero hero)
        {
            if (hero != null && string.Equals(hero.StringId, ElizabethId, StringComparison.Ordinal))
            {
                TryOfferBetrothalWedding(hero);
            }
        }

        private void OnDailyTick()
        {
            if (!_betrothed || _weddingOffered)
            {
                return;
            }
            Hero elizabeth = FindElizabeth();
            if (elizabeth != null && elizabeth.Age >= 18f)
            {
                TryOfferBetrothalWedding(elizabeth);
            }
        }

        private void TryOfferBetrothalWedding(Hero elizabeth)
        {
            if (!_betrothed || _weddingOffered || elizabeth == null || !elizabeth.IsAlive)
            {
                return;
            }
            if (elizabeth.Age < 18f || elizabeth.Spouse != null || Hero.MainHero.Spouse != null)
            {
                return;
            }

            _weddingOffered = true;
            InformationManager.ShowInquiry(
                new InquiryData(
                    "Betrothal Fulfilled",
                    "Princess Elizabeth of York has come of age! Do you wish to fulfill your betrothal and wed her now?",
                    true,
                    true,
                    "Wed Now",
                    "Wait",
                    () =>
                    {
                        if (elizabeth.IsAlive && elizabeth.Spouse == null && Hero.MainHero.Spouse == null)
                        {
                            MarriageAction.Apply(Hero.MainHero, elizabeth, true);
                            _betrothed = false;
                        }
                    },
                    null),
                true,
                true);
        }
    }
}
