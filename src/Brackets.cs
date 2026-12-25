using System.Windows;
using System.Windows.Media;

namespace FarmLog;

/// <summary>Светлые уголки по краям рамки, как у панелей и кнопок в игре.</summary>
public sealed class Brackets : FrameworkElement
{
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Brackets),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ArmProperty = DependencyProperty.Register(
        nameof(Arm), typeof(double), typeof(Brackets),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(Brackets),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brackets()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
    }

    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double Arm { get => (double)GetValue(ArmProperty); set => SetValue(ArmProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, t = Thickness;
        var a = Math.Min(Arm, Math.Min(w, h) / 2);
        if (a <= 0)
            return;
        foreach (var x in new[] { 0, w - a })
        foreach (var y in new[] { 0, h - t })
            dc.DrawRectangle(Stroke, null, new Rect(x, y, a, t));
        foreach (var x in new[] { 0, w - t })
        foreach (var y in new[] { 0, h - a })
            dc.DrawRectangle(Stroke, null, new Rect(x, y, t, a));
    }
}
