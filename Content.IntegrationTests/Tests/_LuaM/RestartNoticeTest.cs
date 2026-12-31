#nullable enable
using Content.Client._LuaM.HUD;
using Robust.Server.Console;
using ClientNotice = Content.Client._Technovoid.RestartNotice.RestartNoticeSystem;
using ServerNotice = Content.Server._Technovoid.RestartNotice.RestartNoticeSystem;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class RestartNoticeTest
{
    [Test]
    public async Task ConsoleTimerReachesPlayers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var console = server.ResolveDependency<IServerConsoleHost>();
        var notice = client.System<ClientNotice>();

        Assert.That(notice.Left, Is.Null);
        await server.WaitPost(() => console.ExecuteCommand("restartnotice 840"));
        await pair.RunTicksSync(10);
        Assert.That(notice.Left, Is.InRange(TimeSpan.FromMinutes(13), TimeSpan.FromMinutes(14)));

        await server.WaitPost(() => console.ExecuteCommand("restartnotice 30"));
        await pair.RunTicksSync(10);
        Assert.That(notice.Left, Is.LessThan(TimeSpan.FromMinutes(1)));
        await client.WaitAssertion(() =>
        {
            var panel = new ShiftInfoPanel();
            panel.UpdateRestart(notice.Left);
            Assert.That(panel.HasContent);
            panel.UpdateRestart(null);
            Assert.That(panel.HasContent, Is.False);
        });

        await server.WaitPost(() => console.ExecuteCommand("restartnotice off"));
        await pair.RunTicksSync(10);
        Assert.Multiple(() =>
        {
            Assert.That(notice.Left, Is.Null);
            Assert.That(server.System<ServerNotice>().Left, Is.Null);
        });
        await pair.CleanReturnAsync();
    }
}
