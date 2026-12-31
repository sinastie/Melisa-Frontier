using Content.Server._Technovoid.Interference;
using Content.Shared._Lua.SpaceHazards;
using Robust.Shared.Prototypes;

namespace Content.Server._Lua.SpaceHazards;

public sealed partial class NebulaWeatherSystem
{
    private static readonly ProtoId<NebulaWeatherPrototype> InterferenceWeather = "LuaMInterference";

    private void RecordInterference()
    {
        var query = EntityQueryEnumerator<InterferenceTargetComponent>();
        while (query.MoveNext(out var uid, out var target))
        {
            if (!target.Covered)
                continue;

            if (!_weatherSnapshots.TryGetValue(uid, out var snapshot))
            {
                snapshot = new Dictionary<ProtoId<NebulaWeatherPrototype>, float>();
                _weatherSnapshots.Add(uid, snapshot);
            }

            snapshot[InterferenceWeather] = 1f;
        }
    }
}
