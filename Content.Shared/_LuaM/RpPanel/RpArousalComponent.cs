using Robust.Shared.GameStates;

namespace Content.Shared._LuaM.RpPanel;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RpArousalComponent : Component
{
    public const float Max = 100f;
    public const float Warm = 30f;
    public const float Edge = 60f;
    public const float DecayPerSecond = 0.25f;

    [DataField, AutoNetworkedField]
    public float Value;

    [DataField, AutoNetworkedField]
    public TimeSpan Updated;

    [DataField, AutoNetworkedField]
    public TimeSpan RestUntil;

    public float GetValue(TimeSpan now)
    {
        return Math.Max(0f, Value - DecayPerSecond * (float) (now - Updated).TotalSeconds);
    }

    public static RpErpLevel GetLevel(float value)
    {
        return value switch
        {
            >= Edge => RpErpLevel.High,
            >= Warm => RpErpLevel.Mid,
            _ => RpErpLevel.Low,
        };
    }
}
