#nullable enable
using System.Numerics;
using Content.Server.Sandbox;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class EraserGuardTest
{
    [Test]
    public async Task PlayersNeedDoubleClick()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var dummy = await server.AddDummySession();
        EntityUid user = default;
        EntityUid target = default;
        EntityUid locker = default;
        EntityUid wall = default;

        await server.WaitPost(() =>
        {
            server.System<SandboxSystem>().IsSandboxEnabled = true;
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            locker = server.EntMan.SpawnEntity(null, map.GridCoords);
            target = server.EntMan.SpawnEntity("MobHuman", new Robust.Shared.Map.EntityCoordinates(locker, Vector2.Zero));
            wall = server.EntMan.SpawnEntity("WallSolid", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            server.PlayerMan.SetAttachedEntity(dummy, target);
        });
        await pair.RunTicksSync(10);

        await Click(wall);
        Assert.That(Exists(wall), Is.False);

        await Click(user);
        await pair.RunTicksSync(90);
        await Click(user);
        Assert.That(Exists(user));

        await Click(locker);
        await Click(target);
        Assert.That(Exists(user) && Exists(locker) && Exists(target));

        await Click(target);
        Assert.That(Exists(target), Is.False);
        Assert.That(Exists(user) && Exists(locker));

        await pair.CleanReturnAsync();
        return;

        bool Exists(EntityUid uid) => server.EntMan.EntityExists(uid);

        async Task Click(EntityUid uid)
        {
            var message = new MsgPlacement
            {
                PlaceType = PlacementManagerMessage.RequestEntRemove,
                EntityUid = server.EntMan.GetNetEntity(uid),
            };
            await client.WaitPost(() => client.ResolveDependency<IClientNetManager>().ClientSendMessage(message));
            await pair.RunTicksSync(5);
        }
    }
}
