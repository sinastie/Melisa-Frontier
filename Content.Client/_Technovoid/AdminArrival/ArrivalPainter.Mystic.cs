using System.Numerics;

namespace Content.Client._Technovoid.AdminArrival;

public sealed partial class ArrivalPainter
{
    private static readonly Vector2[] StarPoints =
    {
        new(0f, 0.4f), new(-0.13f, 0.31f), new(0.13f, 0.31f), new(0f, 0.2f),
        new(-0.26f, 0.12f), new(0.26f, 0.12f), new(-0.31f, -0.14f), new(0.31f, -0.14f),
        new(-0.13f, -0.1f), new(0.13f, -0.1f), new(-0.14f, -0.4f), new(0.14f, -0.4f),
    };

    private static readonly (int From, int To)[] StarEdges =
    {
        (0, 1), (0, 2), (1, 3), (2, 3), (3, 4), (3, 5), (4, 6),
        (5, 7), (4, 8), (5, 9), (8, 9), (8, 10), (9, 11),
    };

    private void Stars(float t, int seed)
    {
        const float peak = 1.05f;
        const float scale = 1.2f;
        var fade = 1f - Ramp(t, peak, peak + 0.45f);
        _brush.Add();
        if (!_brush.Front)
        {
            const int rays = 8;
            const float radius = 0.95f;
            var seal = Bump(t, 0.1f, 0.7f, 1.4f, 2.1f);
            _brush.Glow(0f, Ground, 1.3f, 0.6f, Gold, 0.35f * seal);
            _brush.Ring(0f, Ground, radius, radius * 0.5f, 0.03f, Gold, 0.9f * seal);
            _brush.Ring(0f, Ground, radius * 0.78f, radius * 0.39f, 0.014f, Teal, 0.8f * seal);
            for (var i = 0; i < rays; i++)
            {
                var angle = (float) i / rays * MathF.Tau + t * 0.5f;
                var next = (i + 3f) / rays * MathF.Tau + t * 0.5f;
                _brush.Line(
                    MathF.Cos(angle) * radius * 0.78f,
                    Ground + MathF.Sin(angle) * radius * 0.39f,
                    MathF.Cos(next) * radius * 0.78f,
                    Ground + MathF.Sin(next) * radius * 0.39f,
                    0.018f,
                    0.018f,
                    Gold,
                    0.6f * seal);
                _brush.Star(MathF.Cos(angle) * radius, Ground + MathF.Sin(angle) * radius * 0.5f, 0.07f, Gold, 0.9f * seal);
            }

            _brush.Beam(0f, Ground, 0.95f, 7f, 0.3f, Gold, 0.42f * Bump(t, 0.75f, 1.05f, 1.15f, 1.7f), 0f);
            return;
        }

        for (var i = 0; i < StarPoints.Length; i++)
        {
            var delay = 0.25f * Hash(seed, i);
            if (t <= delay)
                continue;

            var arrive = 0.5f + 0.28f * Hash(seed, i + 20);
            var head = EaseOut(Ramp(t, delay, arrive));
            var tail = EaseOut(Ramp(t - 0.07f, delay, arrive));
            var angle = 0.4f + 2.3f * Hash(seed, i + 40);
            var fromX = MathF.Cos(angle) * 3.4f;
            var fromY = 1f + MathF.Sin(angle) * 2.6f;
            var toX = StarPoints[i].X * scale;
            var toY = StarPoints[i].Y * scale + 0.03f;
            var x = Mix(fromX, toX, head);
            var y = Mix(fromY, toY, head);
            _brush.Line(Mix(fromX, toX, tail), Mix(fromY, toY, tail), x, y, 0.004f, 0.05f, Gold, 0.8f * fade);
            _brush.Star(x, y, 0.1f + 0.03f * MathF.Sin(t * 14f + i), i % 3 == 0 ? Teal : Gold, fade);
        }

        for (var i = 0; i < StarEdges.Length; i++)
        {
            var u = Ramp(t, 0.62f + 0.018f * i, 0.8f + 0.018f * i);
            if (u <= 0f)
                continue;

            var from = StarPoints[StarEdges[i].From] * scale;
            var to = Vector2.Lerp(from, StarPoints[StarEdges[i].To] * scale, u);
            _brush.Line(from.X, from.Y + 0.03f, to.X, to.Y + 0.03f, 0.022f, 0.022f, Cream, 0.85f * fade);
        }

        _brush.Glow(0f, 0f, 1.1f, 1.3f, Gold, 0.85f * Bump(t, 0.92f, peak, peak + 0.05f, peak + 0.5f));
        _brush.Glow(0f, 0f, 0.5f, 0.7f, White, 0.9f * Bump(t, 0.95f, peak, peak + 0.03f, peak + 0.3f));
        for (var i = 0; i < 30; i++)
        {
            var delay = peak + 0.55f * Hash(seed, i + 60);
            var u = Ramp(t, delay, delay + 0.95f);
            if (u <= 0f || u >= 1f)
                continue;

            var angle = Hash(seed, i + 90) * MathF.Tau;
            var radius = 0.25f + 0.9f * Hash(seed, i + 120) * EaseOut(u);
            _brush.Star(
                MathF.Cos(angle) * radius,
                MathF.Sin(angle) * radius * 0.75f + 0.5f * u,
                0.035f + 0.05f * Hash(seed, i + 150),
                i % 4 == 0 ? Teal : Gold,
                MathF.Sin(MathF.PI * u) * (0.6f + 0.4f * MathF.Sin(t * 16f + i)));
        }
    }

    private void Shadow(float t, int seed)
    {
        var gather = EaseOut(Ramp(t, 0f, 0.75f));
        var leave = Ramp(t, 1.05f, 2.3f);
        if (!_brush.Front)
        {
            var pool = Bump(t, 0f, 0.35f, 1.3f, 2.2f);
            _brush.Add();
            _brush.Glow(0f, Ground, 1.7f, 0.8f, Violet, 0.4f * pool);
            _brush.Mix();
            _brush.Glow(0f, Ground, 1.45f * pool, 0.72f * pool, Smoke[0], 1f);
            _brush.Disc(0f, Ground, 0.75f * pool, 0.36f * pool, Smoke[0], 0.8f * pool);
        }

        var reach = Bump(t, 0.05f, 0.55f, 1.05f, 1.7f);
        for (var k = 0; k < 10; k++)
        {
            const int steps = 12;
            var angle = k / 10f * MathF.Tau + 0.3f * Hash(seed, k);
            var cos = MathF.Cos(angle);
            var sin = MathF.Sin(angle);
            if (sin < 0f != _brush.Front)
                continue;

            var x = cos * 0.62f;
            var y = Ground + sin * 0.32f;
            var step = (1f + 0.7f * Hash(seed, k + 12)) * reach / steps;
            _path.Start(x, y);
            for (var j = 0; j < steps; j++)
            {
                var u = (float) j / steps;
                var turn = MathF.PI / 2f - cos * 0.5f * u + 0.85f * MathF.Sin(t * 5f + k * 1.7f + j * 0.45f) * u;
                x += MathF.Cos(turn) * step;
                y += MathF.Sin(turn) * step;
                _path.Add(x, y);
            }

            _brush.Add();
            _brush.Ribbon(_path, 0.22f, 0.05f, 0f, Violet, 0.4f * reach);
            _brush.Mix();
            _brush.Ribbon(_path, 0.13f, 0f, 0f, Smoke[1], reach);
        }

        _brush.Mix();
        for (var i = 0; i < 78; i++)
        {
            var angle = Hash(seed, i + 30) * MathF.Tau + t * 0.9f;
            var depth = MathF.Sin(angle);
            if (depth < 0f != _brush.Front)
                continue;

            var radius = Mix(1.9f, 0.1f + 0.3f * Hash(seed, i + 210), gather) + 1.35f * EaseOut(leave);
            var y = Mix(Ground, -0.45f + 1.05f * Hash(seed, i + 120), gather) + depth * radius * 0.32f + 0.4f * leave;
            var size = 0.18f + 0.24f * Hash(seed, i + 300) + 0.2f * leave;
            _brush.Glow(MathF.Cos(angle) * radius, y, size, size, Smoke[i % 2], Ramp(t, 0f, 0.25f) * (1f - leave) * 0.85f);
        }

        if (!_brush.Front)
            return;

        _brush.Add();
        var eyes = Bump(t, 0.38f, 0.5f, 0.95f, 1.12f) * (t > 0.66f && t < 0.72f ? 0.1f : 1f);
        for (var side = -1; side <= 1; side += 2)
        {
            _brush.Glow(side * 0.095f, 0.2f, 0.2f, 0.14f, Violet, 0.9f * eyes);
            _brush.Gem(side * 0.095f, 0.2f, 0.13f, 0.055f * eyes, side * 0.25f, new Color(238, 222, 255), eyes);
        }

        var wave = Ramp(t, 0.95f, 1.45f);
        if (wave > 0f && wave < 1f)
        {
            var spread = 0.2f + 1.5f * EaseOut(wave);
            _brush.Ring(0f, 0f, spread, spread, 0.06f * (1f - wave) + 0.008f, Violet, 0.8f * (1f - wave));
        }

        for (var i = 0; i < 18; i++)
        {
            var delay = 0.9f + 0.8f * Hash(seed, i + 400);
            var u = Ramp(t, delay, delay + 0.8f);
            if (u > 0f && u < 1f)
                _brush.Box((Hash(seed, i + 430) - 0.5f) * 1.7f, Ground + u * 1.5f, 0.035f, 0.035f, u * 4f, Violet, 1f - u);
        }
    }
}
