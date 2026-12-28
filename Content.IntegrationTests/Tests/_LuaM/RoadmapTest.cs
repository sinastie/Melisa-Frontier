#nullable enable
using System.Linq;
using Content.Client._LuaM.Roadmap;
using Content.Server.Administration.Managers;
using Content.Shared._LuaM.Roadmap;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class RoadmapTest
{
    [Test]
    public async Task OnlyHostEditsAndEveryoneSees()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var admin = pair.Server.ResolveDependency<IAdminManager>();
        var roadmap = client.System<RoadmapSystem>();
        var window = default(RoadmapWindow)!;
        var original = 0;

        await pair.Server.WaitPost(() =>
        {
            admin.PromoteHost(pair.Player!);
            admin.DeAdmin(pair.Player!);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            original = roadmap.Items.Count;
            Assert.That(original, Is.GreaterThan(0));
            window = new RoadmapWindow();
            window.OpenCentered();
            foreach (var stage in Enum.GetValues<RoadmapStage>())
            {
                Assert.DoesNotThrow(() => _ = new RoadmapItemEditor(new RoadmapItem { Stage = stage }, Color.White), $"{stage}");
            }

            roadmap.Save(new RoadmapItem { Name = "Чужая правка" });
        });
        await pair.RunTicksSync(10);
        Assert.That(roadmap.Items, Has.Count.EqualTo(original));

        await pair.Server.WaitPost(() => admin.ReAdmin(pair.Player!));
        await pair.RunTicksSync(10);
        await client.WaitPost(() =>
        {
            roadmap.Save(new RoadmapItem { Stage = RoadmapStage.Later, Name = " Первый " });
            roadmap.Save(new RoadmapItem { Stage = RoadmapStage.Later, Name = "Второй" });
        });
        await pair.RunTicksSync(10);
        Assert.That(roadmap.Items.TakeLast(2).Select(i => i.Name), Is.EqualTo(new[] { "Первый", "Второй" }));

        await client.WaitPost(() => roadmap.Move(roadmap.Items[^1].Id, true));
        await pair.RunTicksSync(10);
        Assert.That(roadmap.Items.TakeLast(2).Select(i => i.Name), Is.EqualTo(new[] { "Второй", "Первый" }));

        await client.WaitPost(() => roadmap.Delete(roadmap.Items[^1].Id));
        await pair.RunTicksSync(10);
        Assert.That(roadmap.Items, Has.Count.EqualTo(original + 1));

        await client.WaitPost(() =>
        {
            roadmap.Reset();
            window.Close();
        });
        await pair.RunTicksSync(10);
        Assert.That(roadmap.Items, Has.Count.EqualTo(original));

        await pair.CleanReturnAsync();
    }
}
