#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._Technovoid.HitLocation;
using Content.Shared._Shitmed.Targeting;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class HitLocationTest
{
    [Test]
    public async Task ShotLandsWhereItFlies()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var hits = server.System<HitLocationSystem>();
        var transform = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var human = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            var center = transform.GetMapCoordinates(human);

            (TargetBodyPart Part, float Scale) Shoot(Vector2 offset, Vector2 direction)
            {
                var landed = new Dictionary<(TargetBodyPart, float), int>();
                for (var i = 0; i < 600; i++)
                {
                    hits.Shoot(human, null, new MapCoordinates(center.Position + offset, center.MapId), direction);
                    Assert.That(hits.TryGet(human, out var part, out var scale));
                    hits.Clear();
                    Assert.That(hits.TryGet(human, out _, out _), Is.False);
                    landed[(part, scale)] = landed.GetValueOrDefault((part, scale)) + 1;
                }

                return landed.MaxBy(pair => pair.Value).Key;
            }

            transform.SetLocalRotation(human, Direction.South.ToAngle());
            Assert.That(Shoot(new Vector2(-2f, 0.3f), Vector2.UnitX), Is.EqualTo((TargetBodyPart.Head, 1.4f)));
            Assert.That(TargetBodyPart.Feet.HasFlag(Shoot(new Vector2(-2f, -0.42f), Vector2.UnitX).Part));
            Assert.That((TargetBodyPart.RightArm | TargetBodyPart.RightHand).HasFlag(Shoot(new Vector2(-0.2f, -2f), Vector2.UnitY).Part));

            transform.SetLocalRotation(human, Direction.North.ToAngle());
            Assert.That((TargetBodyPart.LeftArm | TargetBodyPart.LeftHand).HasFlag(Shoot(new Vector2(-0.2f, -2f), Vector2.UnitY).Part));
        });

        await pair.CleanReturnAsync();
    }
}
