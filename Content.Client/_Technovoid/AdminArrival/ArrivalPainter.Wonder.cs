using System.Numerics;

namespace Content.Client._Technovoid.AdminArrival;

public sealed partial class ArrivalPainter
{
    private static readonly Color[] Frozen = { new(96, 160, 214), new(150, 204, 244), new(190, 226, 255), new(232, 246, 255) };
    private static readonly Color[] Blaze = { new(255, 236, 190), new(255, 168, 72), new(214, 74, 40) };
    private static readonly Color[] Wing = { new(255, 120, 196), new(158, 120, 255), new(120, 226, 214) };
    private static readonly Color[] WingCore = { new(255, 214, 236), new(222, 206, 255), new(222, 255, 248) };
    private static readonly Color WingBody = new(40, 24, 52);
    private static readonly Color Blush = new(255, 210, 240);
    private static readonly Color Abyss = new(6, 4, 12);
    private static readonly Color Chill = new(120, 186, 236);
    private static readonly Color Ember = new(255, 214, 150);
    private static readonly Color Lilac = new(236, 170, 240);

    private void Frost(float t, int seed)
    {
        const float peak = 1.35f;
        if (!_brush.Front)
            FrostSeal(t, seed);

        if (t < peak)
            FrostGrow(t, seed, peak);
        else
            FrostBreak(t, seed, peak);

        if (!_brush.Front)
            return;

        _brush.Add();
        for (var i = 0; i < 34; i++)
        {
            var delay = 0.9f + 1.1f * Hash(seed, i + 600);
            var u = Ramp(t, delay, delay + 1f);
            if (u <= 0f || u >= 1f)
                continue;

            var x = (Hash(seed, i + 630) - 0.5f) * 2.5f + 0.12f * MathF.Sin(u * 6f + i);
            var y = 1.15f - 1.5f * u + (Hash(seed, i + 660) - 0.5f) * 0.7f;
            var size = 0.026f + 0.03f * Hash(seed, i + 690);
            for (var k = 0; k < 3; k++)
            {
                var angle = k * MathF.PI / 3f + u * 2f;
                var dx = MathF.Cos(angle) * size;
                var dy = MathF.Sin(angle) * size;
                _brush.Line(x - dx, y - dy, x + dx, y + dy, 0.012f, 0.012f, Ice, MathF.Sin(MathF.PI * u));
            }
        }
    }

    private void FrostSeal(float t, int seed)
    {
        var grow = EaseOut(Ramp(t, 0f, 0.7f));
        var seal = Bump(t, 0f, 0.35f, 1.7f, 2.7f);
        _brush.Add();
        _brush.Glow(0f, Ground, 1.9f * grow, 0.95f * grow, Blue, 0.45f * seal);
        _brush.Mix();
        _brush.Glow(0f, Ground, 1.35f * grow, 0.68f * grow, Frozen[3], 0.55f * seal);
        _brush.Add();
        for (var k = 0; k < 12; k++)
        {
            var angle = k / 12f * MathF.Tau + 0.2f;
            var reach = (k % 2 == 0 ? 1.45f : 0.95f) * (0.85f + 0.3f * Hash(seed, k)) * grow;
            var cos = MathF.Cos(angle);
            var sin = MathF.Sin(angle) * 0.5f;
            _brush.Line(0f, Ground, cos * reach, Ground + sin * reach, 0.05f, 0.012f, Ice, 0.75f * seal);
            for (var j = 1; j < 4; j++)
            {
                var radius = reach * (0.25f + 0.22f * j);
                var twig = 0.24f * grow * (1f - j * 0.2f);
                var x = cos * radius;
                var y = Ground + sin * radius;
                for (var side = -1; side <= 1; side += 2)
                {
                    var turn = angle + side * 0.75f;
                    _brush.Line(x, y, x + MathF.Cos(turn) * twig, y + MathF.Sin(turn) * twig * 0.5f, 0.028f, 0.008f, Ice, 0.7f * seal);
                }
            }
        }

        _brush.Glow(0f, 0.1f, 1.2f, 1.4f, Blue, 0.35f * Bump(t, 0.3f, 0.9f, 1.35f, 1.5f));
    }

    private void FrostGrow(float t, int seed, float peak)
    {
        _brush.Mix();
        for (var i = 0; i < 13; i++)
        {
            var angle = i / 13f * MathF.Tau + 0.35f * Hash(seed, i + 20);
            var depth = MathF.Sin(angle);
            if (depth < 0f != _brush.Front)
                continue;

            var delay = 0.12f + 0.5f * Hash(seed, i + 40);
            var u = Ramp(t, delay, delay + 0.32f);
            var size = EaseOut(u) * (1f + 0.12f * MathF.Sin(MathF.PI * u));
            if (size <= 0f)
                continue;

            var cos = MathF.Cos(angle);
            Crystal(
                cos * (0.5f + 0.16f * Hash(seed, i + 60)),
                Ground + 0.04f + depth * 0.2f,
                (0.17f + 0.13f * Hash(seed, i + 80)) * MathF.Min(1f, size * 1.6f),
                (0.5f + 0.55f * Hash(seed, i + 100)) * size,
                cos * 0.55f,
                0.95f);
        }

        if (!_brush.Front)
            return;

        var shell = EaseOut(Ramp(t, 0.45f, 0.95f));
        if (shell <= 0f)
            return;

        Crystal(0f, Ground - 0.1f, 0.84f * MathF.Min(1f, shell * 1.5f), 1.5f * shell, 0.03f, 0.6f);
        _brush.Add();
        var crack = Ramp(t, 0.95f, peak);
        if (crack > 0f)
        {
            for (var i = 0; i < 7; i++)
            {
                var x = (Hash(seed, i + 200) - 0.5f) * 0.2f;
                var y = 0.12f + (Hash(seed, i + 210) - 0.5f) * 0.4f;
                var angle = i / 7f * MathF.Tau + Hash(seed, i + 220);
                _path.Start(x, y);
                for (var j = 1; j <= 5; j++)
                {
                    var turn = angle + (Hash(seed, i * 6 + j + 230) - 0.5f) * 1.7f;
                    x += MathF.Cos(turn) * 0.115f * crack;
                    y += MathF.Sin(turn) * 0.17f * crack;
                    _path.Add(x, y);
                }

                _brush.Ribbon(_path, 0.09f, 0f, 0f, Ice, 0.35f);
                _brush.Ribbon(_path, 0.032f, 0.004f, 0f, White, 1f);
            }
        }

        _brush.Glow(0f, 0.15f, 0.75f, 1f, Ice, 0.5f * crack * crack);
    }

    private void FrostBreak(float t, int seed, float peak)
    {
        if (!_brush.Front)
        {
            var wave = Ramp(t, peak, peak + 0.55f);
            _brush.Add();
            _brush.Ring(
                0f,
                Ground,
                0.3f + 2.3f * EaseOut(wave),
                0.15f + 1.15f * EaseOut(wave),
                0.12f * (1f - wave) + 0.015f,
                Ice,
                0.9f * (1f - wave));
            return;
        }

        _brush.Mix();
        for (var i = 0; i < 20; i++)
        {
            var angle = Hash(seed, i + 300) * MathF.Tau;
            var u = Ramp(t, peak, peak + 0.5f + 0.5f * Hash(seed, i + 320));
            if (u >= 1f)
                continue;

            var radius = 0.2f + 1.15f * EaseOut(u) * (0.5f + 0.6f * Hash(seed, i + 340));
            var size = 0.2f + 0.34f * u;
            _brush.Glow(
                MathF.Cos(angle) * radius,
                -0.05f + MathF.Sin(angle) * radius * 0.6f,
                size,
                size * 0.85f,
                Frozen[3],
                0.5f * (1f - u));
        }

        for (var i = 0; i < 46; i++)
        {
            var life = 0.55f + 0.6f * Hash(seed, i + 400);
            var u = (t - peak) / life;
            if (u <= 0f || u >= 1f)
                continue;

            var angle = Hash(seed, i + 430) * MathF.Tau;
            var radius = (0.7f + 1.7f * Hash(seed, i + 460)) * life * EaseOut(u);
            var size = 0.05f + 0.12f * Hash(seed, i + 550);
            _brush.Gem(
                MathF.Cos(angle) * radius + (Hash(seed, i + 490) - 0.5f) * 0.35f,
                0.1f + MathF.Sin(angle) * radius * 0.75f + (Hash(seed, i + 520) - 0.5f) * 0.9f - 1.1f * u * u,
                size,
                size * 2.3f,
                angle + u * 7f * (i % 2 == 0 ? -1f : 1f),
                Frozen[i % 4],
                1f - u * u * u);
        }

        var flash = 1f - Ramp(t, peak, peak + 0.28f);
        flash *= flash;
        _brush.Add();
        _brush.Glow(0f, 0.05f, 1.7f, 1.9f, Ice, 0.85f * flash);
        _brush.Glow(0f, 0f, 0.8f, 1.05f, White, 0.95f * flash);
    }

    private void Crystal(float x, float y, float width, float height, float lean, float alpha)
    {
        var right = new Vector2(MathF.Cos(lean), -MathF.Sin(lean));
        var up = new Vector2(MathF.Sin(lean), MathF.Cos(lean));
        var foot = new Vector2(x, y);
        var half = width / 2f;
        var ridge = width * 0.12f;
        var body = height * 0.72f;
        var footLeft = foot - right * half * 0.72f;
        var footRidge = foot + right * ridge;
        var footRight = foot + right * half * 0.72f;
        var left = foot - right * half + up * body * 0.96f;
        var middle = foot + right * ridge + up * body;
        var edge = foot + right * half + up * body * 0.9f;
        var tip = foot - right * ridge * 0.6f + up * height;
        _brush.Patch(footLeft, footRidge, middle, left, Frozen[0], alpha);
        _brush.Patch(footRidge, footRight, edge, middle, Frozen[2], alpha);
        _brush.Patch(left, middle, tip, tip, Frozen[1], alpha);
        _brush.Patch(middle, edge, tip, tip, Frozen[3], alpha);
        _brush.Line(footRidge.X, footRidge.Y, middle.X, middle.Y, 0.018f, 0.018f, White, alpha * 0.8f);
        _brush.Line(middle.X, middle.Y, tip.X, tip.Y, 0.018f, 0.01f, White, alpha);
        _brush.Line(footLeft.X, footLeft.Y, left.X, left.Y, 0.014f, 0.014f, Frozen[2], alpha * 0.8f);
        _brush.Line(left.X, left.Y, tip.X, tip.Y, 0.014f, 0.01f, White, alpha * 0.9f);
    }

    private const float HoleHeight = 0.14f;

    private static Vector2 Orbit(float angle, float radius)
    {
        const float tilt = -0.32f;
        var u = MathF.Cos(angle) * radius;
        var v = MathF.Sin(angle) * radius * 0.26f;
        return new Vector2(
            u * MathF.Cos(tilt) - v * MathF.Sin(tilt),
            HoleHeight + u * MathF.Sin(tilt) + v * MathF.Cos(tilt));
    }

    private void Singularity(float t, int seed)
    {
        const float peak = 1.3f;
        var pull = EaseOut(Ramp(t, 0.05f, 0.8f)) * (1f - EaseIn(Ramp(t, 1.05f, peak)));
        var core = 0.5f * pull;
        var flash = t < peak ? 0f : 1f - Ramp(t, peak, peak + 0.35f);
        flash *= flash;
        if (!_brush.Front)
        {
            _brush.Mix();
            _brush.Glow(0f, Ground, 1.5f * pull, 0.7f * pull, Scorch, 0.75f * pull);
            _brush.Glow(0f, HoleHeight, 2.1f * pull, 1.9f * pull, Abyss, 0.8f * pull);
            _brush.Add();
            for (var k = 0; k < 3; k++)
            {
                var u = (t * 1.1f + k / 3f) % 1f;
                var radius = 2.3f * (1f - u) * pull;
                _brush.Ring(0f, Ground, radius, radius * 0.46f, 0.03f, Violet, 0.55f * MathF.Sin(MathF.PI * u) * pull);
            }

            _brush.Glow(0f, HoleHeight, 1.9f * pull, 1.2f * pull, Blaze[2], 0.4f * pull);
            var wave = Ramp(t, peak, peak + 0.6f);
            if (wave > 0f)
            {
                _brush.Ring(
                    0f,
                    Ground,
                    0.3f + 2.8f * EaseOut(wave),
                    0.15f + 1.35f * EaseOut(wave),
                    0.16f * (1f - wave) + 0.02f,
                    Gold,
                    0.85f * (1f - wave));
                _brush.Glow(0f, Ground, 2.2f, 1.1f, Blaze[1], 0.6f * flash);
            }
        }
        else if (core > 0.01f)
        {
            _brush.Mix();
            _brush.Disc(0f, HoleHeight, core, core, Color.Black, 1f);
            _brush.Add();
            _brush.Ring(0f, HoleHeight, core * 1.06f, core * 1.06f, 0.2f * pull, Blaze[1], 0.22f);
            _brush.Ring(0f, HoleHeight, core * 1.05f, core * 1.05f, 0.09f * pull, Blaze[0], 0.45f);
            _brush.Ring(0f, HoleHeight, core * 1.03f, core * 1.03f, 0.03f, White, 0.95f);
        }

        _brush.Add();
        if (core > 0.01f)
            Accretion(t, seed, core, pull);

        if (!_brush.Front)
            return;

        Infall(t, seed);
        if (t >= peak)
            Outburst(t, seed, peak, flash);
    }

    private void Accretion(float t, int seed, float core, float pull)
    {
        for (var k = 0; k < 7; k++)
        {
            const int steps = 14;
            var radius = core * (1.35f + 0.27f * k);
            var from = _brush.Front ? MathF.PI : 0f;
            _path.Count = 0;
            for (var j = 0; j <= steps; j++)
            {
                var point = Orbit(from + (float) j / steps * MathF.PI, radius);
                _path.Add(point.X, point.Y);
            }

            var color = k < 2 ? Blaze[0] : k < 4 ? Blaze[1] : k < 6 ? Blaze[2] : Violet;
            _brush.Ribbon(_path, 0.05f * pull, 0.05f * pull, 0.07f * pull, color, (0.55f - 0.055f * k) * pull);
        }

        for (var i = 0; i < 54; i++)
        {
            var share = Hash(seed, i);
            var angle = (Hash(seed, i + 60) * MathF.Tau + t * 9f / (1f + 1.6f * share)) % MathF.Tau;
            if (angle > MathF.PI != _brush.Front)
                continue;

            var radius = core * (1.25f + 1.9f * share);
            _path.Count = 0;
            for (var j = 0; j <= 4; j++)
            {
                var point = Orbit(angle - 0.42f * j / 4f, radius);
                _path.Add(point.X, point.Y);
            }

            _brush.Ribbon(_path, 0.045f, 0f, 0f, i % 3 == 0 ? White : Blaze[i % 2], 0.9f * pull);
        }
    }

    private void Infall(float t, int seed)
    {
        for (var i = 0; i < 56; i++)
        {
            var delay = 0.05f + 0.75f * Hash(seed, i + 100);
            var u = Ramp(t, delay, delay + 0.45f);
            if (u <= 0f || u >= 1f)
                continue;

            var angle = Hash(seed, i + 160) * MathF.Tau;
            var reach = 2.7f * (0.6f + 0.4f * Hash(seed, i + 190));
            _path.Count = 0;
            for (var j = 0; j <= 4; j++)
            {
                var at = MathF.Max(0f, u - 0.05f * j);
                var radius = reach * (1f - EaseIn(at)) + 0.1f;
                var turn = angle + 2.6f * at * at;
                _path.Add(MathF.Cos(turn) * radius, HoleHeight + MathF.Sin(turn) * radius * 0.72f);
            }

            var color = i % 4 == 0 ? White : i % 2 == 0 ? Violet : Gold;
            _brush.Ribbon(_path, 0.05f, 0f, 0f, color, 0.9f * MathF.Sin(MathF.PI * u));
        }
    }

    private void Outburst(float t, int seed, float peak, float flash)
    {
        var fade = 1f - Ramp(t, peak, peak + 0.5f);
        var reach = 2.6f * (1f - fade * fade) + 0.4f;
        _brush.Beam(0f, HoleHeight, 0.5f * fade, 5.5f, 0.06f, Gold, 0.9f * fade, 0f);
        _brush.Beam(0f, HoleHeight, 0.16f * fade, 5.5f, 0.02f, White, fade, 0f);
        _brush.Line(-reach, HoleHeight, reach, HoleHeight, 0.09f * fade, 0.09f * fade, White, fade);
        var wave = Ramp(t, peak, peak + 0.45f);
        if (wave < 1f)
        {
            var outer = 0.2f + 2.4f * EaseOut(wave);
            var inner = 0.1f + 1.6f * EaseOut(wave);
            _brush.Ring(0f, HoleHeight, outer, outer, 0.13f * (1f - wave) + 0.01f, Blaze[1], 0.8f * (1f - wave));
            _brush.Ring(0f, HoleHeight, inner, inner, 0.05f * (1f - wave) + 0.01f, Violet, 0.9f * (1f - wave));
        }

        _brush.Glow(0f, HoleHeight, 2.4f, 2.2f, Blaze[0], 0.9f * flash);
        _brush.Glow(0f, 0f, 0.9f, 1.1f, White, flash);
        for (var i = 0; i < 44; i++)
        {
            var life = 0.5f + 0.8f * Hash(seed, i + 300);
            var u = (t - peak) / life;
            if (u <= 0f || u >= 1f)
                continue;

            var angle = Hash(seed, i + 330) * MathF.Tau;
            var speed = (0.8f + 2.2f * Hash(seed, i + 360)) * life;
            var head = Spark(angle, speed, u);
            var tail = Spark(angle, speed, MathF.Max(0f, u - 0.12f));
            _brush.Line(
                tail.X,
                tail.Y,
                head.X,
                head.Y,
                0.004f,
                0.05f * (1f - u) + 0.01f,
                i % 3 == 0 ? Violet : Blaze[i % 2],
                1f - u * u);
        }
    }

    private static Vector2 Spark(float angle, float speed, float u)
    {
        var radius = speed * EaseOut(u);
        var turn = angle + 0.7f * u;
        return new Vector2(MathF.Cos(turn) * radius, HoleHeight + MathF.Sin(turn) * radius * 0.8f);
    }

    private void Butterflies(float t, int seed)
    {
        const float peak = 1.15f;
        _brush.Add();
        if (!_brush.Front)
        {
            var seal = Bump(t, 0.1f, 0.8f, 1.6f, 2.6f);
            var close = EaseOut(Ramp(t, 0f, 0.9f));
            _brush.Glow(0f, Ground, 1.5f, 0.7f, Wing[1], 0.45f * seal);
            _brush.Glow(0f, 0.05f, 1.3f, 1.5f, Wing[0], 0.4f * Bump(t, 0.4f, 1f, 1.25f, 2f));
            _brush.Ring(
                0f,
                Ground,
                Mix(1.6f, 0.62f, close),
                Mix(0.8f, 0.31f, close),
                0.025f,
                Wing[2],
                0.8f * Bump(t, 0f, 0.35f, 1.2f, 1.8f));
        }
        else
        {
            _brush.Glow(0f, 0f, 0.95f, 1.2f, Blush, 0.85f * Bump(t, 0.95f, 1.12f, 1.18f, 1.7f));
            var wave = Ramp(t, peak, peak + 0.6f);
            if (wave > 0f && wave < 1f)
            {
                _brush.Ring(
                    0f,
                    0.02f,
                    0.2f + 1.7f * EaseOut(wave),
                    0.2f + 1.5f * EaseOut(wave),
                    0.05f * (1f - wave) + 0.008f,
                    Wing[0],
                    0.75f * (1f - wave));
            }
        }

        for (var i = 0; i < 64; i++)
        {
            if (i % 2 == 0 != _brush.Front)
                continue;

            var share = Hash(seed, i);
            var delay = 0.42f * Hash(seed, i + 70);
            var leave = Ramp(t, peak + 0.02f + 0.25f * Hash(seed, i + 280), peak + 1.25f + 0.7f * Hash(seed, i + 280));
            var alpha = Ramp(t, delay, delay + 0.2f) * (1f - Ramp(leave, 0.55f, 1f));
            if (alpha <= 0f)
                continue;

            var gather = 1f - MathF.Pow(1f - Ramp(t, delay, delay + 0.72f), 2.2f);
            var toY = -0.42f + 0.88f * Hash(seed, i + 140);
            var toX = (Hash(seed, i + 210) - 0.5f) * 2f * (toY > 0.14f ? 0.17f : 0.23f);
            var spin = share * MathF.Tau + 2.2f * (1f - gather);
            var radius = (2.3f + 1.1f * Hash(seed, i + 490)) * (1f - gather);
            var away = Hash(seed, i + 350) * MathF.Tau + 1.6f * leave;
            var flight = (1.2f + 1.5f * Hash(seed, i + 420)) * leave * (2f - leave);
            var sway = (1f - gather) * 0.35f + 0.05f + leave * 0.3f;
            var x = MathF.Cos(spin) * radius + toX + MathF.Cos(away) * flight + MathF.Sin(t * 4.2f + i * 1.7f) * sway;
            var y = MathF.Sin(spin) * radius * 0.75f + toY + MathF.Sin(away) * flight * 0.55f
                + 1.05f * leave * leave + MathF.Cos(t * 5.1f + i * 2.3f) * sway * 0.7f;
            var flap = 0.22f + 0.78f * MathF.Abs(MathF.Sin(t * (11f + 5f * share) + i));
            var size = (0.12f + 0.075f * Hash(seed, i + 560)) * (1f + 0.25f * leave);
            var lean = 0.55f * MathF.Sin(t * 2.3f + i) + (toX > 0f ? -0.25f : 0.25f);
            _brush.Add();
            _brush.Glow(x, y, size * 2.1f, size * 2.1f, Wing[i % 3], 0.26f * alpha);
            _brush.Mix();
            Butterfly(new Vector2(x, y), size, flap, lean, Wing[i % 3], WingCore[i % 3], alpha);
        }

        if (!_brush.Front)
            return;

        _brush.Add();
        for (var i = 0; i < 44; i++)
        {
            var delay = 0.3f + 1.9f * Hash(seed, i + 630);
            var u = Ramp(t, delay, delay + 0.9f);
            if (u <= 0f || u >= 1f)
                continue;

            _brush.Star(
                (Hash(seed, i + 660) - 0.5f) * 2.4f * (0.5f + 0.5f * Ramp(t, peak, 2.2f)) + 0.1f * MathF.Sin(u * 8f + i),
                0.95f * Hash(seed, i + 690) - 0.25f + 0.35f * Ramp(t, peak, 2.4f) - 0.7f * u,
                0.022f + 0.03f * Hash(seed, i + 720),
                i % 3 == 0 ? Gold : Wing[i % 3],
                MathF.Sin(MathF.PI * u));
        }
    }

    private void Butterfly(Vector2 at, float size, float flap, float lean, Color color, Color core, float alpha)
    {
        var right = new Vector2(MathF.Cos(lean), MathF.Sin(lean)) * size;
        var up = new Vector2(-MathF.Sin(lean), MathF.Cos(lean)) * size;
        for (var side = -1; side <= 1; side += 2)
        {
            var wide = right * (side * flap);
            _brush.Patch(
                at + wide * 0.04f + up * 0.05f,
                at + wide * 0.5f + up * 0.95f,
                at + wide * 1.08f + up * 0.78f,
                at + wide * 0.86f + up * 0.08f,
                color,
                alpha);
            _brush.Patch(
                at + wide * 0.04f,
                at + wide * 0.82f - up * 0.02f,
                at + wide * 0.74f - up * 0.62f,
                at + wide * 0.26f - up * 0.72f,
                color,
                alpha * 0.92f);
            _brush.Patch(
                at + wide * 0.14f + up * 0.12f,
                at + wide * 0.52f + up * 0.72f,
                at + wide * 0.88f + up * 0.62f,
                at + wide * 0.7f + up * 0.16f,
                core,
                alpha * 0.85f);
            _brush.Patch(
                at + wide * 0.12f - up * 0.06f,
                at + wide * 0.6f - up * 0.1f,
                at + wide * 0.56f - up * 0.46f,
                at + wide * 0.28f - up * 0.5f,
                core,
                alpha * 0.7f);
        }

        var head = at + up * 0.5f;
        var tail = at - up * 0.5f;
        _brush.Line(head.X, head.Y, tail.X, tail.Y, size * 0.16f, size * 0.08f, WingBody, alpha);
    }
}
