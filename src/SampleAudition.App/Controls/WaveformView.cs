using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SampleAudition.Core.Waveform;

namespace SampleAudition.App.Controls;

/// <summary>
/// Draws a waveform with a playhead. The part already played is drawn in <see cref="PlayedBrush"/>.
/// Clicking raises <see cref="SeekRequested"/> with the clicked position as a 0–1 fraction.
/// </summary>
public sealed class WaveformView : FrameworkElement
{
    public static readonly DependencyProperty PeaksProperty = DependencyProperty.Register(
        nameof(Peaks), typeof(WaveformPeaks), typeof(WaveformView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((WaveformView)d)._geometry = null));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(WaveformView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsPlayingProperty = DependencyProperty.Register(
        nameof(IsPlaying), typeof(bool), typeof(WaveformView),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty WaveBrushProperty = DependencyProperty.Register(
        nameof(WaveBrush), typeof(Brush), typeof(WaveformView),
        new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PlayedBrushProperty = DependencyProperty.Register(
        nameof(PlayedBrush), typeof(Brush), typeof(WaveformView),
        new FrameworkPropertyMetadata(Brushes.LightSkyBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PlayheadBrushProperty = DependencyProperty.Register(
        nameof(PlayheadBrush), typeof(Brush), typeof(WaveformView),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    private Geometry? _geometry;
    private Size _geometrySize;

    public WaveformView()
    {
        Cursor = Cursors.Hand;
        ClipToBounds = true;
    }

    public WaveformPeaks? Peaks
    {
        get => (WaveformPeaks?)GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public bool IsPlaying
    {
        get => (bool)GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public Brush WaveBrush
    {
        get => (Brush)GetValue(WaveBrushProperty);
        set => SetValue(WaveBrushProperty, value);
    }

    public Brush PlayedBrush
    {
        get => (Brush)GetValue(PlayedBrushProperty);
        set => SetValue(PlayedBrushProperty, value);
    }

    public Brush PlayheadBrush
    {
        get => (Brush)GetValue(PlayheadBrushProperty);
        set => SetValue(PlayheadBrushProperty, value);
    }

    public event EventHandler<double>? SeekRequested;

    protected override void OnRender(DrawingContext dc)
    {
        var size = new Size(ActualWidth, ActualHeight);
        // Transparent background so the whole area receives clicks.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(size));
        if (Peaks is not { BucketCount: > 0 } peaks || size.Width < 1 || size.Height < 1) return;

        if (_geometry is null || _geometrySize != size)
        {
            _geometry = BuildGeometry(peaks, size);
            _geometrySize = size;
        }

        dc.DrawGeometry(WaveBrush, null, _geometry);

        if (IsPlaying)
        {
            double x = Math.Clamp(Progress, 0, 1) * size.Width;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, x, size.Height)));
            dc.DrawGeometry(PlayedBrush, null, _geometry);
            dc.Pop();
            dc.DrawRectangle(PlayheadBrush, null, new Rect(Math.Max(0, x - 1), 0, 2, size.Height));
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
            ctx.BeginFigure(new Point(0, mid), isFilled: true, isClosed: true);
            foreach (var p in top)
            {
                ctx.LineTo(p, isStroked: false, isSmoothJoin: false);
                ctx.LineTo(new Point(p.X + 1, p.Y), isStroked: false, isSmoothJoin: false);
            }
            for (int i = bottom.Length - 1; i >= 0; i--)
            {
                ctx.LineTo(bottom[i], isStroked: false, isSmoothJoin: false);
                ctx.LineTo(new Point(bottom[i].X - 1, bottom[i].Y), isStroked: false, isSmoothJoin: false);
            }
        }
        geometry.Freeze();
        return geometry;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Peaks is null || ActualWidth <= 0) return;
        SeekRequested?.Invoke(this, Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1));
        e.Handled = true;
    }
}
