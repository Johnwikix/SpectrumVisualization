using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class WenflashLyricStage
{
    private readonly record struct Camera(Vector2 Center, Vector2 Focus, float Zoom, float Angle)
    {
        internal Vector2 Project(Vector2 point) => Center + Rotate((point - Focus) * Zoom, Angle);
    }

    internal bool HasStarted(double time) => _shots.Length != 0 && time >= _shots[0].Start;

    internal void Write(ref FoliaPainter painter, double time, bool visible, bool reset, out Vector4 composition)
    {
        if (!visible || _shots.Length == 0)
        {
            _previousTime = double.NaN;
            composition = default;
            return;
        }
        int active = LatestStart(time);
        int followed = Math.Max(0, active);
        Vector2 screen = new(painter.Width * .5f, painter.Height * .5f);
        Camera camera = Follow(followed, time, screen, reset);
        // Keep the matte on the eased focal length while the print takes the impact dolly.
        float square = _zoom * _zoom;
        composition = new(SampleRoll(time), .25f / (1 + square * square), .75f, .05f);
        if (active < 0) return;

        var current = _shots[active];
        float rest = RestAmount(current, time);
        float motion = rest * Smooth(Clamp((current.Exit - .5 - time) / CameraOverlap));
        if (motion > 0)
        {
            // Continue the impression on the media clock, including a frozen pause.
            double age = time - current.RestStart;
            var (sin, cos) = Math.SinCos(age * .83);
            Vector2 center = camera.Center + new Vector2((float)sin, (float)cos) * screen * (.014f * motion);
            camera = camera with { Center = center };
        }

        int oldest = active;
        while (oldest > 0 && _shots[oldest - 1].Exit + FlashWindow > time)
            oldest--;
        for (int i = oldest; i <= active; i++)
        {
            var shot = _shots[i];
            if (time >= shot.Exit + FlashWindow) continue;
            WriteShot(ref painter, camera, shot, time);
        }
    }

    private int LatestStart(double time)
    {
        int low = 0, high = _shots.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (_shots[middle].Start <= time) low = middle + 1;
            else high = middle;
        }
        return low - 1;
    }

    private Camera Follow(int index, double time, Vector2 screen, bool reset)
    {
        var shot = _shots[index];
        var (target, zoom) = LookAt(shot, time, screen);
        if (index + 1 < _shots.Length)
        {
            var next = _shots[index + 1];
            float blend = Smooth(Clamp((time - next.Letters[0].Start + CameraOverlap) / CameraOverlap));
            if (blend > 0)
            {
                var (nextTarget, nextZoom) = LookAt(next, time, screen);
                target = Vector2.Lerp(target, nextTarget, blend);
                zoom = float.Lerp(zoom, nextZoom, blend);
            }
        }
        float roll = -shot.Tilt * Motion * .47f *
            (1 - Smooth(Clamp((time - shot.Letters[0].Start) / Math.Max(.08, shot.Settle - shot.Letters[0].Start))));
        float dt = (float)Math.Clamp(time - _previousTime, 0, .1);
        bool cut = reset || !double.IsFinite(_previousTime) || time < _previousTime;
        if (cut)
        {
            _focus = target;
            _zoom = zoom;
            _roll = roll;
            _focusVelocity = default;
            _zoomVelocity = _rollVelocity = 0;
        }
        else if (dt > 0)
        {
            _focus.X = Spring(_focus.X, target.X, ref _focusVelocity.X, .6f, dt);
            _focus.Y = Spring(_focus.Y, target.Y, ref _focusVelocity.Y, .6f, dt);
            _zoom = Spring(_zoom, zoom, ref _zoomVelocity, .56f, dt);
            _roll = Spring(_roll, roll, ref _rollVelocity, Math.Min(3.2f, 1 + Math.Abs(roll - _roll) * .18f), dt);
        }
        _previousTime = time;
        return SampleImpact(index, time, screen, cut, dt, target, zoom);
    }

    private static float RestAmount(Shot shot, double time) => Smooth(Clamp((time - shot.RestStart) / RestTransition));

    private (Vector2 Focus, float Zoom) LookAt(Shot shot, double time, Vector2 screen)
    {
        float rest = RestAmount(shot, time);
        Vector2 settledFocus = (shot.Minimum + shot.Maximum) * .5f;
        Vector2 span = Vector2.Max(Vector2.One, shot.Maximum - shot.Minimum);
        float settledZoom = Math.Min(1.15f, Math.Min(1.42f * screen.X / span.X, .72f * screen.Y / span.Y));
        if (rest >= 1) return (settledFocus, settledZoom);

        double first = double.PositiveInfinity, last = double.NegativeInfinity;
        double nearest = double.PositiveInfinity;
        foreach (ref readonly var glyph in shot.Letters.AsSpan())
        {
            first = Math.Min(first, glyph.Start);
            last = Math.Max(last, glyph.Start);
            double distance = time - glyph.Start;
            nearest = Math.Min(nearest, distance * distance);
        }
        double sigma = Math.Max(.55, (last - first) * .22);
        double falloff = 2 * sigma * sigma;
        double sum = 0, x = 0, y = 0;
        Vector2 anchor = shot.Letters[0].Center;
        Vector2 min = anchor, max = anchor;
        foreach (ref readonly var letter in shot.Letters.AsSpan())
        {
            double distance = time - letter.Start;
            double weight = Math.Exp(-(distance * distance - nearest) / falloff);
            sum += weight;
            x += letter.Center.X * weight;
            y += letter.Center.Y * weight;
            float reveal = Smooth(Clamp((time - letter.Start + .35) / .24));
            if (reveal <= 0) continue;
            Vector2 size = new(letter.Advance * .5f, letter.Font * letter.Texture.LineHeight * .5f);
            min = Vector2.Min(min, Vector2.Lerp(anchor, letter.Center - size, reveal));
            max = Vector2.Max(max, Vector2.Lerp(anchor, letter.Center + size, reveal));
        }
        float coverage = Math.Max((max.X - min.X) / _viewport.X, (max.Y - min.Y) / _viewport.Y);
        float lookahead = Smooth(Clamp((time - shot.Start + .35) / .24));
        float zoom = float.Lerp(1, Math.Clamp(.62f / Math.Max(coverage, .001f), .55f, 1.25f), lookahead);
        return (Vector2.Lerp(new((float)(x / sum), (float)(y / sum)), settledFocus, rest), float.Lerp(zoom, settledZoom, rest));
    }

    private Camera SampleImpact(int index, double time, Vector2 screen, bool cut, float dt, Vector2 target, float targetZoom)
    {
        if (cut)
        {
            _targetSpeed = 0;
            _impactCount = 0;
            _impactLine = -1;
        }
        if (!cut && dt > 0)
        {
            float elapsed = Math.Max(dt, 1f / 240);
            float travel = (target - _lastTarget).Length() * Math.Max(.2f, _zoom) / elapsed;
            float zoom = Math.Abs(targetZoom - _lastTargetZoom) * Math.Max(_viewport.X, _viewport.Y) * .35f / elapsed;
            _targetSpeed = _targetSpeed * .65f + Math.Min(8000, travel + zoom) * .35f;
        }
        _lastTarget = target;
        _lastTargetZoom = targetZoom;
        var shot = _shots[index];
        if (_impactLine != index && time >= shot.Start)
        {
            _impactLine = index;
            if (shot.Impact % 100000 < 67000)
            {
                if (_impactCount == _impacts.Length)
                {
                    Array.Copy(_impacts, 1, _impacts, 0, _impacts.Length - 1);
                    _impactCount--;
                }
                float intensity = Clamp(1 - 1.61f * Smooth(Clamp((_targetSpeed - 20) / 1900)));
                _impacts[_impactCount++] = new(shot.Start, ((shot.Impact >> 8) % 360) * Degrees, intensity,
                    .14f * 2.95f / 2.9f * (.55f + .45f * intensity),
                    46 / MathF.Sqrt(2.95f) * .35f * (.68f + .32f * intensity));
            }
        }
        Vector2 translation = default;
        float roll = _roll, dolly = 1;
        int kept = 0;
        for (int i = 0; i < _impactCount; i++)
        {
            var impact = _impacts[i];
            float age = (float)(time - impact.Start);
            const float attack = .32f;
            if (age > attack + impact.Decay * 6.5f + .4f) continue;
            _impacts[kept++] = impact;
            float envelope = Smooth(Clamp(age / attack)) * MathF.Exp(-Math.Max(0, age - attack) / impact.Decay);
            float phase = age * impact.Frequency;
            float strength = envelope * impact.Amplitude;
            translation += new Vector2(51 * MathF.Sin(phase), 73 * MathF.Sin(phase + .55f)) * strength;
            roll += MathF.CopySign(6.5f * Degrees, MathF.Cos(impact.Angle)) * strength * MathF.Sin(phase * .74f + 2.1f);
            dolly *= 1 + 18f / 2400 * strength * MathF.Sin(phase * .85f + .9f);
        }
        _impactCount = kept;
        // Dolly zoom moves the plate, while the pan is measured with the undisturbed focal length.
        Vector2 center = screen + Rotate(translation + (_focus - _viewport * .5f) * _zoom * (dolly - 1), roll);
        return new(center, _focus, _zoom * dolly, roll);
    }

    private static float Spring(float value, float target, ref float velocity, float soften, float dt)
    {
        float angular = 2 / soften;
        float decay = angular * dt;
        float exponential = 1 / (1 + decay + .48f * decay * decay + .235f * decay * decay * decay);
        float delta = value - target;
        float step = (velocity + angular * delta) * dt;
        velocity = (velocity - angular * step) * exponential;
        return target + (delta + step) * exponential;
    }

    private void WriteShot(ref FoliaPainter painter, in Camera camera, Shot shot, double time)
    {
        double exitAge = time - shot.Exit;
        float rest = RestAmount(shot, time);
        bool flashes = Roll(shot.Seed, 0, 853) < .59;
        float geometry = KineticPower(shot, time);
        if (geometry > .002f)
            DrawKineticDecor(ref painter, camera, shot, time, geometry);
        bool lineBlock = Roll(shot.Seed, 0, 1913) < .29;
        if (lineBlock)
            DrawLineBlock(ref painter, camera, shot, time);
        DrawPhraseArt(ref painter, camera, shot, time);
        DrawPhraseScore(ref painter, camera, shot, time);
        for (int index = 0; index < shot.Letters.Length; index++)
        {
            ref readonly var letter = ref shot.Letters[index];
            double age = time - letter.Start;
            if (age < 0) continue;
            float entry = Clamp((age - EntryDelay) / EntryDuration);
            float travel = 1 - Bezier(.22f, 1, .36f, 1, entry);
            float settle = Settle(Clamp((age - EntryDelay) / .62));
            var (approach, tilt, initial) = Enter(letter, travel, settle);
            double release = Math.Max(letter.End, shot.Settle);
            var tracking = (letter.Center - shot.GlyphCenter) * (Motion * .055f * (1 - .7f * rest) *
                Bezier(.62f, 0, .32f, 1, Clamp((time - release) / Math.Max(.5, shot.Finish - shot.Start))));
            float pulse = MathF.Exp(-(float)(age * age / (.18 * .18)));
            Vector2 point = letter.Center + approach * Motion + tracking - new Vector2(0, 1.4f * pulse);
            float attack = Math.Max(.02f, Math.Min(.12f, (float)(letter.End - letter.Start) * .5f));
            float sung = letter.End > letter.Start
                ? Bezier(.62f, 0, .32f, 1, Clamp(age / attack))
                    * (1 - Bezier(.62f, 0, .32f, 1, Clamp((time - letter.End) / .26))) : 0;
            float zoom = MathF.Pow(1 + F(shot.Seed, index, 317) * 2, 1 - entry);
            float grow = (float.Lerp(1, initial, Motion) + sung * .05f * Motion) * zoom * (1 + .02f * pulse);
            var scale = new Vector2(grow);
            float hold = Clamp(age / .22 * 2.4);
            float alpha = Bezier(.62f, 0, .32f, 1, hold);
            double pulseAge = exitAge >= 0 ? exitAge : age;
            int paint = PaintAt(shot.Seed, index, pulseAge, flashes, out float flashAlpha);
            float hdrFlash = FlashEnvelope(pulseAge, flashes);
            alpha *= flashAlpha;
            float spread = Clamp(1 - age / .13);
            spread = MathF.Floor(spread * 3 + .5f) / 3;
            scale.X = Math.Max(scale.X, 1 + 7 * spread * spread);
            scale *= PostZoom(shot, letter, index, time);
            if (exitAge >= 0)
            {
                float exit = Clamp(exitAge / FlashWindow);
                var (exitApproach, exitTilt, exitScale) = Enter(letter, exit, Settle(1 - exit));
                point += exitApproach * Motion;
                tilt += exitTilt;
                scale *= exitScale * MathF.Pow(1 + 2 * F(shot.Seed, index, 317), 1 - exit);
            }
            bool hollow = paint == 2 || paint != 1 && HollowLingers(shot, index, age, flashes);
            float rotation = tilt * Motion;
            if (geometry > .002f)
                DrawKineticGlyphMarks(ref painter, camera, shot.LayoutSeed, letter, index, point, time, age, geometry);
            if (paint == 1)
            {
                var (local, inkSize) = InkBounds(letter);
                var size = inkSize * scale * camera.Zoom;
                Vector2 origin = camera.Project(point + Rotate(local * scale, rotation)) - size * .5f;
                painter.Shape(1, origin.X, origin.Y, size.X, size.Y, letter.Color, alpha, rotation + camera.Angle,
                    lightCore: true, flash: hdrFlash);
                continue;
            }
            float blurSpan = .6f * (.65f + .7f * F(shot.Seed, index, 4111));
            float blur = Roll(shot.Seed, index, 4093) < .5
                ? (1 - Smooth(Clamp(age / blurSpan))) * 1.46f * (1.15f + .35f * F(shot.Seed, index, 4099)) : 0;
            float lineBlur = Smooth(Clamp((time - shot.Reveal - .8) / 1.1)) * .73f;
            float revealBlur = 1 - Smooth(Clamp(age / .42));
            blur = Math.Max(blur, Math.Max(lineBlur, revealBlur)) * Math.Clamp(letter.Font * .034f, 1.5f, 7) * camera.Zoom;
            blur *= 1 - .8f * rest;
            Vector2 sizeAtCamera = scale * (letter.Font * camera.Zoom);
            float finalAngle = rotation + camera.Angle;
            if (!hollow && rest < 1)
            {
                Vector2 direction = new(MathF.Cos(rotation + MathF.PI * .25f), MathF.Sin(rotation + MathF.PI * .25f));
                for (int layer = 3; layer >= 0; layer--)
                {
                    Vector2 ghost = camera.Project(point + direction * (9 * (layer + 1)));
                    float fade = .26f * (1 - layer / 5f) * (1 - rest);
                    painter.WenflashGlyph(letter.Texture, ghost, sizeAtCamera, finalAngle,
                        letter.Color, alpha * fade, blur, 0, false, 0, letter.AnchorY);
                }
            }
            float glow = !hollow && letter.Glow ? .91f * (letter.Keyword ? 1 : .51f) * (1 - Clamp(exitAge / FlashWindow)) : 0;
            painter.WenflashGlyph(letter.Texture, camera.Project(point), sizeAtCamera, finalAngle, letter.Color,
                alpha, blur, glow, hollow, Math.Max(1, letter.Font * .035f) * camera.Zoom, letter.AnchorY,
                hdrPaperWhite: true, flash: hdrFlash);
            if (!hollow)
                DrawGlyphAccent(ref painter, camera, shot, letter, index, point, rotation, scale, age, alpha);
        }
        DrawLineArt(ref painter, camera, shot, time, flashes);
    }

    private static (Vector2 Approach, float Tilt, float Scale) Enter(in Letter letter, float travel, float settle)
    {
        float scale = float.Lerp(letter.InitialScale, 1, settle);
        float tilt = letter.Tilt * travel;
        Vector2 vector = letter.Style switch
        {
            1 => new(-1, .12f),
            2 => new(1, -.12f),
            3 => new(.12f, -1),
            4 => new(-.12f, 1),
            _ => default
        };
        if (vector != Vector2.Zero)
            return (Vector2.Normalize(vector) * (letter.Approach.Length() * travel), tilt * .4f, scale);
        return letter.Style switch
        {
            5 => (letter.Approach * (.6f * travel), tilt + MathF.CopySign(.95f, letter.Tilt) * travel, scale),
            6 => (Vector2.Zero, tilt * .6f, 1 + travel * .7f),
            _ => (letter.Approach * travel, tilt, scale)
        };
    }

    private static float PostZoom(Shot shot, in Letter letter, int index, double time)
    {
        bool wave = Roll(shot.Seed, 0, 4791) < .24;
        double age = time - (wave ? shot.Reveal : letter.End);
        if (age < 0 || age >= .18 || !wave && Roll(shot.Seed, index, 2731) >= .28) return 1;
        float u = Clamp(age / .18);
        float peak = 1.25f * F(shot.Seed, wave ? 0 : index, 3571);
        if (wave)
        {
            float progress = (letter.Center.X - shot.Minimum.X) / Math.Max(1, shot.Maximum.X - shot.Minimum.X);
            float distance = progress - (-.15f + u * 1.3f);
            return 1 + peak * MathF.Exp(-(distance * distance) / (2 * .14f * .14f)) * MathF.Sin(MathF.PI * u);
        }
        float step = MathF.Floor(u * 3 + .5f) / 3;
        return 1 + peak * (1 - Math.Abs(step * 2 - 1));
    }

    private static int PaintAt(uint seed, int index, double age, bool flashes, out float alpha)
    {
        alpha = 1;
        if (!flashes || age < 0 || age >= FlashWindow) return 0;
        double phase = age * 6 / FlashWindow;
        int cycle = (int)phase;
        if (phase - cycle < .35)
        {
            alpha = .6f;
            return 0;
        }
        double paint = Roll(seed, index, (uint)(947 + cycle));
        return paint < .34 ? 1 : paint < .84 ? 2 : 0;
    }

    private static float FlashEnvelope(double age, bool flashes)
    {
        // The six ink beats keep their original timing. Light rises once and decays through the entire flash.
        if (!flashes || age <= 0 || age >= FlashWindow) return 0;
        const float peak = .08f;
        return age < peak ? Smooth(Clamp(age / peak)) : 1 - Smooth(Clamp((age - peak) / (FlashWindow - peak)));
    }

    private static bool HollowLingers(Shot shot, int index, double age, bool flashes)
    {
        if (!flashes || Roll(shot.Seed, index, 6151) >= .35) return false;
        // Compute the first outline beat from the authored clock, including on a direct seek.
        for (int cycle = 0; cycle < 6; cycle++)
        {
            if (age < (cycle + .35) / 6 * FlashWindow) return false;
            double paint = Roll(shot.Seed, index, (uint)(947 + cycle));
            if (paint is >= .34 and < .84) return true;
        }
        return false;
    }

    private static float Settle(float value)
    {
        float inverse = value - 1;
        return 1 + inverse * inverse * (2.42f * inverse + 1.42f);
    }

    private static float Bezier(float x1, float y1, float x2, float y2, float value)
    {
        if (value <= 0 || value >= 1) return value;
        float low = 0, high = 1, parameter = value;
        for (int i = 0; i < 12; i++)
        {
            if (Coordinate(x1, x2, parameter) < value) low = parameter;
            else high = parameter;
            parameter = (low + high) * .5f;
        }
        return Coordinate(y1, y2, parameter);
    }

    private static float Coordinate(float a, float b, float t)
    {
        float inverse = 1 - t;
        return 3 * inverse * t * (inverse * a + t * b) + t * t * t;
    }

    private static Vector2 Rotate(Vector2 point, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new(point.X * cos - point.Y * sin, point.X * sin + point.Y * cos);
    }
}
