using Content.Server.Chat.Systems;
using Content.Server.Speech.EntitySystems;
using Content.Server.Speech.Muting;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    private const int ErpMinAge = 18;

    private static readonly ProtoId<EmotePrototype> MoanEmote = "LuaMMoan";

    private static readonly SoundSpecifier FemaleMoan =
        new SoundCollectionSpecifier("LuaMMoanFemale", AudioParams.Default.WithVariation(0.05f));

    private static readonly SoundSpecifier MaleMoan =
        new SoundCollectionSpecifier("LuaMMoanMale", AudioParams.Default.WithVariation(0.05f));

    private void InitializeErp()
    {
        SubscribeLocalEvent<RpPanelOwnerComponent, EmoteEvent>(OnEmote,
            before: new[] { typeof(VocalSystem) },
            after: new[] { typeof(MutingSystem), typeof(MumbleAccentSystem) });
    }

    private void OnEmote(Entity<RpPanelOwnerComponent> entity, ref EmoteEvent args)
    {
        if (args.Handled || args.Emote.ID != MoanEmote)
            return;

        args.Handled = true;
        _audio.PlayPvs(GetMoanSound(entity.Owner), entity.Owner);
    }

    private void Moan(EntityUid uid, string lines, Filter? privateFilter)
    {
        if (!_actionBlocker.CanEmote(uid))
            return;

        var feel = GetErpFeel(uid);
        SendEmote(uid, PickLine($"{lines}-{Slug(feel.Level)}-{Slug(feel.Mood)}", uid), privateFilter);

        if (privateFilter == null)
            _chat.TryEmoteWithoutChat(uid, MoanEmote);
        else
            PlaySound(uid, GetMoanSound(uid), privateFilter);
    }

    private SoundSpecifier GetMoanSound(EntityUid uid)
    {
        return IsFemale(uid) ? FemaleMoan : MaleMoan;
    }

    private bool IsFemale(EntityUid uid)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) && humanoid.Sex == Sex.Female;
    }

    private bool TargetAllowsErp(EntityUid user, EntityUid target)
    {
        return IsAdult(user) && IsAdult(target) && IsErpEnabled(target);
    }

    private bool CanErp(EntityUid user, EntityUid target)
    {
        return IsErpEnabled(user) && TargetAllowsErp(user, target);
    }

    private bool IsAdult(EntityUid uid)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) && humanoid.Age >= ErpMinAge;
    }

    private bool IsErpEnabled(EntityUid uid)
    {
        return TryComp<ActorComponent>(uid, out var actor)
               && _netCfg.GetClientCVar(actor.PlayerSession.Channel, LuaMCVars.RpErpEnabled);
    }
}
