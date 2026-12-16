using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SampleAudition.Core.Waveform;

namespace SampleAudition.Desktop.Controls;

/// <summary>
/// Draws a waveform with a playhead. The part already played is drawn in <see cref="PlayedBrush"/>.
/// Clicking raises <see cref="SeekRequested"/> with the clicked position as a 0–1 fraction.
/// </summary>
public sealed class WaveformView : Control
{
    public static readonly StyledProperty<WaveformPeaks?> PeaksProperty =
        AvaloniaProperty.Register<WaveformView, WaveformPeaks?>(nameof(Peaks));

    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<WaveformView, double>(nameof(Progress));

    public static readonly StyledProperty<bool> IsPlayingProperty =
        AvaloniaProperty.Register<WaveformView, bool>(nameof(IsPlaying));

    public static readonly StyledProperty<IBrush> WaveBrushProperty =
        AvaloniaProperty.Register<WaveformView, IBrush>(nameof(WaveBrush), Brushes.SteelBlue);

    public static readonly StyledProperty<IBrush> PlayedBrushProperty =
        AvaloniaProperty.Register<WaveformView, IBrush>(nameof(PlayedBrush), Brushes.LightSkyBlue);

    public static readonly StyledProperty<IBrush> PlayheadBrushProperty =
        AvaloniaProperty.Register<WaveformView, IBrush>(nameof(PlayheadBrush), Brushes.White);

    private Geometry? _geometry;
    private Size _geometrySize;

    static WaveformView()
    {
        AffectsRender<WaveformView>(PeaksProperty, ProgressProperty, IsPlayingProperty,
            WaveBrushProperty, PlayedBrushProperty, PlayheadBrushProperty);
    }

    public WaveformView()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        ClipToBounds = true;
    }

    public WaveformPeaks? Peaks
    {
        get => GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public bool IsPlaying
    {
        get => GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public IBrush WaveBrush
    {
        get => GetValue(WaveBrushProperty);
        set => SetValue(WaveBrushProperty, value);
    }

    public IBrush PlayedBrush
    {
        get => GetValue(PlayedBrushProperty);
        set => SetValue(PlayedBrushProperty, value);
    }

    public IBrush PlayheadBrush
    {
        get => GetValue(PlayheadBrushProperty);
        set => SetValue(PlayheadBrushProperty, value);
    }

    public event EventHandler<double>? SeekRequested;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PeaksProperty) _geometry = null;
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        // Transparent background so the whole area receives clicks.
        context.FillRectangle(Brushes.Transparent, new Rect(size));
        if (Peaks is not { BucketCount: > 0 } peaks || size.Width < 1 || size.Height < 1) return;

        if (_geometry is null || _geometrySize != size)
        {
            _geometry = BuildGeometry(peaks, size);
            _geometrySize = size;
        }

        context.DrawGeometry(WaveBrush, null, _geometry);

        if (IsPlaying)
        {
            double x = Math.Clamp(Progress, 0, 1) * size.Width;
            using (context.PushClip(new Rect(0, 0, x, size.Height)))
            {
                context.DrawGeometry(PlayedBrush, null, _geometry);
            }
            context.FillRectangle(PlayheadBrush, new Rect(Math.Max(0, x - 1), 0, 2, size.Height));
        }
    }

    /// <summary>One column per pixel: the top edge traces maxima left to right, the bottom edge minima back.</summary>
    private static Geometry BuildGeometry(WaveformPeaks peaks, Size size)
    {
        int columns = Math.Max(1, (int)size.Width);
        double mid = size.Height / 2;
        double scale = mid * 0.95;
        var top = new Point[columns];
        var bottom = new Point[columns];

        for (int x = 0; x < columns; x++)
        {
            int start = (int)((long)x * peaks.BucketCount / columns);
            int end = Math.Max(start + 1, (int)((long)(x + 1) * peaks.BucketCount / columns));
            float min = float.MaxValue, max = float.MinValue;
            for (int b = start; b < end && b < peaks.BucketCount; b++)
            {
                min = Math.Min(min, peaks.Min[b]);
                max = Math.Max(max, peaks.Max[b]);
            }

            double yTop = mid - max * scale;
            double yBottom = mid - min * scale;
            // Keep silence visible as a thin line.
            if (yBottom - yTop < 1)
            {
                yTop -= 0.5;
                yBottom += 0.5;
            }
            top[x] = new Point(x, yTop);
            bottom[x] = new Point(x + 1, yBottom);
        }

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(0, mid), isFilled: true);
            foreach (var p in top)
            {
                ctx.LineTo(p);
                ctx.LineTo(new Point(p.X + 1, p.Y));
            }
            for (int i = bottom.Length - 1; i >= 0; i--)
            {
                ctx.LineTo(bottom[i]);
                ctx.LineTo(new Point(bottom[i].X - 1, bottom[i].Y));
            }
            ctx.EndFigure(isClosed: true);
        }
        return geometry;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Peaks is null || Bounds.Width <= 0 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        SeekRequested?.Invoke(this, Math.Clamp(e.GetPosition(this).X / Bounds.Width, 0, 1));
        e.Handled = true;
    }
}
