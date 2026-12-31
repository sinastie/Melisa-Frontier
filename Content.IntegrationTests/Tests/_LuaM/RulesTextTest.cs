#nullable enable
using Content.Client._Technovoid.RulesEditor;
using Content.Server.Administration.Managers;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class RulesTextTest
{
    private static readonly ProtoId<GuideEntryPrototype> Ruleset = "LuaMRuleset";
    private static readonly ProtoId<GuideEntryPrototype> Rule = "LuaMRule0";

    [Test]
    public async Task OnlyHostEditsAndEveryoneSees()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var admin = pair.Server.ResolveDependency<IAdminManager>();
        var rules = client.ResolveDependency<IUserInterfaceManager>().GetUIController<RulesTextUIController>();
        var proto = client.ResolveDependency<IPrototypeManager>();
        var window = default(RulesWindow)!;

        await pair.Server.WaitPost(() =>
        {
            admin.PromoteHost(pair.Player!);
            admin.DeAdmin(pair.Player!);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            window = new RulesWindow();
            window.OpenCentered();
            var ruleset = proto.Index(Ruleset);
            Assert.That(RulesMarkup.FindError(rules.GetText(ruleset)), Is.Null);
            foreach (var id in ruleset.Children)
            {
                Assert.That(RulesMarkup.FindError(rules.GetText(proto.Index(id))), Is.Null, $"{id}");
            }

            Assert.That(RulesMarkup.FindError("[bold]текст"), Is.Not.Null);
            Assert.That(RulesMarkup.FindError("# \nтекст"), Is.Not.Null);
            rules.Save(Rule, "Чужая правка");
        });
        await pair.RunTicksSync(10);
        Assert.That(rules.IsEdited(Rule), Is.False);

        await pair.Server.WaitPost(() => admin.ReAdmin(pair.Player!));
        await pair.RunTicksSync(10);
        await client.WaitPost(() => rules.Save(Rule, "# Новое <правило>"));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(rules.GetText(proto.Index(Rule)), Is.EqualTo("# Новое <правило>"));
            Assert.That(rules.GetMarkup(Rule), Does.Contain("# Новое \\<правило>"));
            window.HandleClick(Rule);
            rules.Save(Rule, null);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(rules.IsEdited(Rule), Is.False);
            window.Close();
        });

        await pair.CleanReturnAsync();
    }
}
