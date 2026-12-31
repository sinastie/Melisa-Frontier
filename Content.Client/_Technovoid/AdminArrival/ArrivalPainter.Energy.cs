namespace Content.Client._Technovoid.AdminArrival;

public sealed partial class ArrivalPainter
{
    private readonly ArrivalPath _riftLeft = new();
    private readonly ArrivalPath _riftRight = new();

    private void Storm(float t, int seed)
    {
        const float hit = 0.55f;
        var flash = t < hit ? 0f : MathF.Pow(1f - Ramp(t, hit, hit + 0.35f), 2f);
        if (!_brush.Front)
        {
            _brush.Mix();
            _brush.Glow(0f, Ground, 0.95f, 0.5f, Scorch, 0.8f * Bump(t, hit, hit + 0.05f, 1.3f, 2.1f));
            _brush.Add();
            var charge = Ramp(t, 0f, hit);
            var radius = 1.25f * (1f - charge) + 0.12f;
            if (t < hit)
                _brush.Ring(0f, Ground, radius, radius * 0.5f, 0.04f, Ice, 0.75f * charge);

            var wave = Ramp(t, hit, hit + 0.5f);
            if (wave > 0f)
            {
                var spread = EaseOut(wave);
                _brush.Ring(0f, Ground, 0.3f + 2.6f * spread, 0.15f + 1.3f * spread, 0.14f * (1f - wave) + 0.02f, Ice, 0.9f * (1f - wave));
            }

            _brush.Glow(0f, Ground, 2.8f, 1.5f, Blue, 0.6f * flash + 0.25f * Bump(t, hit, hit + 0.1f, 1.1f, 1.8f));
            return;
        }

        _brush.Add();
        for (var p = 0; p < 2; p++)
        {
            var at = 0.15f + p * 0.2f;
            if (t > at && t < at + 0.07f)
                Bolt(seed + p, (Hash(seed, p) - 0.5f) * 3f, (Hash(seed, p + 5) - 0.5f) * 1.1f, Ground, 0.035f, 0.7f);
        }

        if (t > hit - 0.04f && t < hit + 0.3f)
        {
            var frame = MathF.Floor(t / 0.045f) * 7f + seed;
            var alpha = 1f - Ramp(t, hit + 0.06f, hit + 0.3f);
            Bolt(frame, 0.5f, 0f, Ground, 0.12f, alpha);
            Bolt(frame + 3f, -1.1f, 0.12f, Ground, 0.055f, alpha * 0.8f);
            Bolt(frame + 5f, 1.7f, -0.15f, Ground, 0.04f, alpha * 0.6f);
        }

        _brush.Glow(0f, 0f, 2.1f, 2.4f, Ice, 0.75f * flash);
        _brush.Glow(0f, -0.1f, 0.8f, 1f, White, flash);

        if (t > hit && t < 1.6f)
        {
            for (var k = 0; k < 6; k++)
            {
                var frame = MathF.Floor(t / 0.07f) * 11f + k * 31 + seed;
                if (Hash(frame, 1) < 0.35f + 0.4f * Ramp(t, hit, 1.6f))
                    continue;

                var angle = Hash(frame, 2) * MathF.Tau;
                var radius = 0.2f + 0.5f * Hash(frame, 3);
                var x = MathF.Cos(angle) * radius;
                var y = Ground + 0.12f + MathF.Sin(angle) * radius * 0.6f + 0.45f * Hash(frame, 4);
                _path.Start(x, y);
                for (var j = 0; j < 4; j++)
                {
                    x += (Hash(frame, j + 5) - 0.5f) * 0.42f;
                    y += (Hash(frame, j + 15) - 0.5f) * 0.34f;
                    _path.Add(x, y);
                }

                Strand(_path, 0.025f, false, Blue, Ice, 0.95f);
            }
        }

        for (var i = 0; i < 26; i++)
        {
            var span = 0.45f + 0.6f * Hash(seed, i);
            var u = (t - hit) / span;
            if (u <= 0f || u >= 1f)
                continue;

            var angle = MathF.PI * Hash(seed, i + 60);
            var speed = (1.1f + 2f * Hash(seed, i + 90)) * u * span;
            _brush.Box(
                MathF.Cos(angle) * speed * 1.6f,
                Ground + 0.1f + MathF.Sin(angle) * speed * 1.5f - 1.7f * u * u,
                0.055f,
                0.055f,
                0f,
                i % 3 == 0 ? White : Ice,
                1f - u * u);
        }
    }

    private void Rift(float t, int seed)
    {
        const int steps = 12;
        if (!_brush.Front)
        {
            var open = EaseOut(Ramp(t, 0.2f, 0.65f)) * (1f - EaseIn(Ramp(t, 1.2f, 1.55f)));
            _riftLeft.Count = 0;
            _riftRight.Count = 0;
            for (var i = 0; i <= steps; i++)
            {
                var u = (float) i / steps;
                var y = -0.5f + 1.95f * u;
                var edge = open * 0.46f * MathF.Pow(MathF.Max(0f, MathF.Sin(MathF.PI * u)), 0.7f);
                var wave = 0.03f * MathF.Sin(t * 21f + i * 2.3f) * open;
                _riftLeft.Add(-edge * (0.7f + 0.55f * Hash(seed, i)) - wave, y);
                _riftRight.Add(edge * (0.7f + 0.55f * Hash(seed, i + 20)) + wave, y);
            }

            _brush.Add();
            _brush.Glow(0f, 0.45f, 1.5f, 1.9f, Teal, 0.5f * open);
            _brush.Glow(0f, Ground, 1.3f, 0.45f, Mint, 0.55f * open);
            if (open <= 0.01f)
                return;

            _brush.Mix();
            for (var i = 0; i < steps; i++)
            {
                _brush.Patch(
                    _riftLeft.Points[i],
                    _riftRight.Points[i],
                    _riftRight.Points[i + 1],
                    _riftLeft.Points[i + 1],
                    new Color(2, 6, 9),
                    1f);
            }

            _brush.Add();
            for (var i = 0; i < 22; i++)
            {
                var y = -0.3f + 1.55f * Hash(seed, i + 100);
                var x = (Hash(seed, i + 130) - 0.5f) * 0.5f * open * MathF.Sin(MathF.PI * (y + 0.5f) / 1.95f);
                var size = 0.02f + 0.03f * Hash(seed, i + 160);
                _brush.Box(x, y, size, size, 0f, i % 4 == 0 ? White : Teal, 0.35f + 0.65f * MathF.Abs(MathF.Sin(t * 6f + i)));
            }

            _brush.Glow(0f, 0.45f, 0.3f * open, 0.85f, Mint, 0.4f);
            RiftEdge(_riftLeft);
            RiftEdge(_riftRight);
            return;
        }

        _brush.Add();
        var grow = EaseOut(Ramp(t, 0f, 0.4f));
        var fade = 1f - Ramp(t, 0.55f, 1.15f);
        for (var k = 0; k < 9; k++)
        {
            var angle = k / 9f * MathF.Tau + Hash(seed, k) * 0.5f;
            var length = (0.6f + 0.95f * Hash(seed, k + 7)) * grow;
            _path.Start(0f, 0.45f);
            for (var j = 1; j <= 5; j++)
            {
                var reach = j / 5f * length;
                _path.Add(
                    MathF.Cos(angle) * reach + (Hash(seed, k * 8 + j) - 0.5f) * 0.2f,
                    0.45f + MathF.Sin(angle) * reach + (Hash(seed, k * 8 + j + 99) - 0.5f) * 0.2f);
            }

            _brush.Ribbon(_path, 0.14f, 0f, 0f, Mint, 0.22f * fade);
            _brush.Ribbon(_path, 0.03f, 0f, 0f, White, 0.9f * fade);
        }

        for (var i = 0; i < 30; i++)
        {
            var delay = 0.95f * Hash(seed, i + 200);
            var u = Ramp(t, delay, delay + 0.6f);
            if (u <= 0f || u >= 1f)
                continue;

            var angle = Hash(seed, i + 230) * MathF.Tau + u * 2.4f;
            var radius = 2f * (1f - EaseIn(u)) * (0.6f + 0.4f * Hash(seed, i + 260));
            var size = 0.05f + 0.08f * Hash(seed, i + 290);
            _brush.Gem(
                MathF.Cos(angle) * radius,
                0.45f + MathF.Sin(angle) * radius * 0.8f,
                size,
                size * 1.7f,
                angle * 3f + u * 6f,
                i % 3 == 0 ? Cream : Teal,
                MathF.Sin(MathF.PI * u));
        }

        _brush.Glow(0f, 0f, 0.75f, 0.95f, Mint, 0.6f * Bump(t, 0.7f, 0.8f, 0.85f, 1.25f));
        var close = Ramp(t, 1.5f, 1.85f);
        if (close <= 0f || close >= 1f)
            return;

        var rest = 1f - close;
        var burst = 0.1f + 1.5f * EaseOut(close);
        _brush.Line(0f, 0.45f - rest, 0f, 0.45f + rest, 0.09f * rest, 0.09f * rest, White, 1f);
        _brush.Glow(0f, 0.45f, 0.5f + 1.2f * close, 0.5f + 1.2f * close, Mint, 0.7f * rest);
        _brush.Ring(0f, 0.45f, burst, burst, 0.05f * rest + 0.01f, Teal, rest);
    }

    private void RiftEdge(ArrivalPath edge)
    {
        _brush.Ribbon(edge, 0.05f, 0.05f, 0f, Pink, 0.5f, 0.05f);
        _brush.Ribbon(edge, 0f, 0f, 0.34f, Mint, 0.12f);
        _brush.Ribbon(edge, 0f, 0f, 0.18f, Mint, 0.25f);
        _brush.Ribbon(edge, 0.05f, 0.05f, 0f, new Color(200, 255, 246), 0.95f);
    }

    private void Hologram(float t, int seed)
    {
        var visible = Bump(t, 0f, 0.2f, 1.45f, 2f);
        var scan = Ramp(t, 0.35f, 1.25f);
        var level = -0.5f + 1.08f * scan;
        _brush.Add();
        if (!_brush.Front)
        {
            _brush.Glow(0f, Ground, 1f, 0.5f, Teal, 0.5f * visible);
            _brush.Ring(0f, Ground, 0.68f, 0.34f, 0.035f, Teal, 0.95f * visible);
            _brush.Ring(0f, Ground, 0.52f, 0.26f, 0.015f, Teal, 0.7f * visible);
            for (var i = 0; i < 16; i++)
            {
                var angle = i / 16f * MathF.Tau + t * 1.6f;
                var cos = MathF.Cos(angle);
                var sin = MathF.Sin(angle);
                var major = i % 4 == 0;
                _brush.Line(
                    cos * 0.74f,
                    Ground + sin * 0.37f,
                    cos * (major ? 0.92f : 0.8f),
                    Ground + sin * (major ? 0.46f : 0.4f),
                    0.03f,
                    0.03f,
                    Teal,
                    0.9f * visible);
            }

            _brush.Beam(0f, Ground, 1.1f, 1.5f, 1.7f, Teal, 0.38f * visible, 0f);
            return;
        }

        for (var i = 0; i < 22; i++)
        {
            var y = -0.5f + i * 0.05f;
            if (y < level && t < 1.6f)
                _brush.Box(0f, y, 0.86f, 0.014f, 0f, Teal, 0.3f * visible * (0.6f + 0.4f * Hash(MathF.Floor(t / 0.05f), i)));
        }

        if (scan > 0f && scan < 1f)
        {
            _brush.Glow(0f, level, 0.85f, 0.2f, Mint, 0.8f);
            _brush.Line(-0.56f, level, 0.56f, level, 0.035f, 0.035f, White, 0.95f);
        }

        for (var i = 0; i < 46; i++)
        {
            var height = Hash(seed, i + 30);
            var end = 0.35f + 0.9f * height;
            var u = Ramp(t, end - 0.4f, end);
            if (u <= 0f || u >= 1f)
                continue;

            var size = 0.035f + 0.035f * Hash(seed, i + 80);
            _brush.Box(
                (Hash(seed, i) - 0.5f) * 0.72f,
                -0.5f + 1.08f * height + 0.95f * (1f - EaseOut(u)),
                size,
                size,
                0f,
                i % 4 == 0 ? White : Teal,
                u);
        }

        var frame = 1f + 0.5f * (1f - EaseOut(Ramp(t, 0f, 0.35f)));
        var corners = visible * (1f - Ramp(t, 1.3f, 1.6f));
        for (var side = -1; side <= 1; side += 2)
        {
            for (var up = -1; up <= 1; up += 2)
            {
                var x = side * 0.6f * frame;
                var y = 0.06f + up * 0.64f * frame;
                _brush.Line(x, y, x - side * 0.17f, y, 0.035f, 0.035f, Cream, corners);
                _brush.Line(x, y, x, y - up * 0.17f, 0.035f, 0.035f, Cream, corners);
            }
        }

        var glitch = MathF.Floor(t / 0.06f);
        if (t < 1.35f && Hash(glitch, seed) > 0.6f)
        {
            _brush.Box(
                (Hash(glitch, 3) - 0.5f) * 0.25f,
                -0.4f + 0.95f * Hash(glitch, 4),
                0.95f,
                0.05f,
                0f,
                Hash(glitch, 5) > 0.5f ? Pink : Teal,
                0.5f);
        }

        _brush.Glow(0f, 0f, 1.1f, 1.2f, Teal, 0.7f * Bump(t, 1.2f, 1.27f, 1.3f, 1.6f));
    }
}
