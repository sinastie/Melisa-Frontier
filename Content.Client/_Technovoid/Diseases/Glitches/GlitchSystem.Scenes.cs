using System.Numerics;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Chat;
using Content.Shared.Doors.Components;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Robust.Client.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed partial class GlitchSystem
{
    [Dependency] private SharedChatSystem _chat = default!;

    private const int GreetLines = 8;
    private const int GossipLines = 24;
    private const int EmoteLines = 10;
    private const int FrayLines = 6;
    private const float DoorRange = 13f;
    private const float TalkRange = 8f;

    private readonly HashSet<Entity<DoorComponent>> _doors = new();

    private Glitch? Passerby(EntityUid player, EntityUid grid)
    {
        if (Pass(player) is not { } pass)
            return null;

        var body = Raise(Someone(), grid, GlitchGround.Middle(pass.From));
        body.Route = _ground.Route(pass.From, pass.Stop);
        body.Speed = _random.Prob(0.3f) ? 4.5f : 2.5f;
        var stops = _random.Prob(0.35f);
        var line = stops && _random.Prob(0.4f) ? Line("greet", GreetLines) : null;
        return new StrollGlitch(this, player, body, _ground.Route(pass.Stop, pass.To), stops ? _random.NextFloat(1.5f, 4f) : 0f, line);
    }

    private Glitch? Beast(EntityUid player, EntityUid grid, List<GlitchBeast> beasts, bool blatant)
    {
        var pass = Pass(player);
        if (pass == null && blatant)
        {
            var (shown, _) = Look(player, NearestSpot, SurveyRadius);
            if (shown.Count > 2)
                pass = (_random.PickAndTake(shown), _random.PickAndTake(shown), _random.Pick(shown));
        }

        if (pass is not { } way)
            return null;

        var beast = _random.Pick(beasts);
        var body = Raise(beast.Look, grid, GlitchGround.Middle(way.From));
        body.Route = _ground.Route(way.From, way.Stop);
        body.Speed = beast.Speed;
        return new StrollGlitch(this, player, body, _ground.Route(way.Stop, way.To), blatant ? _random.NextFloat(3f, 7f) : 0f, cry: beast.Cry);
    }

    private Glitch? Litter(EntityUid player, EntityUid grid)
    {
        var (_, hidden) = Look(player, NearestSpot, SurveyRadius);
        if (hidden.Count == 0)
            return null;

        var spot = GlitchGround.Middle(_random.Pick(hidden)) + _random.NextVector2(0.25f);
        return new LitterGlitch(this, player, Raise(_random.Pick(Tuning.Litter), grid, spot));
    }

    private Glitch? Guest(EntityUid player, EntityUid grid)
    {
        return PickShown(player, 5f, 8f) is { } cell
            ? new GuestGlitch(this, player, Raise(Someone(), grid, GlitchGround.Middle(cell)))
            : null;
    }

    private Glitch? Double(EntityUid player, EntityUid grid)
    {
        var (shown, hidden) = Look(player, 4f, 8f);
        if (shown.Count == 0)
            return null;

        var stop = _random.Pick(shown);
        var from = hidden.Count > 0 ? _random.Pick(hidden) : stop;
        var body = RaiseSelf(player, grid, GlitchGround.Middle(from));
        body.Route = _ground.Route(from, stop);
        return new DoubleGlitch(this, player, body);
    }

    private Glitch? Fray(EntityUid player, EntityUid grid)
    {
        var (shown, hidden) = Look(player, NearestSpot, 9f);
        if (shown.Count == 0 || hidden.Count < 2)
            return null;

        var ring = _random.Pick(shown);
        foreach (var way in GlitchGround.Steps)
        {
            if (!_ground.Cells.Contains(ring + way))
                continue;

            var first = Someone();
            var second = Someone();
            for (var i = 0; i < 5 && second == first; i++)
                second = i < 3 ? Someone() : Stranger();

            if (second == first)
                return null;

            return new FrayGlitch(this, player, Fighter(first, ring), Fighter(second, ring + way), Line("fray", FrayLines));
        }

        return null;

        GlitchBody Fighter(GlitchFace face, Vector2i to)
        {
            var from = _random.Pick(hidden);
            var body = Raise(face, grid, GlitchGround.Middle(from));
            body.Route = _ground.Route(from, to);
            body.Speed = 4f;
            return body;
        }
    }

    private Glitch? Noise(EntityUid player, EntityUid grid)
    {
        var roll = _random.NextFloat();
        if (roll < 0.35f && Door(player) is { } door)
            return door;

        if (roll < 0.65f && Steps(player, grid) is { } steps)
            return steps;

        return new EchoGlitch(this, player, grid, Here(player, grid) + _random.NextVector2(5f, 10f), _random.Pick(Tuning.Noises), 0f);
    }

    private Glitch? Door(EntityUid player)
    {
        _doors.Clear();
        _lookup.GetEntitiesInRange(Transform(player).Coordinates, DoorRange, _doors);
        foreach (var door in _doors)
        {
            if (door.Comp.State != DoorState.Closed
                || door.Comp.OpenSound is not { } open
                || Transform(door).GridUid is not { } grid
                || IsSeen(grid, Here(door, grid)))
            {
                continue;
            }

            var spot = Here(door, grid);
            PlayAt(player, open, grid, spot);
            return new EchoGlitch(this, player, grid, spot, door.Comp.CloseSound ?? open, _random.NextFloat(1.5f, 4f));
        }

        return null;
    }

    private Glitch? Steps(EntityUid player, EntityUid grid)
    {
        var (_, hidden) = Look(player, NearestSpot, SurveyRadius);
        if (hidden.Count == 0)
            return null;

        var from = _random.Pick(hidden);
        var body = new GlitchBody(null, grid, GlitchGround.Middle(from), string.Empty)
        {
            Route = _ground.Route(from, GlitchGround.Cell(Here(player, grid))),
            Speed = _random.Prob(0.3f) ? 4.5f : 2.5f,
            Loud = true,
        };
        return new StepsGlitch(this, player, body);
    }

    private bool Gossip(EntityUid player)
    {
        _people.Clear();
        _lookup.GetEntitiesInRange(Transform(player).Coordinates, TalkRange, _people);
        var near = new List<EntityUid>();
        foreach (var person in _people)
        {
            if (person.Owner != player
                && TryComp<SpriteComponent>(person, out var sprite)
                && IsPresentable((person, sprite))
                && Transform(person).GridUid is { } grid
                && IsSeen(grid, Here(person, grid)))
            {
                near.Add(person);
            }
        }

        if (near.Count == 0)
            return false;

        var speaker = _random.Pick(near);
        var name = Identity.Name(speaker, EntityManager);
        if (_random.Prob(0.3f))
            Emote(speaker, name, Line("emote", EmoteLines));
        else
            Say(speaker, name, Loc.GetString($"technovoid-glitch-gossip-{_random.Next(1, GossipLines + 1)}", ("name", FirstName(player))));

        return true;
    }

    public void Say(GlitchBody body, string line)
    {
        if (body.Uid is { } uid)
            Say(uid, body.Label, line);
    }

    private void Say(EntityUid speaker, string name, string text)
    {
        var verb = _chat.GetSpeechVerb(speaker, text);
        var wrapped = Loc.GetString(verb.Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message",
            ("color", Color.White),
            ("entityName", FormattedMessage.EscapeText(name)),
            ("verb", Loc.GetString(_random.Pick(verb.SpeechVerbStrings))),
            ("fontType", verb.FontId),
            ("fontSize", verb.FontSize),
            ("message", FormattedMessage.EscapeText(text)));
        Send(ChatChannel.Local, speaker, text, wrapped);
    }

    private void Emote(EntityUid speaker, string name, string text)
    {
        var wrapped = Loc.GetString("chat-manager-entity-me-wrap-message",
            ("entityName", FormattedMessage.EscapeText(name)),
            ("entity", speaker),
            ("message", text));
        Send(ChatChannel.Emotes, speaker, text, wrapped);
    }

    private void Send(ChatChannel channel, EntityUid speaker, string text, string wrapped)
    {
        _ui.GetUIController<ChatUIController>().ProcessChatMessage(new ChatMessage(channel, text, wrapped, GetNetEntity(speaker), null));
    }

    private string Line(string kind, int count)
    {
        return Loc.GetString($"technovoid-glitch-{kind}-{_random.Next(1, count + 1)}");
    }

    private string FirstName(EntityUid player)
    {
        return Name(player).Split(' ')[0];
    }
}
