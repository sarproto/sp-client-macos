using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Saturn.Core.Models;

namespace Saturn.Mac.App.Controls;

/// <summary>
/// VSync-synced Avalonia kinetic orb using TopLevel.RequestAnimationFrame,
/// cached brushes/pens (no per-frame FormattedText), damped springs, and 3 counter-rotating arcs.
/// </summary>
public sealed class KineticOrbControl : Control
{
    public static readonly StyledProperty<ConnectionState> StateProperty =
        AvaloniaProperty.Register<KineticOrbControl, ConnectionState>(nameof(State), ConnectionState.Disconnected);

    public static readonly StyledProperty<bool> HasProfileProperty =
        AvaloniaProperty.Register<KineticOrbControl, bool>(nameof(HasProfile), true);

    public static readonly StyledProperty<bool> IsLightThemeProperty =
        AvaloniaProperty.Register<KineticOrbControl, bool>(nameof(IsLightTheme), false);

    public ConnectionState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public bool HasProfile
    {
        get => GetValue(HasProfileProperty);
        set => SetValue(HasProfileProperty, value);
    }

    public bool IsLightTheme
    {
        get => GetValue(IsLightThemeProperty);
        set => SetValue(IsLightThemeProperty, value);
    }

    private readonly record struct Particle(double Angle, double RadiusFactor, double Speed, double Size, double Phase, double Alpha);
    private static readonly Particle[] Particles = CreateParticles();

    private readonly Stopwatch _clock = new();
    private double _lastTime;
    private double _time;
    private bool _running;
    private TopLevel? _topLevel;

    // Cached reusable brushes/pens (zero per-frame gradient allocations where possible)
    private readonly SolidColorBrush _arc1Brush = new(Color.FromArgb(215, 91, 141, 239));
    private readonly SolidColorBrush _arc2Brush = new(Color.FromArgb(185, 139, 92, 246));
    private readonly SolidColorBrush _arc3Brush = new(Color.FromArgb(145, 91, 141, 239));
    private readonly SolidColorBrush _rippleBrush = new(Color.FromArgb(140, 16, 217, 155));
    private readonly SolidColorBrush _particleBrush = new(Color.FromArgb(200, 16, 217, 155));
    private readonly Pen _arc1Pen;
    private readonly Pen _arc2Pen;
    private readonly Pen _arc3Pen;
    private readonly Pen _ripplePen;
    private readonly RadialGradientBrush _haloBrush = new();
    private readonly GradientStop _haloStop0 = new(Color.FromArgb(85, 91, 141, 239), 0);
    private readonly GradientStop _haloStop1 = new(Color.FromArgb(0, 91, 141, 239), 1);
    private readonly LinearGradientBrush _sphereBrush = new()
    {
        StartPoint = new RelativePoint(0.15, 0.05, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.85, 0.95, RelativeUnit.Relative),
    };
    private readonly GradientStop _sphereStop1 = new(Color.FromRgb(91, 141, 239), 0);
    private readonly GradientStop _sphereStop2 = new(Color.FromRgb(139, 92, 246), 1);
    private readonly RadialGradientBrush _specBrush = new()
    {
        GradientOrigin = new RelativePoint(0.36, 0.22, RelativeUnit.Relative),
        Center = new RelativePoint(0.42, 0.28, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.62, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.52, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(108, 255, 255, 255), 0),
            new GradientStop(Color.FromArgb(0, 255, 255, 255), 1),
        }
    };

    private double _r1 = 91, _g1 = 141, _b1 = 239;
    private double _r2 = 139, _g2 = 92, _b2 = 246;
    private double _smoothedDt = 1.0 / 60.0;
    private Color _lastC1, _lastC2;
    private byte _lastHaloAlpha;
    private bool _lastColorsInit;
    private double _cachedBr = -1;
    private StreamGeometry? _arc1Geo, _arc2Geo, _arc3Geo;
    private double _scale = 1.0;
    private double _arc1, _arc2 = 120, _arc3 = 240, _speedFactor = 1.0;
    private double _connectedMix, _busyMix, _shockwave = 1.5, _bloom;
    private ConnectionState _prevState = ConnectionState.Disconnected;
    private bool _hovered, _pressed;
    private double _ptrX, _ptrY;

    public event EventHandler? Clicked;

    public KineticOrbControl()
    {
        ClipToBounds = false;
        _haloBrush.GradientStops.Add(_haloStop0);
        _haloBrush.GradientStops.Add(_haloStop1);
        _sphereBrush.GradientStops.Add(_sphereStop1);
        _sphereBrush.GradientStops.Add(_sphereStop2);
        _arc1Pen = new Pen(_arc1Brush, 2.5, lineCap: PenLineCap.Round);
        _arc2Pen = new Pen(_arc2Brush, 2.0, lineCap: PenLineCap.Round);
        _arc3Pen = new Pen(_arc3Brush, 1.4, lineCap: PenLineCap.Round);
        _ripplePen = new Pen(_rippleBrush, 1.6);

        AttachedToVisualTree += (_, _) =>
        {
            _topLevel = TopLevel.GetTopLevel(this);
            _running = true;
            _clock.Restart();
            _lastTime = 0;
            ScheduleFrame();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _running = false;
            _clock.Stop();
            _topLevel = null;
        };

        PointerEntered += (_, _) => _hovered = true;
        PointerExited += (_, _) => { _hovered = false; _pressed = false; _ptrX = 0; _ptrY = 0; };
        PointerMoved += (_, e) =>
        {
            var p = e.GetPosition(this);
            _ptrX = p.X - Bounds.Width * 0.5;
            _ptrY = p.Y - Bounds.Height * 0.5;
        };
        PointerPressed += (_, _) => _pressed = true;
        PointerReleased += (_, _) =>
        {
            if (!_pressed) return;
            _pressed = false;
            Clicked?.Invoke(this, EventArgs.Empty);
        };
    }

    private static Particle[] CreateParticles()
    {
        var rng = new Random(1337);
        var arr = new Particle[12];
        for (var i = 0; i < arr.Length; i++)
        {
            arr[i] = new Particle(
                rng.NextDouble() * Math.PI * 2,
                0.58 + rng.NextDouble() * 0.30,
                (rng.NextDouble() * 0.45 + 0.18) * (i % 2 == 0 ? 1 : -1),
                1.8 + rng.NextDouble() * 2.0,
                rng.NextDouble() * Math.PI * 2,
                0.4 + rng.NextDouble() * 0.5);
        }
        return arr;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty)
        {
            var next = change.GetNewValue<ConnectionState>();
            if (next == ConnectionState.Connected && _prevState != ConnectionState.Connected)
            {
                _shockwave = 0;
                _bloom = 1;
            }
            _prevState = next;
        }
    }

    private void ScheduleFrame()
    {
        if (!_running || _topLevel == null) return;
        _topLevel.RequestAnimationFrame(_ => OnFrame());
    }

    private void OnFrame()
    {
        if (!_running) return;
        if (!IsEffectivelyVisible)
        {
            _lastTime = _clock.Elapsed.TotalSeconds;
            ScheduleFrame();
            return;
        }
        var now = _clock.Elapsed.TotalSeconds;
        var rawDt = now - _lastTime;
        _lastTime = now;
        if (rawDt > 0.1) rawDt = 1.0 / 60.0;
        rawDt = Math.Clamp(rawDt, 0.001, 0.033);
        _smoothedDt += (rawDt - _smoothedDt) * 0.25;
        var dt = _smoothedDt;
        _time += dt;

        var (tr1, tg1, tb1, tr2, tg2, tb2) = State switch
        {
            ConnectionState.Connected => (16.0, 217.0, 155.0, 6.0, 182.0, 212.0),
            ConnectionState.Connecting or ConnectionState.Reconnecting or ConnectionState.Disconnecting
                => (251.0, 191.0, 36.0, 245.0, 158.0, 11.0),
            ConnectionState.Error => (251.0, 113.0, 133.0, 225.0, 29.0, 72.0),
            _ => (91.0, 141.0, 239.0, 139.0, 92.0, 246.0),
        };
        var k = 1.0 - Math.Exp(-6.0 * dt);
        _r1 += (tr1 - _r1) * k; _g1 += (tg1 - _g1) * k; _b1 += (tb1 - _b1) * k;
        _r2 += (tr2 - _r2) * k; _g2 += (tg2 - _g2) * k; _b2 += (tb2 - _b2) * k;
        if (Math.Abs(tr1 - _r1) < 0.5 && Math.Abs(tg1 - _g1) < 0.5 && Math.Abs(tb1 - _b1) < 0.5)
        {
            _r1 = tr1; _g1 = tg1; _b1 = tb1;
        }
        if (Math.Abs(tr2 - _r2) < 0.5 && Math.Abs(tg2 - _g2) < 0.5 && Math.Abs(tb2 - _b2) < 0.5)
        {
            _r2 = tr2; _g2 = tg2; _b2 = tb2;
        }

        var isConn = State == ConnectionState.Connected ? 1.0 : 0.0;
        var isBusy = State is ConnectionState.Connecting or ConnectionState.Reconnecting
            or ConnectionState.Disconnecting ? 1.0 : 0.0;
        _connectedMix += (isConn - _connectedMix) * (1.0 - Math.Exp(-4.5 * dt));
        _busyMix += (isBusy - _busyMix) * (1.0 - Math.Exp(-5.5 * dt));

        var targetScale = _pressed ? 0.96 : _hovered ? 1.025 : 1.0;
        _scale += (targetScale - _scale) * (1.0 - Math.Exp(-12.0 * dt));

        var targetSpeed = isBusy > 0.5 ? 3.6 : isConn > 0.5 ? 0.92 : 0.46;
        _speedFactor += (targetSpeed - _speedFactor) * (1.0 - Math.Exp(-4.0 * dt));
        _arc1 = (_arc1 + dt * 44 * _speedFactor) % 360.0;
        _arc2 = (_arc2 - dt * 32 * _speedFactor) % 360.0;
        _arc3 = (_arc3 + dt * 21 * _speedFactor) % 360.0;

        if (_shockwave < 1.2) _shockwave += dt * 1.2;
        if (_bloom > 0.001) _bloom *= Math.Exp(-3.0 * dt); else _bloom = 0;

        InvalidateVisual();
        ScheduleFrame();
    }

    private static void StepSpring(ref double v, ref double vel, double target, double k, double damp, double dt)
    {
        vel += ((target - v) * k - vel * damp) * dt;
        v += vel * dt;
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 4 || h <= 4) return;
        var cx = w * 0.5;
        var cy = h * 0.5;
        var br = Math.Min(w, h) * 0.245;

        var c1 = Color.FromRgb((byte)Math.Round(_r1), (byte)Math.Round(_g1), (byte)Math.Round(_b1));
        var c2 = Color.FromRgb((byte)Math.Round(_r2), (byte)Math.Round(_g2), (byte)Math.Round(_b2));
        var haloAlpha = (byte)((IsLightTheme ? 56 : 86) + _bloom * 50);

        var c1Changed = !_lastColorsInit || c1 != _lastC1;
        var c2Changed = !_lastColorsInit || c2 != _lastC2;
        if (c1Changed || c2Changed)
        {
            _lastC1 = c1;
            _lastC2 = c2;
            _sphereStop1.Color = c1;
            _sphereStop2.Color = c2;
            _haloStop1.Color = A(c1, 0);
        }
        if (c1Changed || haloAlpha != _lastHaloAlpha)
        {
            _lastHaloAlpha = haloAlpha;
            _haloStop0.Color = A(c1, haloAlpha);
        }
        _lastColorsInit = true;

        // Breathing halo
        var breath = 1.0 + Math.Sin(_time * (_busyMix > 0.4 ? 3.2 : _connectedMix > 0.4 ? 1.65 : 1.05)) * 0.06 + _bloom * 0.12;
        ctx.DrawEllipse(_haloBrush, null, new Point(cx, cy), br * 1.98 * breath, br * 1.98 * breath);

        // Sonar ripples
        if (_connectedMix > 0.02)
        {
            for (var i = 0; i < 3; i++)
            {
                var p = ((_time * 0.40) + i / 3.0) % 1.0;
                var eased = 1.0 - Math.Pow(1.0 - p, 2.2);
                var r = br * (1.0 + eased * 1.02);
                var a = (byte)((1.0 - p) * (1.0 - p) * 140 * _connectedMix);
                if (a <= 2) continue;
                _rippleBrush.Color = A(c1, a);
                ctx.DrawEllipse(null, _ripplePen, new Point(cx, cy), r, r);
            }
        }

        // Shockwave burst
        if (_shockwave < 1.0)
        {
            var eased = 1.0 - Math.Pow(1.0 - _shockwave, 3.0);
            var r = br * (1.0 + eased * 1.15);
            _rippleBrush.Color = A(c1, (byte)((1.0 - _shockwave) * 195));
            ctx.DrawEllipse(null, _ripplePen, new Point(cx, cy), r, r);
        }

        // 3 Counter-rotating orbital arcs (cached StreamGeometry, transform-only per frame)
        EnsureArcGeometries(br);
        var tighten = 1.0 - _busyMix * 0.07 + _connectedMix * 0.04;
        _arc1Brush.Color = A(c1, (byte)(_hovered ? 235 : 210));
        _arc2Brush.Color = A(c2, (byte)(_hovered ? 210 : 185));
        _arc3Brush.Color = A(c1, (byte)(_hovered ? 175 : 145));
        DrawArc(ctx, cx, cy, tighten, _arc1, _arc1Geo, _arc1Pen);
        DrawArc(ctx, cx, cy, tighten, _arc2, _arc2Geo, _arc2Pen);
        DrawArc(ctx, cx, cy, tighten, _arc3, _arc3Geo, _arc3Pen);

        // Orbiting particles
        var pv = Math.Max(_connectedMix, _busyMix * 0.72);
        if (pv > 0.02)
        {
            var maxOrbit = Math.Min(w, h) * 0.48;
            foreach (var pt in Particles)
            {
                var ang = pt.Angle + _time * pt.Speed;
                var dist = maxOrbit * pt.RadiusFactor + Math.Sin(_time * 1.5 + pt.Phase) * 5.0;
                var px = cx + Math.Cos(ang) * dist;
                var py = cy + Math.Sin(ang) * dist;
                var twinkle = 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(_time * 2.4 + pt.Phase));
                _particleBrush.Color = A(pt.Speed > 0 ? c1 : c2, (byte)(pt.Alpha * twinkle * 220 * pv));
                ctx.DrawEllipse(_particleBrush, null, new Point(px, py), pt.Size, pt.Size);
            }
        }

        // Glossy centered sphere (no outline rim, no sideways jumping)
        var sc = new Point(cx, cy);
        var sr = br * _scale;
        ctx.DrawEllipse(_sphereBrush, null, sc, sr, sr);
        ctx.DrawEllipse(_specBrush, null, sc, sr * 0.96, sr * 0.96);
    }

    private void EnsureArcGeometries(double br)
    {
        if (Math.Abs(br - _cachedBr) < 0.25 && _arc1Geo != null) return;
        _cachedBr = br;
        _arc1Geo = BuildArc(br * 1.24, 118);
        _arc2Geo = BuildArc(br * 1.40, 92);
        _arc3Geo = BuildArc(br * 1.56, 68);
    }

    private static StreamGeometry BuildArc(double r, double sweepDeg)
    {
        var rad2 = sweepDeg * Math.PI / 180.0;
        var p1 = new Point(r, 0);
        var p2 = new Point(Math.Cos(rad2) * r, Math.Sin(rad2) * r);
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(p1, false);
            g.ArcTo(p2, new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise);
        }
        return geo;
    }

    private static void DrawArc(DrawingContext ctx, double cx, double cy, double tighten, double startDeg, StreamGeometry? geo, Pen pen)
    {
        if (geo == null) return;
        var mat = Matrix.CreateRotation(startDeg * Math.PI / 180.0)
                * Matrix.CreateScale(tighten, tighten)
                * Matrix.CreateTranslation(cx, cy);
        using (ctx.PushTransform(mat))
            ctx.DrawGeometry(null, pen, geo);
    }

    private static Color A(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
}
