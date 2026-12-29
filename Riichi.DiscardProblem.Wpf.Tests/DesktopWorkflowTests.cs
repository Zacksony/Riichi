using System.IO;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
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
        var artwork = new Image { Source = face.Source, Width = face.Width, Height = face.Height };
        RenderOptions.SetBitmapScalingMode(artwork, BitmapScalingMode.HighQuality);
        var size = new Size(face.Width, face.Height);
        foreach (var image in new[] { artwork, face })
        {
            VisualTreeHelper.SetRootDpi(image, new DpiScale(dpiScale, dpiScale));
            image.Measure(size);
            image.Arrange(new Rect(size));
        }

        var bitmap = RenderAtDeviceDpi(face);
        var original = RenderAtDeviceDpi(artwork);
        int width = bitmap.PixelWidth, height = bitmap.PixelHeight;
        foreach (var (x, y, dx, dy) in new[] {
            (0, height / 2, 1, 0), (width - 1, height / 2, -1, 0),
            (width / 2, 0, 0, 1), (width / 2, height - 1, 0, -1) })
        {
            AssertBorderShade(PixelAt(bitmap, x, y), PixelAt(original, x, y));
            Assert.That(PixelAt(bitmap, x + dx, y + dy), Is.EqualTo(PixelAt(original, x + dx, y + dy)));
        }
        Assert.That(PixelAt(bitmap, 0, 0), Is.Zero, "The rounded corner should stay transparent.");
    }

    [Test, Apartment(ApartmentState.STA), NonParallelizable]
    public void EnterGradePracticeAndReopenThroughTheWindows()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("/Riichi.DiscardProblem.Wpf;component/Theme.xaml", UriKind.Relative) };
        var doc = new NotebookDocument();
        var directory = Directory.CreateTempSubdirectory("riichi-notebook-ui-");
        MainWindow CreateWindow() => new(directory.FullName) { ShowActivated = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -16000, Top = -16000 };
        var window = CreateWindow();
        string path = Path.Combine(directory.FullName, "练习 题库.bin");
        try
        {
            Assert.That(window.FileName.Text, Is.EqualTo("未命名错题本"));
            window.ShowDocument(doc);
            window.Show();
            window.PracticeTab.IsChecked = true;
            Assert.That(window.Practice.Start.IsEnabled, Is.False);
            Assert.That(window.Practice.Finish.Visibility, Is.EqualTo(Visibility.Collapsed));
            window.LibraryTab.IsChecked = true;
            RunDialog<ProblemEditor>(window, () => window.Library.Add(""), editor =>
            {
                CheckPreviewWhileTyping(editor);
                CheckCompactPreview(editor);
                editor.DoraInput.Clear();
                editor.HandInput.Text = Notation.ExampleHand;
                Assert.That(editor.Preview.Visibility, Is.EqualTo(Visibility.Visible));
                Grade(editor.Answer, "五万").SelectedItem = "A";
                Grade(editor.Answer, "赤五万").SelectedItem = "B";
                editor.Answer.Explanation.Text = "保留0m。";
                editor.HandInput.Text = Notation.ExampleHand[..^1];
                Assert.That(editor.AddButton.IsEnabled, Is.False);
                editor.HandInput.Text = "7z";
                Assert.That(editor.Answer.Choices.Children.Count, Is.EqualTo(1));
                editor.HandInput.Text = Notation.ExampleHand;
                Assert.That(Grade(editor.Answer, "五万").SelectedItem, Is.EqualTo("A"));
                editor.Honba.Text = "2";
                editor.DoraInput.Text = "6z 1m";
                Click(editor.AddButton);
            });
            Assert.That(window.Library.ProblemList.Items.Count, Is.EqualTo(1));
            Assert.That(window.SaveState.Text, Is.EqualTo("有未保存的更改"));
            Assert.That(doc.Entries().Single().BestDiscards, Is.EqualTo(new[] { Tile.Parse("5m", null) }));
            Assert.That(doc.Entries().Single().Answer!.DetailedExplanation, Is.EqualTo("保留0m。"));
            RunDialog<AnswerEditor>(window, () => Click(window.Library.EditAnswer), editor =>
            {
                Assert.That(Grade(editor.Answer, "赤五万").SelectedItem, Is.EqualTo("B"));
                Grade(editor.Answer, "五万").SelectedItem = "S";
                Grade(editor.Answer, "中").SelectedItem = "S";
                Grade(editor.Answer, "三万").SelectedItem = "A";
                Grade(editor.Answer, "四万").SelectedItem = "C";
                Grade(editor.Answer, "六万").SelectedItem = "D";
                Click(FindButton(editor, "保存答案"));
            });
            string[] rankedTiles = ["五万 · 5m", "中 · 7z", "三万 · 3m", "赤五万 · 0m", "四万 · 4m", "六万 · 6m"];
            Assert.That(InlineFaces(window.Library.RankText), Is.EqualTo(rankedTiles));
            Assert.That(InlineFaces(window.Library.Explanation), Is.EqualTo(new[] { "赤五万 · 0m" }));
            CheckRankColors(window.Library.RankText);
            window.Library.Search.Text = "没有匹配";
            Assert.That(window.Library.ProblemList.Items, Is.Empty);
            Click(window.Library.ClearButton);
            Assert.That(window.Library.ProblemList.Items.Count, Is.EqualTo(1));
            window.PracticeTab.IsChecked = true;
            Assert.That(window.Practice.Visibility, Is.EqualTo(Visibility.Visible));
            Click(window.Practice.Start);
            Assert.That(window.Practice.Feedback.Visibility, Is.EqualTo(Visibility.Collapsed));
            Assert.That(window.Practice.Submit.IsEnabled, Is.False);
            window.UpdateLayout();
            var header = (DockPanel)window.Practice.Finish.Parent;
            Assert.That(header.Children.OfType<TextBlock>().Single().Text, Is.EqualTo("刷题练习"));
            Assert.That(window.Practice.Finish.TranslatePoint(new Point(window.Practice.Finish.ActualWidth, 0), header).X,
                Is.EqualTo(header.ActualWidth).Within(1));
            CheckTileSpacing(window.Practice.Board.ConcealedTiles);
            CheckSingleSelection(window.Practice.Board);
            Select(FindDiscard(window.Practice.Board, "切赤五万（0m）"));
            Assert.That(InlineFaces(window.Practice.ChoiceText), Is.EqualTo(new[] { "赤五万 · 0m" }));
            Click(window.Practice.Submit);
            Assert.That(window.Practice.Prompt.Text, Is.EqualTo("回答错误"));
            Assert.That(InlineFaces(window.Practice.ChoiceText), Is.EqualTo(new[] { "赤五万 · 0m" }));
            Assert.That(InlineFaces(window.Practice.Ranks), Is.EqualTo(rankedTiles));
            CheckRankColors(window.Practice.Ranks);
            Assert.That(InlineFaces(window.Practice.Explanation), Is.EqualTo(new[] { "赤五万 · 0m" }));
            Click(window.Practice.Next);
            Assert.That(window.Practice.Result.Text, Does.Contain("答错 1 题"));
            Assert.That(window.Practice.Finish.Visibility, Is.EqualTo(Visibility.Collapsed));
            window.LibraryTab.IsChecked = true;
            Assert.That(window.Library.History.Text, Does.Contain("错 1 次"));

            var before = doc.Entries().Single();
            RunDialog<ProblemEditor>(window, () => Click(window.Library.EditProblem), editor =>
            {
                Assert.That(editor.HandInput.Text, Is.EqualTo(before.HandText));
                Assert.That(editor.Honba.Text, Is.EqualTo("2"));
                Assert.That(editor.DoraInput.Text, Is.EqualTo("6z 1m"));
                Assert.That(Grade(editor.Answer, "中").SelectedItem, Is.EqualTo("S"));
                Grade(editor.Answer, "二万").SelectedItem = "D";
                editor.HandInput.Text = "334560m345p678s7z;7z";
                editor.Turn.Text = "9";
                Click(editor.AddButton);
            });
            var edited = doc.Entries().Single();
            Assert.That(edited.Problem, Is.Not.EqualTo(before.Problem));
            Assert.That(edited.Problem.GlobalGameState.TurnNumber, Is.EqualTo(9));
            Assert.That(edited.Answer!.RanksByTile.ContainsKey(Tile.Parse("2m", null)), Is.False);
            Assert.That(edited.Metadata.CreateTimeUtc, Is.EqualTo(before.Metadata.CreateTimeUtc));
            Assert.That((edited.Metadata.AttemptCount, edited.Metadata.MistakeCount), Is.EqualTo((1u, 1u)));
            RunDialog<ProblemEditor>(window, () => Click(window.Library.EditProblem), editor =>
            {
                editor.Honba.Text = "99";
                editor.Answer.Explanation.Text = "未保存的修改";
                editor.Close();
            });
            Assert.That(doc.Entries().Single().Problem, Is.EqualTo(edited.Problem));
            Assert.That(doc.Entries().Single().Answer!.DetailedExplanation, Is.EqualTo("保留0m。"));
            doc.Save(path);
            ApplicationCommands.Save.Execute(null, window);
            ApplicationCommands.New.Execute(null, window);
            Assert.That(window.FileName.Text, Is.EqualTo("未命名错题本"));
            window.Close();
            window = CreateWindow();
            window.Show();
            Assert.That(window.FileName.Text, Is.EqualTo(path));
            Assert.That(window.SaveState.Text, Is.EqualTo("已保存"));
            Assert.That(window.Library.History.Text, Does.Contain("错 1 次"));
            window.PracticeTab.IsChecked = true;
            window.Practice.MistakesMode.IsChecked = true;
            Click(window.Practice.Start);
            CheckSingleSelection(window.Practice.Board); // One of the two identical tiles is now the draw.
            Select(FindDiscard(window.Practice.Board, "切五万（5m）"));
            Click(window.Practice.Submit);
            Assert.That(window.Practice.Prompt.Text, Is.EqualTo("回答正确"));
            Click(window.Practice.Finish);
            Assert.That(window.Practice.Result.Text, Does.Contain("答对 1 题"));
            CheckUnansweredAndDuplicateEdits(window);
            CheckListWheelScrolling(window);
            File.Delete(path);
            var missing = CreateWindow();
            Assert.That(missing.FileName.Text, Is.EqualTo("未命名错题本"));
            Assert.That(missing.SaveState.Text, Does.Contain("无法打开上次的错题本"));
            Assert.That(missing.Library.ProblemList.Items, Is.Empty);
            missing.Close();
        }
        finally
        {
            window.ShowDocument(new());
            window.Close();
            app.Shutdown();
            directory.Delete(recursive: true);
        }
    }

    private static void CheckListWheelScrolling(MainWindow window)
    {
        var document = new NotebookDocument();
        for (int turn = 0; turn < 30; turn++)
            document.TryAdd(new(GlobalGameState.Create([], Wind.East, Wind.East, 1, turn), Notation.Example.Hand));
        window.ShowDocument(document);
        window.UpdateLayout();

        var list = window.Library.ProblemList;
        var first = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0);
        var panel = (VirtualizingStackPanel)VisualTreeHelper.GetParent(first);
        var scroll = panel.ScrollOwner;
        var selected = list.SelectedItem;
        Assert.That(scroll.ExtentHeight, Is.EqualTo(list.Items.Count));
        Assert.That(scroll.ScrollableHeight, Is.GreaterThan(3));

        void CheckWheel(int delta, double expectedOffset)
        {
            var row = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex((int)scroll.VerticalOffset);
            var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
            row.RaiseEvent(wheel);
            if (!wheel.Handled)
            {
                wheel.RoutedEvent = Mouse.MouseWheelEvent;
                row.RaiseEvent(wheel);
            }
            window.UpdateLayout();
            Assert.That(scroll.VerticalOffset, Is.EqualTo(expectedOffset), $"Wheel delta {delta}");
        }

        CheckWheel(120, 0);
        CheckWheel(60, 0);
        CheckWheel(-120, 1);
        CheckWheel(-60, 1);
        CheckWheel(-60, 2);
        CheckWheel(120, 1);
        CheckWheel(-240, 3);
        scroll.ScrollToBottom();
        window.UpdateLayout();
        CheckWheel(-120, scroll.ScrollableHeight);
        CheckWheel(120, scroll.ScrollableHeight - 1);
        Assert.That(list.SelectedItem, Is.SameAs(selected));
    }

    private static void CheckUnansweredAndDuplicateEdits(MainWindow window)
    {
        var document = new NotebookDocument();
        document.SetAnswer(Notation.Example, new(new Dictionary<Tile, DiscardRank> { [Tile.Parse("1z", null)] = DiscardRank.C }, "先看05p。"));
        window.ShowDocument(document);
        Assert.That(InlineFaces(window.Library.RankText), Is.EqualTo(new[] { "东 · 1z" }));
        Assert.That(AutomationProperties.GetName(window.Library.RankText), Does.Contain("不可切牌的评级（练习时忽略）  C  1z"));
        Assert.That(InlineFaces(window.Library.Explanation), Is.EqualTo(new[] { "赤五筒 · 0p", "五筒 · 5p" }));
        RunDialog<ProblemEditor>(window, () => window.Library.Add(Notation.ExampleHand), editor =>
        {
            Assert.That(editor.AddButton.IsEnabled, Is.False);
            editor.Honba.Text = "1";
            Click(editor.AddButton);
        });
        var selected = (ProblemEntry)window.Library.ProblemList.SelectedItem;
        Assert.That(selected.Answer, Is.Null);
        Assert.That(InlineFaces(window.Library.RankText), Is.Empty);
        Assert.That(InlineFaces(window.Library.Explanation), Is.Empty);
        Assert.That(AutomationProperties.GetName(window.Library.RankText), Does.StartWith("尚未设置切牌评级").And.Not.Contain("1z"));
        Assert.That(selected.Problem.GlobalGameState.Honba, Is.EqualTo(1));
        RunDialog<ProblemEditor>(window, () => Click(window.Library.EditProblem), editor =>
        {
            editor.Honba.Text = "0";
            Assert.That(editor.AddButton.IsEnabled, Is.False);
            Assert.That(editor.Feedback.Text, Does.Contain("已有相同手牌与局况"));
            editor.Close();
        });
        Assert.That(document.Notebook.EnumerateProblems(), Is.EquivalentTo(new[] { Notation.Example, selected.Problem }));
    }

    private static ComboBox Grade(AnswerFields fields, string tileName) =>
        Descendants(fields.Choices).OfType<ComboBox>().Single(box => AutomationProperties.GetName(box) == $"{tileName}的评级");

    private static string[] InlineFaces(TileTextBlock block) => block.Inlines.OfType<InlineUIContainer>()
        .Select(inline => AutomationProperties.GetName((TileFace)inline.Child)).ToArray();

    private static void CheckRankColors(TextBlock block)
    {
        var colors = block.Inlines.OfType<Run>()
            .Where(run => run.ReadLocalValue(TextElement.ForegroundProperty) != DependencyProperty.UnsetValue)
            .Select(run => (run.Text, ((SolidColorBrush)run.Foreground).Color.ToString()));
        Assert.That(colors, Is.EqualTo(new[] {
            ("S", "#FF8DD9AF"), ("A", "#FFB9DE64"), ("B", "#FFF5D65A"), ("C", "#FFFFA04D"), ("D", "#FFFF7373") }));
    }

    private static void CheckSingleSelection(HandBoard board)
    {
        var choices = Descendants(board.ConcealedTiles).OfType<RadioButton>().ToArray();
        var copies = choices.Where(choice => AutomationProperties.GetName(choice) == "切中（7z）").ToArray();
        Assert.That(copies, Has.Length.EqualTo(2));
        foreach (var copy in copies)
        {
            Select(copy);
            Assert.That(choices.Where(choice => choice.IsChecked == true), Is.EqualTo(new[] { copy }));
        }
    }

    private static RadioButton FindDiscard(HandBoard board, string name) =>
        Descendants(board.ConcealedTiles).OfType<RadioButton>().Single(choice => AutomationProperties.GetName(choice) == name);

    private static void Select(RadioButton choice) =>
        ((ISelectionItemProvider)new RadioButtonAutomationPeer(choice)).Select();

    [Test, Apartment(ApartmentState.STA)]
    public void ExplanationKeepsTextAndRendersMpszGroupsInWrittenOrder()
    {
        const string text = "留05p21s，切1z。\n0z、9z、x2m、3ms";
        var block = new TileTextBlock();
        block.SetTileText(text);
        Assert.That(InlineFaces(block), Is.EqualTo(new[] { "赤五筒 · 0p", "五筒 · 5p", "二索 · 2s", "一索 · 1s", "东 · 1z" }));
        Assert.That(string.Concat(block.Inlines.OfType<Run>().Select(run => run.Text)), Is.EqualTo("留，切。\n0z、9z、x2m、3ms"));
        Assert.That(AutomationProperties.GetName(block), Is.EqualTo(text));
        block.SetTileText("请选择切牌。");
        Assert.That(InlineFaces(block), Is.Empty);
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
        AssertBorderShade(PixelAt(strip, 0, strip.PixelHeight / 2), PixelAt(strip, 1, strip.PixelHeight / 2));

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

    private static void AssertBorderShade(uint edge, uint artwork)
    {
        // The border overlays black at alpha 64 on the tile's existing background.
        for (int shift = 0; shift < 24; shift += 8)
            Assert.That((byte)(edge >> shift), Is.EqualTo((byte)(artwork >> shift) * (191d / 255)).Within(3));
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
