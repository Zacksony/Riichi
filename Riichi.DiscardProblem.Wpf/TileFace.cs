using System.Collections.Concurrent;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf;

internal sealed class TileFace : Image
{
    private static readonly ConcurrentDictionary<Tile, BitmapSource> Faces = new();

    internal TileFace(Tile tile, double width = 39)
    {
        Source = Faces.GetOrAdd(tile, LoadFace);
        Width = width;
        Height = width * Source.Height / Source.Width;
        ToolTip = $"{Notation.TileName(tile)} · {tile}";
        AutomationProperties.SetName(this, (string)ToolTip);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    private static BitmapSource LoadFace(Tile tile)
    {
        var uri = new Uri($"pack://application:,,,/Riichi.DiscardProblem.Wpf;component/Assets/Tiles/{tile}.png");
        var face = BitmapFrame.Create(uri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        face.Freeze();
        return face;
    }
}
