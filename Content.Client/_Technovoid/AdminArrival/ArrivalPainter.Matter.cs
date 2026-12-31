namespace Content.Client._Technovoid.AdminArrival;

public sealed partial class ArrivalPainter
{
    private const float PodHit = 1f;
    private const float PodOpen = 1.4f;

    private void Pod(float t, int seed)
    {
        var fall = EaseIn(Ramp(t, 0.15f, PodHit));
        var y = Mix(12f, 0.28f, fall);
        var fade = 1f - Ramp(t, 2.5f, 3.1f);
        if (!_brush.Front)
        {
            _brush.Mix();
            _brush.Glow(0f, Ground, 0.4f + 0.6f * fall, 0.2f + 0.3f * fall, Color.Black, 0.75f * fall * fade);
            _brush.Add();
            if (t < PodHit)
            {
                var size = 1.05f + 0.12f * MathF.Sin(t * 18f);
                var alpha = 0.85f * Ramp(t, 0f, 0.2f);
                _brush.Ring(0f, Ground, size, size * 0.5f, 0.045f, Amber, alpha);
                for (var i = 0; i < 4; i++)
                {
                    var angle = i * MathF.Tau / 4f + MathF.Tau / 8f;
                    var cos = MathF.Cos(angle) * size;
                    var sin = MathF.Sin(angle) * size;
                    _brush.Line(cos * 0.8f, Ground + sin * 0.4f, cos * 1.25f, Ground + sin * 0.62f, 0.05f, 0.05f, Amber, alpha);
                }
            }

            var wave = Ramp(t, PodHit, PodHit + 0.55f);
            if (wave > 0f)
            {
                var spread = EaseOut(wave);
                _brush.Ring(0f, Ground, 0.4f + 2.7f * spread, 0.2f + 1.35f * spread, 0.16f * (1f - wave) + 0.02f, Gold, 0.85f * (1f - wave));
            }

            PodDust(t, seed);
            _brush.Mix();
            if (t >= PodOpen)
                _brush.Picture(_podOpen, 0f, 0.28f, 1f, 1.5625f, fade);
            return;
        }

        if (t < PodOpen)
        {
            _brush.Mix();
            var rattle = t > PodHit ? 0.05f * MathF.Sin((t - PodHit) * 50f) * (1f - Ramp(t, PodHit, PodHit + 0.25f)) : 0f;
            _brush.Picture(_pod, 0f, y + rattle, 1f, 1.5625f, 1f);
        }

        _brush.Add();
        if (t < PodHit)
        {
            _brush.Glow(0f, y - 0.55f, 0.8f, 0.7f, Amber, 0.95f);
            _brush.Glow(0f, y - 0.65f, 0.42f, 0.36f, Gold, 1f);
            for (var i = 0; i < 16; i++)
            {
                var x = (Hash(seed, i + 3) - 0.5f) * 1.05f;
                var length = 0.8f + 1.9f * Hash(MathF.Floor(t / 0.04f), i);
                _brush.Line(x, y - 0.6f + MathF.Abs(x) * 0.5f, x * 0.8f, y + length, 0.13f, 0.01f, Flame[1 + i % 2], 0.6f);
            }
        }
        else
        {
            var flash = MathF.Pow(1f - Ramp(t, PodHit, PodHit + 0.3f), 2f);
            _brush.Glow(0f, -0.2f, 2.5f, 1.5f, new Color(255, 170, 80), 0.95f * flash);
            _brush.Glow(0f, -0.3f, 1.1f, 0.8f, White, 0.9f * flash);
        }

        PodDust(t, seed);
        for (var i = 0; i < 20; i++)
        {
            var span = 0.5f + 0.5f * Hash(seed, i + 120);
            var u = (t - PodHit) / span;
            if (u <= 0f || u >= 1f)
                continue;

            var angle = MathF.PI * Hash(seed, i + 150);
            var speed = (1.4f + 1.8f * Hash(seed, i + 180)) * u * span;
            var size = 0.05f + 0.05f * Hash(seed, i + 210);
            _brush.Box(
                MathF.Cos(angle) * speed * 1.5f,
                Ground + MathF.Sin(angle) * speed * 1.8f - 1.6f * u * u,
                size,
                size,
                u * 9f,
                i % 2 == 0 ? new Color(150, 142, 130) : new Color(70, 66, 62),
                1f - u * u * u);
        }

        for (var i = 0; i < 14; i++)
        {
            var u = Ramp(t, 1.35f + 0.02f * i, 2f + 0.03f * i);
            if (u <= 0f || u >= 1f)
                continue;

            var side = i % 2 == 0 ? -1f : 1f;
            _brush.Glow(
                side * (0.3f + 0.75f * EaseOut(u)),
                -0.25f + 0.6f * Hash(seed, i + 240) + 0.35f * u,
                0.14f + 0.26f * u,
                0.12f + 0.22f * u,
                new Color(214, 226, 232),
                0.55f * (1f - u));
        }
    }

    private void PodDust(float t, int seed)
    {
        _brush.Mix();
        for (var i = 0; i < 34; i++)
        {
            var angle = Hash(seed, i) * MathF.Tau;
            var u = Ramp(t, PodHit, PodHit + 0.7f + 0.7f * Hash(seed, i + 40));
            var sin = MathF.Sin(angle);
            if (u <= 0f || u >= 1f || sin < 0f != _brush.Front)
                continue;

            var radius = 0.35f + (1f + 1.1f * Hash(seed, i + 80)) * EaseOut(u);
            var size = 0.2f + 0.4f * u;
            _brush.Glow(MathF.Cos(angle) * radius, Ground + sin * radius * 0.45f + 0.2f * u, size, size * 0.8f, Dust, 0.75f * (1f - u));
        }
    }

    private void Phoenix(float t, int seed)
    {
        var heat = Bump(t, 0f, 0.55f, 1f, 1.75f);
        if (!_brush.Front)
        {
            _brush.Mix();
            _brush.Glow(0f, Ground, 1.05f, 0.55f, Scorch, 0.75f * Bump(t, 0.3f, 0.6f, 1.6f, 2.3f));
            _brush.Add();
            _brush.Glow(0f, Ground, 1.8f, 0.85f, Flame[2], 0.55f * heat);
            _brush.Glow(0f, 0.3f, 1.6f, 1.7f, Flame[2], 0.35f * heat);
            var circle = Mix(1.7f, 0.55f, EaseOut(Ramp(t, 0f, 0.6f)));
            var ring = 0.6f * Bump(t, 0f, 0.12f, 0.9f, 1.4f);
            for (var i = 0; i < 30; i++)
            {
                var angle = i / 30f * MathF.Tau + t * 2f;
                var length = 0.22f + 0.25f * Hash(MathF.Floor(t / 0.06f), i);
                _brush.Gem(
                    MathF.Cos(angle) * circle,
                    Ground + MathF.Sin(angle) * circle * 0.5f + length * 0.35f,
                    0.13f,
                    length * 1.3f,
                    0f,
                    Flame[1 + i % 2],
                    ring);
            }

            var wings = Bump(t, 0.6f, 0.95f, 1.2f, 1.75f);
            if (wings > 0f)
            {
                PhoenixWing(t, wings, -1f);
                PhoenixWing(t, wings, 1f);
            }
        }

        _brush.Add();
        for (var i = _brush.Front ? 1 : 0; i < 84; i += 2)
        {
            var hash = Hash(seed, i);
            var phase = t * (1f + 0.8f * hash) + Hash(seed, i + 90);
            phase -= MathF.Floor(phase);
            var x = MathF.Sin(hash * MathF.Tau + t * 4f + phase * 4f) * (1f - phase * 0.7f) * 0.5f * heat;
            var y = Ground + phase * (1.3f + 1.1f * Hash(seed, i + 180)) * (0.35f + 0.65f * heat);
            var size = (0.36f * (1f - phase) + 0.05f) * heat;
            var color = Flame[phase < 0.2f ? 0 : phase < 0.5f ? 1 : phase < 0.8f ? 2 : 3];
            _brush.Gem(x, y, size * 0.75f, size * 1.6f, 0.3f * MathF.Sin(t * 9f + i), color, (1f - phase) * (_brush.Front ? 0.42f : 0.6f));
        }

        if (!_brush.Front)
            return;

        _brush.Glow(0f, 0f, 1f, 1.2f, Flame[0], 0.75f * Bump(t, 0.62f, 0.75f, 0.8f, 1.15f));
        for (var i = 0; i < 34; i++)
        {
            var delay = 0.3f + 1.1f * Hash(seed, i + 300);
            var u = Ramp(t, delay, delay + 0.9f);
            if (u <= 0f || u >= 1f)
                continue;

            var size = 0.05f * (1f - u) + 0.015f;
            _brush.Box(
                (Hash(seed, i + 340) - 0.5f) * 1.5f + MathF.Sin(u * 7f + i) * 0.14f,
                Ground + u * (1.4f + 1.5f * Hash(seed, i + 380)),
                size,
                size,
                u * 5f,
                Flame[i % 3],
                1f - u);
        }
    }

    private void PhoenixWing(float t, float wings, float side)
    {
        for (var i = 0; i < 11; i++)
        {
            var u = i / 10f;
            var angle = Mix(-0.12f, 1.32f, u);
            var length = (0.8f + 0.85f * MathF.Sin(MathF.PI * (i + 3) / 14f)) * EaseOut(wings) * (1f + 0.04f * MathF.Sin(t * 22f + i));
            var x = side * 0.1f;
            var y = 0.1f + 0.02f * i;
            var tipX = x + side * MathF.Cos(angle) * length;
            var tipY = y + MathF.Sin(angle) * length - 0.12f * (1f - u);
            var midX = (x + tipX) / 2f;
            var midY = (y + tipY) / 2f + 0.14f;
            _brush.Line(x, y, midX, midY, 0.1f, 0.2f, Flame[2], 0.6f * wings);
            _brush.Line(midX, midY, tipX, tipY, 0.2f, 0.02f, Flame[2], 0.6f * wings);
            _brush.Line(x, y, midX, midY, 0.05f, 0.1f, Flame[1], 0.75f * wings);
            _brush.Line(midX, midY, tipX, tipY, 0.1f, 0.01f, Flame[1], 0.75f * wings);
            _brush.Line(x, y, midX, midY, 0.02f, 0.04f, Flame[0], 0.9f * wings);
            _brush.Line(midX, midY, tipX, tipY, 0.04f, 0.005f, Flame[0], 0.7f * wings);
            _brush.Glow(tipX, tipY, 0.14f, 0.14f, Flame[1], 0.5f * wings);
        }
    }

    private void Petals(float t, int seed)
    {
        const float peak = 1.05f;
        var gather = EaseOut(Ramp(t, 0f, peak));
        var fall = Ramp(t, peak, peak + 1.6f);
        _brush.Add();
        if (_brush.Front)
        {
            _brush.Glow(0f, 0f, 0.95f, 1.15f, Petal[0], 0.8f * Bump(t, 0.85f, 1.05f, 1.1f, 1.6f));
        }
        else
        {
            _brush.Glow(0f, 0f, 1.5f, 1.5f, Petal[1], 0.4f * Bump(t, 0.2f, 1f, 1.3f, 2.2f));
            _brush.Glow(0f, Ground, 1.4f, 0.6f, Petal[1], 0.45f * Bump(t, 0.1f, 0.8f, 1.4f, 2.4f));
            _brush.Ring(0f, Ground, Mix(1.7f, 0.7f, gather), Mix(0.85f, 0.35f, gather), 0.03f, Petal[0], 0.8f * Bump(t, 0f, 0.4f, 1.1f, 1.6f));
        }

        _brush.Mix();
        for (var i = 0; i < 120; i++)
        {
            var hash = Hash(seed, i);
            var angle = hash * MathF.Tau * 3f + t * (3.4f + 1.6f * Hash(seed, i + 130)) * (1f - 0.55f * fall);
            var depth = MathF.Sin(angle);
            if (depth < 0f != _brush.Front)
                continue;

            var radius = Mix(2f + 0.5f * Hash(seed, i + 260), 0.4f + 0.28f * Hash(seed, i + 390), gather)
                + EaseOut(fall) * (0.7f + Hash(seed, i + 520));
            var height = -0.45f + 1.35f * Hash(seed, i + 650);
            var x = MathF.Cos(angle) * radius;
            var y = Mix(height * gather + (1f - gather) * Ground, Ground + 0.04f, fall * fall) + depth * radius * 0.3f;
            var delay = 0.4f * Hash(seed, i + 780);
            var alpha = Ramp(t, delay, delay + 0.3f) * (1f - Ramp(t, 2.3f + 0.4f * hash, 2.7f + 0.4f * hash));
            var size = 0.1f + 0.05f * Hash(seed, i + 910);
            var width = size * (0.35f + 0.65f * MathF.Abs(MathF.Cos(t * 5f + i)));
            var turn = angle * 2f + t * 3f * hash;
            _brush.Gem(x, y, width, size * 1.45f, turn, Petal[2], alpha);
            _brush.Gem(x - 0.008f, y + 0.008f, width * 0.62f, size * 1.05f, turn, Petal[i % 2], alpha);
        }
    }
}
