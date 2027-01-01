using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Input;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Random;
using WorldEye = Robust.Shared.Graphics.Eye;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class PlaceGlitch : Glitch
{
    private const float BlinkTime = 0.2f;
    private const float WalkSpeed = 2.5f;
    private const float RunSpeed = 4.5f;
    private const float Startle = 2.8f;
    private const float Stray = 1.3f;
    private const float LineRange = 6f;

    private sealed class Dweller(GlitchBody body, bool stares, float rest)
    {
        public readonly GlitchBody Body = body;
        public readonly bool Stares = stares;
        public float Rest = rest;
    }

    private readonly TechnovoidGlitchPlacePrototype _place;
    private readonly List<Dweller> _dwellers = new();
    private readonly float _last;
    private readonly EntityUid _grid;
    private Vector2 _spot;
    private bool _arrived;
    private GlitchStage? _stage;
    private WorldEye? _eye;
    private GlitchBody? _self;
    private EntityUid? _hum;
    private float _cry;
    private float _closing;
    private bool _spoken;

    public PlaceGlitch(GlitchSystem host, EntityUid player, EntityUid grid, TechnovoidGlitchPlacePrototype place) : base(host, player)
    {
        _place = place;
        _grid = grid;
        _last = host.Random.NextFloat(16f, 26f);
        _cry = place.CryEvery * host.Random.NextFloat(0.3f, 0.8f);
        host.Blink();
    }

    public override void Stop()
    {
        Host.Silence(_hum);
        Host.Return();
        _stage?.Close();
        _stage = null;
        base.Stop();
    }

    protected override bool Run(float frameTime)
    {
        if (Host.IsHit() || _arrived && Host.IsMoved(Player, _grid, _spot, Stray))
            return false;

        if (Age < BlinkTime)
            return true;

        if (!_arrived)
            Arrive();

        if (_stage is not { } stage || _eye is not { } eye || _self is not { } self)
            return false;

        if (Age > _last)
        {
            if (_closing == 0f)
                Host.Blink();

            _closing += frameTime;
            return _closing < BlinkTime;
        }

        self.Speed = Host.IsHeld(EngineKeyFunctions.Walk) ? WalkSpeed : RunSpeed;
        var way = Host.Heading();
        if (way != Vector2.Zero)
        {
            var next = stage.Ground.Slide(self.Spot, way * self.Speed * frameTime);
            if (next == self.Spot)
                Host.Face(self, self.Spot + way);
            else
                Host.Move(Player, self, next - self.Spot);
        }

        eye.Position = new MapCoordinates(self.Spot, stage.Map);
        stage.Flicker(Age);
        foreach (var dweller in _dwellers)
            Dwell(stage, self, dweller, frameTime);

        Cry(stage, self, frameTime);
        return true;
    }

    private void Arrive()
    {
        _arrived = true;
        _spot = Host.Here(Player, _grid);
        var stage = Host.Build(_place);
        _stage = stage;
        _eye = Host.Leave(Player, new MapCoordinates(GlitchGround.Middle(stage.Start), stage.Map));
        if (_eye == null)
            return;

        _self = Keep(Host.RaiseSelf(Player, stage.Grid, GlitchGround.Middle(stage.Start)));
        _hum = Host.Hum(_place.Hum);
        var spots = new List<Vector2i>(stage.Haunts);
        for (var i = 0; i < _place.People && spots.Count > 0; i++)
        {
            var spot = GlitchGround.Middle(Host.Random.PickAndTake(spots));
            _dwellers.Add(new Dweller(Keep(Host.RaiseSomeone(stage.Grid, spot)), i % 2 == 0, Host.Random.NextFloat(2f, 7f)));
        }
    }

    private void Dwell(GlitchStage stage, GlitchBody self, Dweller dweller, float frameTime)
    {
        var body = dweller.Body;
        if (Host.Walk(Player, body, frameTime))
            return;

        var distance = Vector2.Distance(body.Spot, self.Spot);
        if (dweller.Stares)
            Host.Face(body, self.Spot);

        if (!_spoken && distance < LineRange && Host.IsSeen(body))
        {
            _spoken = true;
            dweller.Rest = MathF.Max(dweller.Rest, 2.5f);
            Host.Face(body, self.Spot);
            Host.SayPlace(body);
            return;
        }

        dweller.Rest -= frameTime;
        if (dweller.Rest > 0f && distance > Startle)
            return;

        dweller.Rest = Host.Random.NextFloat(3f, 9f);
        body.Speed = distance < Startle ? RunSpeed : WalkSpeed;
        if (stage.Haunts.Count > 0)
            body.Route = stage.Ground.Route(GlitchGround.Cell(body.Spot), Host.Random.Pick(stage.Haunts));
    }

    private void Cry(GlitchStage stage, GlitchBody self, float frameTime)
    {
        _cry -= frameTime;
        if (_cry > 0f || _place.Cry is not { } cry)
            return;

        _cry = _place.CryEvery * Host.Random.NextFloat(0.6f, 1.5f);
        Host.PlayAt(Player, cry, stage.Grid, self.Spot + Host.Random.NextVector2(5f, 9f));
    }
}
