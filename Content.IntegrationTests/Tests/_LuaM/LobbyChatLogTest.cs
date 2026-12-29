using System;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Database;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class LobbyChatLogTest
{
    [Test]
    public async Task LobbyLogReachesDatabaseBeforeRoundStart()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, InLobby = true, AdminLogsEnabled = true });
        var server = pair.Server;
        var logs = server.ResolveDependency<IAdminLogManager>();
        var database = server.ResolveDependency<IServerDbManager>();
        var ticker = server.System<GameTicker>();
        var text = Guid.NewGuid().ToString();

        await server.WaitPost(() => logs.Add(LogType.Chat, LogImpact.Low, $"Server announcement: {text}"));

        await PoolManager.WaitUntil(server, async () =>
        {
            await foreach (var message in database.GetAdminLogMessages(new LogFilter { Round = ticker.RoundId }))
            {
                if (message.Contains(text))
                    return true;
            }

            return false;
        });

        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
        await pair.CleanReturnAsync();
    }
}
