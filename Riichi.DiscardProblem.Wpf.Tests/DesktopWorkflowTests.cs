using System.IO;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NUnit.Framework;
using Riichi.Core;

namespace Riichi.DiscardProblem.Wpf.Tests;

internal sealed class DesktopWorkflowTests
{
    [Test, Apartment(ApartmentState.STA)]
    public void EveryTileHasDistinctPackagedArtwork()
    {
        var codes = "mps".SelectMany(suit => Enumerable.Range(0, 10).Select(rank => $"{rank}{suit}"))
            .Concat(Enumerable.Range(1, 7).Select(rank => $"{rank}z"));
        var images = new HashSet<string>();
        foreach (string code in codes)
        {
            var face = new TileFace(Tile.Parse(code, null));
            var bitmap = new FormatConvertedBitmap((BitmapSource)face.Source, PixelFormats.Bgra32, null, 0);
            int stride = bitmap.PixelWidth * 4;
            var pixels = new byte[stride * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, stride, 0);
            Assert.That(images.Add(Convert.ToHexString(SHA256.HashData(pixels))), Is.True, $"Duplicate artwork for {code}");
            Assert.That(AutomationProperties.GetName(face), Does.Contain(code));
        }
        Assert.That(images, Has.Count.EqualTo(37));
    }

    [TestCase(1d), TestCase(1.5d), Apartment(ApartmentState.STA)]
    public void TileFaceDrawsOneGrayPixelInsideEachEdge(double dpiScale)
    {
        var face = new TileFace(Tile.Parse("5z", null), 36);
        VisualTreeHelper.SetRootDpi(face, new DpiScale(dpiScale, dpiScale));
        var size = new Size(face.Width, face.Height);
        face.Measure(size);
        face.Arrange(new Rect(size));

        var bitmap = RenderAtDeviceDpi(face);
        int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
        const uint gray = 0xff808080;
        foreach (var (x, y, dx, dy) in new[] {
            (0, height / 2, 1, 0), (width - 1, height / 2, -1, 0),
            (width / 2, 0, 0, 1), (width / 2, height - 1, 0, -1) })
        {
            Assert.That(PixelAt(bitmap, x, y), Is.EqualTo(gray), $"Edge at ({x}, {y}) on {width} × {height}");
            Assert.That(PixelAt(bitmap, x + dx, y + dy), Is.Not.EqualTo(gray));
        }
        Assert.That(PixelAt(bitmap, 0, 0), Is.Zero, "The rounded corner should stay transparent.");
    }

    [Test, Apartment(ApartmentState.STA), NonParallelizable]
    public void EnterGradePracticeAndReopenThroughTheWindows()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("/Riichi.DiscardProblem.Wpf;component/Theme.xaml", UriKind.Relative) };
        var doc = new NotebookDocument();
        var window = new MainWindow { ShowActivated = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000 };
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.bin");
        try
        {
            window.ShowDocument(doc);
            window.Show();
            window.PracticeTab.IsChecked = true;
            Assert.That(window.Practice.Start.IsEnabled, Is.False);
            window.LibraryTab.IsChecked = true;
            RunDialog<ProblemEditor>(window, () => window.Library.Add(""), editor =>
            {
                CheckPreviewWhileTyping(editor);
                CheckCompactPreview(editor);
                editor.DoraInput.Clear();
                editor.HandInput.Text = Notation.ExampleHand;
                Assert.That(editor.Preview.Visibility, Is.EqualTo(Visibility.Visible));
                Click(editor.AddButton);
            });
            Assert.That(window.Library.ProblemList.Items.Count, Is.EqualTo(1));
            Assert.That(window.SaveState.Text, Is.EqualTo("有未保存的更改"));
            RunDialog<AnswerEditor>(window, () => Click(window.Library.EditAnswer), editor =>
            {
                var ranks = editor.Choices.Children.OfType<StackPanel>().SelectMany(row => row.Children.OfType<ComboBox>());
                ranks.Single(box => AutomationProperties.GetName(box) == "五万的评级").SelectedItem = "A";
                editor.Explanation.Text = "保留赤五。";
                Click(FindButton(editor, "保存答案"));
            });
            window.Library.Search.Text = "没有匹配";
            Assert.That(window.Library.ProblemList.Items, Is.Empty);
            Click(window.Library.ClearButton);
            Assert.That(window.Library.ProblemList.Items.Count, Is.EqualTo(1));
            window.PracticeTab.IsChecked = true;
            Assert.That(window.Practice.Visibility, Is.EqualTo(Visibility.Visible));
            Click(window.Practice.Start);
            Assert.That(window.Practice.Feedback.Visibility, Is.EqualTo(Visibility.Collapsed));
            Assert.That(window.Practice.Submit.IsEnabled, Is.False);
            CheckTileSpacing(window.Practice.Board.ConcealedTiles);
            Click(FindButton(window.Practice.Board.ConcealedTiles, "切赤五万（0m）"));
            Click(window.Practice.Submit);
            Assert.That(window.Practice.Prompt.Text, Is.EqualTo("回答错误"));
            Assert.That(window.Practice.Explanation.Text, Is.EqualTo("保留赤五。"));
            Click(window.Practice.Next);
            Assert.That(window.Practice.Result.Text, Does.Contain("答错 1 题"));
            window.LibraryTab.IsChecked = true;
            Assert.That(window.Library.History.Text, Does.Contain("错 1 次"));

            doc.Save(path);
            window.ShowDocument(NotebookDocument.Open(path));
            Assert.That(window.SaveState.Text, Is.EqualTo("已保存"));
            window.PracticeTab.IsChecked = true;
            window.Practice.MistakesMode.IsChecked = true;
            Click(window.Practice.Start);
            Click(FindButton(window.Practice.Board.ConcealedTiles, "切五万（5m）"));
            Click(window.Practice.Submit);
            Assert.That(window.Practice.Prompt.Text, Is.EqualTo("回答正确"));
        }
        finally
        {
            window.ShowDocument(new());
            window.Close();
            app.Shutdown();
            File.Delete(path);
        }
    }

    private static void CheckPreviewWhileTyping(ProblemEditor editor)
    {
        var preview = editor.Preview;
        editor.HandInput.Text = "123m";
        Assert.That(editor.AddButton.IsEnabled, Is.False);
        CheckTileSpacing(preview.ConcealedTiles);
        editor.HandInput.Text += "45";
        Assert.That(preview.Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(preview.ConcealedTiles.Children.Count, Is.EqualTo(3));
        editor.HandInput.Text += "p";
        Assert.That(preview.ConcealedTiles.Children.Count, Is.EqualTo(5));

        editor.HandInput.Text = Notation.ExampleHand;
        Assert.That(editor.AddButton.IsEnabled, Is.True);
        var lastFaces = Descendants(preview).OfType<TileFace>().Select(AutomationProperties.GetName).ToArray();
        editor.HandInput.Text = Notation.ExampleHand[..^1]; // The draw is missing its suit.
        Assert.That(preview.Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(Descendants(preview).OfType<TileFace>().Select(AutomationProperties.GetName), Is.EqualTo(lastFaces));
        Assert.That(editor.Feedback.Visibility, Is.EqualTo(Visibility.Visible));
        Assert.That(editor.AddButton.IsEnabled, Is.False);

        foreach (string blank in new[] { "", "   " })
        {
            editor.HandInput.Text = "7z";
            editor.HandInput.Text = blank;
            Assert.That(preview.Visibility, Is.EqualTo(Visibility.Collapsed));
            Assert.That(Descendants(preview).OfType<TileFace>(), Is.Empty);
            editor.HandInput.Text = "7";
            Assert.That(editor.EmptyPreview.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(preview.Visibility, Is.EqualTo(Visibility.Collapsed));
        }
    }

    private static void CheckCompactPreview(ProblemEditor editor)
    {
        editor.Width = editor.MinWidth;
        editor.Height = editor.MinHeight;
        var preview = editor.Preview;
        editor.HandInput.Text = Notation.ExampleHand;
        editor.UpdateLayout();
        Assert.That(preview.ConcealedStrip.ActualWidth, Is.LessThan(preview.ConcealedTiles.ActualWidth));
        var strip = RenderAtDeviceDpi(preview.ConcealedStrip);
        Assert.That(PixelAt(strip, 0, strip.PixelHeight / 2), Is.EqualTo(0xff808080u));

        editor.HandInput.Text = "1m[2222m][3333p-][4444s][555z=5z];7z";
        editor.DoraInput.Text = "1z 2z 3z 4z 6z";
        editor.UpdateLayout();
        Assert.That(editor.AddButton.IsEnabled, Is.True);
        CheckTileSpacing(preview.DoraTiles);
        CheckTileSpacing((Panel)preview.HandGroups.Children[1]);
        Point previewTop = preview.TranslatePoint(new Point(), editor);
        Point inputTop = editor.HandInput.TranslatePoint(new Point(), editor);
        Assert.That(previewTop.Y + preview.ActualHeight, Is.LessThanOrEqualTo(inputTop.Y));
        Assert.That(editor.HandInput.ActualHeight + inputTop.Y, Is.LessThan(editor.AddButton.TranslatePoint(new Point(), editor).Y));
        var tiles = Descendants(preview).OfType<TileFace>().ToArray();
        Assert.That(tiles, Has.Length.EqualTo(23)); // Eighteen physical tiles and five indicators.
        var bounds = new Rect(preview.RenderSize);
        foreach (var tile in tiles)
            Assert.That(bounds.Contains(tile.TransformToAncestor(preview).TransformBounds(new Rect(tile.RenderSize))), Is.True, tile.ToolTip?.ToString());

        editor.SettingsScroll.ScrollToBottom();
        editor.UpdateLayout();
        Assert.That(editor.SettingsScroll.VerticalOffset, Is.GreaterThan(0));
        editor.HandInput.Text = editor.HandInput.Text.Replace(";7z", ";6z");
        editor.UpdateLayout();
        Assert.That(editor.Draft.Hand.DrawnTile, Is.EqualTo(Tile.Parse("6z", null)));
        Assert.That(preview.TranslatePoint(new Point(), editor), Is.EqualTo(previewTop));
        Assert.That(editor.HandInput.TranslatePoint(new Point(), editor), Is.EqualTo(inputTop));
    }

    private static RenderTargetBitmap RenderAtDeviceDpi(FrameworkElement element)
    {
        var dpi = VisualTreeHelper.GetDpi(element);
        var bitmap = new RenderTargetBitmap((int)Math.Round(element.ActualWidth * dpi.DpiScaleX),
            (int)Math.Round(element.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(element);
        return bitmap;
    }

    private static uint PixelAt(BitmapSource bitmap, int x, int y)
    {
        var pixel = new uint[1];
        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, sizeof(uint), 0);
        return pixel[0];
    }

    private static void CheckTileSpacing(Panel row)
    {
        row.UpdateLayout();
        var tiles = Descendants(row).OfType<TileFace>().Take(2).ToArray();
        Assert.That(tiles, Has.Length.EqualTo(2));
        Assert.That(tiles[0].ActualWidth, Is.Positive);
        Assert.That(tiles[1].TranslatePoint(new Point(), tiles[0]).X, Is.EqualTo(tiles[0].ActualWidth).Within(0.01));
    }

    private static void Click(Button button)
    {
        Assert.That(button.IsEnabled, Is.True);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
    }

    private static Button FindButton(DependencyObject root, string name) =>
        Descendants(root).OfType<Button>().Single(b => Equals(b.Content, name) || AutomationProperties.GetName(b) == name);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    private static void RunDialog<T>(Window owner, Action open, Action<T> edit) where T : Window
    {
        ExceptionDispatchInfo? failure = null;
        owner.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var dialog = owner.OwnedWindows.OfType<T>().Single();
            try { edit(dialog); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }));
        open();
        failure?.Throw();
    }
}
