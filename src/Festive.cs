using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace FarmLog;

/// <summary>
/// Основа для новогодних украшений. Движутся, только пока окно активно:
/// когда на экране игра, украшения замирают и не тратят ресурсы.
/// </summary>
public abstract class FestiveElement : FrameworkElement
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private Window? _window;

    protected FestiveElement(TimeSpan step)
    {
        IsHitTestVisible = false;
        _timer.Interval = step;
        _timer.Tick += (_, _) =>
        {
            Step();
            InvalidateVisual();
        };
        IsVisibleChanged += (_, _) => Update();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null)
            {
                _window.Activated += OnWindowChanged;
                _window.Deactivated += OnWindowChanged;
            }
            Update();
        };
        Unloaded += (_, _) =>
        {
            if (_window is not null)
            {
                _window.Activated -= OnWindowChanged;
                _window.Deactivated -= OnWindowChanged;
            }
            _window = null;
            Update();
        };
    }

    protected abstract void Step();

    private void OnWindowChanged(object? sender, EventArgs e) => Update();

    private void Update() => _timer.IsEnabled = IsVisible && _window is { IsActive: true };

    protected static SolidColorBrush Frozen(byte alpha, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>Редкий снег за главным числом.</summary>
public sealed class Snowfall : FestiveElement
{
    private sealed record Flake(double Speed, double Radius, double Sway, Brush Brush)
    {
        public double X, Y, Phase;
    }

    private readonly List<Flake> _flakes = [];

    public Snowfall() : base(TimeSpan.FromMilliseconds(40))
    {
        ClipToBounds = true;
        var random = new Random(7);
        for (var i = 0; i < 42; i++)
        {
            var near = random.NextDouble();
            _flakes.Add(new Flake(0.35 + near * 0.6, 0.9 + near * 1.5, 2 + random.NextDouble() * 5,
                Frozen((byte)(45 + near * 95), 226, 238, 250))
            { X = random.NextDouble(), Y = random.NextDouble(), Phase = random.NextDouble() * Math.Tau });
        }
    }

    protected override void Step()
    {
        var height = Math.Max(1, ActualHeight);
        foreach (var flake in _flakes)
        {
            flake.Y = (flake.Y + flake.Speed / height) % 1;
            flake.Phase += 0.03;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        foreach (var f in _flakes)
            dc.DrawEllipse(f.Brush, null,
                new Point(f.X * ActualWidth + Math.Sin(f.Phase) * f.Sway, f.Y * (ActualHeight + 8) - 4), f.Radius, f.Radius);
    }
}

/// <summary>Гирлянда в верхней полосе, лампочки по очереди загораются.</summary>
public sealed class Garland : FestiveElement
{
    private const double Swag = 112, Sag = 15, Top = 3;
    private static readonly Color[] Colors =
        [Color.FromRgb(255, 72, 60), Color.FromRgb(255, 190, 70), Color.FromRgb(84, 214, 112), Color.FromRgb(92, 170, 255)];
    private static readonly Pen Wire = MakeWire();
    private static readonly Brush Socket = Frozen(255, 58, 64, 60);
    private static readonly (Brush Bulb, Brush Glow)[] Lit = Colors.Select(c => Make(c, 1.0, 120)).ToArray();
    private static readonly (Brush Bulb, Brush Glow)[] Dim = Colors.Select(c => Make(c, 0.5, 26)).ToArray();
    private int _tick;

    public Garland() : base(TimeSpan.FromMilliseconds(750)) { }

    protected override void Step() => _tick++;

    protected override void OnRender(DrawingContext dc)
    {
        var count = (int)Math.Max(1, Math.Round(ActualWidth / Swag));
        var width = ActualWidth / count;
        if (width < 40)
            return;
        var bulb = 0;
        for (var i = 0; i < count; i++)
        {
            var x0 = i * width;
            double Y(double t) => Top + 4 * Sag * t * (1 - t);

            var wire = new StreamGeometry();
            using (var g = wire.Open())
            {
                g.BeginFigure(new Point(x0, Top), false, false);
                g.QuadraticBezierTo(new Point(x0 + width / 2, Top + 2 * Sag), new Point(x0 + width, Top), true, false);
            }
            dc.DrawGeometry(null, Wire, wire);

            foreach (var t in new[] { 0.14, 0.38, 0.62, 0.86 })
            {
                var p = new Point(x0 + width * t, Y(t));
                var color = bulb % Colors.Length;
                var (fill, glow) = (bulb + _tick) % 3 == 0 ? Dim[color] : Lit[color];
                dc.DrawEllipse(glow, null, new Point(p.X, p.Y + 8), 12, 12);
                dc.DrawRectangle(Socket, null, new Rect(p.X - 2, p.Y, 4, 4));
                dc.DrawEllipse(fill, null, new Point(p.X, p.Y + 8), 3.6, 5.2);
                bulb++;
            }
        }
    }

    private static Pen MakeWire()
    {
        var pen = new Pen(Frozen(255, 62, 92, 70), 1.6);
        pen.Freeze();
        return pen;
    }

    private static (Brush, Brush) Make(Color c, double light, byte glow)
    {
        var halo = new RadialGradientBrush(Color.FromArgb(glow, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
        halo.Freeze();
        return (Frozen(255, (byte)(c.R * light), (byte)(c.G * light), (byte)(c.B * light)), halo);
    }
}

/// <summary>Снежная шапка на верхней кромке панели.</summary>
public sealed class SnowCap : FrameworkElement
{
    private static readonly Brush Snow = MakeSnow();

    public SnowCap() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, edge = h * 0.45;
        if (w < 20)
            return;
        var random = new Random((int)w % 5 + 3);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            // Верх пологий, нижний край неровный, с редкими подтёками.
            g.BeginFigure(new Point(0, edge), true, true);
            var x = 0.0;
            while (x < w)
            {
                var step = Math.Min(38 + random.NextDouble() * 60, w - x);
                if (w - x - step < 24) step = w - x;
                g.QuadraticBezierTo(new Point(x + step / 2, -h * (0.1 + random.NextDouble() * 0.35)),
                    new Point(x + step, x + step >= w ? edge : edge * 0.55), true, true);
                x += step;
            }
            while (x > 0)
            {
                var step = Math.Min(9 + random.NextDouble() * 24, x);
                if (x - step < 7) step = x;
                var depth = random.NextDouble() < 0.22 ? h * 1.35 : h * (0.6 + random.NextDouble() * 0.35);
                g.QuadraticBezierTo(new Point(x - step / 2, depth), new Point(x - step, edge), true, true);
                x -= step;
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(Snow, null, geometry);
    }

    private static Brush MakeSnow()
    {
        var brush = new LinearGradientBrush(Color.FromRgb(250, 253, 255), Color.FromRgb(176, 198, 218), 90);
        brush.Freeze();
        return brush;
    }
}
