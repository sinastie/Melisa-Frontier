#nullable enable
using System.Linq;
using Content.Server._LuaM.RpPanel;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class RpErpMoodTest
{
    private const string Gentle = "медленно и нежно гладит себя по плечам.";
    private const string Harsh = "резко стискивает себя, срываясь на стон.";
    private const string Phrases = $$"""
        {
          "$buttons": {
            "MoodWarm": { "name": "Тепло", "category": "Solo", "moan": 0.1 },
            "MoodHeat": { "name": "Жар", "category": "Solo", "moan": 1 }
          },
          "MoodWarm:self": ["{{Gentle}}", "{{Harsh}}"],
          "MoodHeat:self": ["{{Gentle}}", "{{Harsh}}"]
        }
        """;

    private static readonly RpErpMood[] Moods =
    {
        RpErpMood.Tender, RpErpMood.Playful, RpErpMood.Passionate, RpErpMood.Rough,
    };

    [Test]
    public async Task EveryStateHasLines()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            Assert.Multiple(() =>
            {
                foreach (var mood in Moods)
                {
                    Check($"rp-erp-manner-{Slug(mood)}");
                    foreach (var next in Moods.Where(next => next != mood))
                        CheckLines($"rp-erp-shift-{Slug(mood)}-{Slug(next)}", 2);

                    foreach (var level in Enum.GetValues<RpErpLevel>())
                    {
                        Check($"rp-erp-lead-{Slug(mood)}-{Slug(level)}");
                        CheckLines($"rp-erp-moan-{Slug(level)}-{Slug(mood)}", 3);
                        if (level != RpErpLevel.Low)
                            CheckLines($"rp-erp-react-{Slug(level)}-{Slug(mood)}", 3);

                        foreach (var role in Enum.GetValues<RpErpRole>())
                        {
                            CheckLines($"rp-erp-tail-{Slug(role)}-{Slug(mood)}-{Slug(level)}", 3);
                            CheckLines($"rp-erp-self-tail-{Slug(role)}-{Slug(mood)}-{Slug(level)}", 3);
                        }
                    }
                }
            });

            void CheckLines(string key, int count)
            {
                for (var i = 1; i <= count; i++)
                    Check($"{key}-{i}");
            }

            void Check(string key) => Assert.That(loc.HasString(key), key);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FeelingsFollowSettings()
    {
        Assert.Multiple(() =>
        {
            Assert.That(RpErpFeel.Create(0, RpErpMood.Auto, 10f).Mood, Is.EqualTo(RpErpMood.Tender));
            Assert.That(RpErpFeel.Create(0, RpErpMood.Auto, 45f).Mood, Is.EqualTo(RpErpMood.Playful));
            Assert.That(RpErpFeel.Create(-80, RpErpMood.Auto, 80f).Mood, Is.EqualTo(RpErpMood.Passionate));
            Assert.That(RpErpFeel.Create(80, RpErpMood.Auto, 80f).Mood, Is.EqualTo(RpErpMood.Rough));
            Assert.That(RpErpFeel.Create(0, RpErpMood.Rough, 0f).Mood, Is.EqualTo(RpErpMood.Rough));
        });

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;

        await client.WaitPost(() => client.ResolveDependency<IConfigurationManager>().SetCVar(LuaMCVars.RpErpEnabled, true));
        await server.WaitPost(() =>
        {
            server.ResolveDependency<IConfigurationManager>().OverrideDefault(LuaMCVars.RpErpEnabled, true);
            server.ResolveDependency<IResourceManager>().UserData.WriteAllText(new ResPath("/rp_phrases.json"), Phrases);
            server.System<RpPanelSystem>().ReloadPhrases();
            mob = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
        });
        await pair.RunSeconds((float) RpPanelOwnerComponent.Cooldown.TotalSeconds + 1f);

        await server.WaitAssertion(() =>
        {
            var tones = server.System<RpToneSystem>();
            Assert.That(tones.Read(Gentle).HasFlag(RpTone.Tender | RpTone.Slow));
            Assert.That(tones.Read(Harsh).HasFlag(RpTone.Rough | RpTone.Hot));
            Assert.That(tones.Read("садится рядом."), Is.EqualTo(RpTone.None));

            var panel = server.EntMan.GetComponent<RpPanelOwnerComponent>(mob);

            for (var i = 0; i < 10; i++)
            {
                Act("MoodWarm", RpErpMood.Tender);
                Assert.That(panel.Recent, Does.Not.Contain(Harsh));
            }

            Assert.That(panel.Recent, Does.Contain(Gentle));
            var mild = Arousal();

            Act("MoodWarm", RpErpMood.Rough);
            var loc = server.ResolveDependency<ILocalizationManager>();
            Assert.That(panel.Recent, Does.Contain(Harsh));
            Assert.That(panel.Recent.Any(line => line == loc.GetString("rp-erp-shift-tender-rough-1") ||
                                                 line == loc.GetString("rp-erp-shift-tender-rough-2")));

            server.EntMan.RemoveComponent<RpArousalComponent>(mob);
            panel.Recent.Clear();
            for (var i = 0; i < 6; i++)
                Act("MoodHeat", RpErpMood.Tender);

            Assert.That(Arousal() / 6f, Is.GreaterThan(mild / 10f * 1.5f));
            Assert.That(panel.Recent.Any(line => Enumerable.Range(1, 3).Any(i =>
                line == loc.GetString($"rp-erp-react-mid-{Slug(RpErpFeel.Create(0, RpErpMood.Auto, 45f).Mood)}-{i}"))));

            void Act(string action, RpErpMood mood)
            {
                panel.LastInteraction = -RpPanelOwnerComponent.Cooldown;
                Assert.That(server.System<RpPanelSystem>().ProcessInteraction(mob, mob, action, false, 0, mood), action);
            }

            float Arousal() => server.EntMan.GetComponent<RpArousalComponent>(mob).Value;
        });

        await pair.CleanReturnAsync();
    }

    private static string Slug(Enum value) => value.ToString().ToLowerInvariant();
}
