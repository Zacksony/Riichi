using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal sealed class TileFace : Image
{
    private static readonly ConcurrentDictionary<Tile, BitmapSource> Faces = new();
    // The tile front has a corner radius of about 26 pixels at its native width of 192.
    private const double CornerRadiusRatio = 26.0 / 192;

    internal static readonly DependencyProperty ViewScaleProperty = DependencyProperty.RegisterAttached(
        "ViewScale", typeof(double), typeof(TileFace),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public TileFace() => RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

    internal TileFace(Tile tile, double width = 39) : this()
    {
        Source = Faces.GetOrAdd(tile, LoadFace);
        Width = width;
        Height = width * Source.Height / Source.Width;
        ToolTip = $"{Notation.TileName(tile)} · {tile}";
        AutomationProperties.SetName(this, (string)ToolTip);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (Source is null)
            return;

        var bounds = new Rect(RenderSize);
        double radius = bounds.Width * CornerRadiusRatio;
        var dpi = VisualTreeHelper.GetDpi(this);
        double scale = (double)GetValue(ViewScaleProperty);
        double pixelX = 1 / (dpi.DpiScaleX * scale);
        double pixelY = 1 / (dpi.DpiScaleY * scale);
        var inner = Rect.Inflate(bounds, -pixelX, -pixelY);
        var border = new GeometryGroup { FillRule = FillRule.EvenOdd };
        border.Children.Add(new RectangleGeometry(bounds, radius, radius));
        if (!inner.IsEmpty)
            border.Children.Add(new RectangleGeometry(inner, Math.Max(0, radius - pixelX), Math.Max(0, radius - pixelY)));
        border.Freeze();
        drawingContext.DrawGeometry(new SolidColorBrush(Color.FromArgb(64, 0, 0, 0)), null, border);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }

    private static BitmapSource LoadFace(Tile tile)
    {
        var uri = new Uri($"pack://application:,,,/Riichi.DiscardProblem.Wpf;component/Assets/Tiles/{tile}.png");
        var face = BitmapFrame.Create(uri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        face.Freeze();
        return face;
    }
}
