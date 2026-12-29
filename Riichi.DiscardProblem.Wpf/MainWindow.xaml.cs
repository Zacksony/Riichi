using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace Riichi.DiscardProblem.Wpf;

/// <summary>Hosts the problem library, practice sessions, and notebook file commands.</summary>
public partial class MainWindow : Window
{
    private const string BinFilter = "何切错题本 (*.bin)|*.bin";
    private readonly NotebookFiles _files;
    private NotebookDocument _document;
    private bool _libraryNeedsRefresh;

    /// <summary>Reopens the last notebook or starts with an empty one.</summary>
    public MainWindow() : this(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) { }

    internal MainWindow(string localAppData)
    {
        _files = new NotebookFiles(localAppData);
        _document = _files.Restore();
        InitializeComponent();
        Library.NotebookEdited += (original, replacement) =>
        {
            Practice.RefreshLibrary(original, replacement);
            UpdateFileStatus();
        };
        Practice.AttemptRecorded += () =>
        {
            _libraryNeedsRefresh = true;
            UpdateFileStatus();
        };
        Practice.LibraryRequested += () => LibraryTab.IsChecked = true;
        ShowDocument(_document);
        if (_files.LastPath is not null && _document.FilePath is null)
            SaveState.Text = "无法打开上次的错题本，已新建空白错题本";
    }

    private void Tab_Changed(object sender, RoutedEventArgs e)
    {
        if (Library is null || Practice is null)
            return;
        bool library = LibraryTab.IsChecked == true;
        if (library && _libraryNeedsRefresh)
        {
            Library.Refresh();
            _libraryNeedsRefresh = false;
        }
        Library.Visibility = library ? Visibility.Visible : Visibility.Collapsed;
        Practice.Visibility = library ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void ShowDocument(NotebookDocument document)
    {
        _document = document;
        _libraryNeedsRefresh = false;
        Library.SetDocument(document);
        Practice.SetDocument(document);
        LibraryTab.IsChecked = true;
        UpdateFileStatus();
    }

    private void UpdateFileStatus()
    {
        Title = $"{(_document.IsDirty ? "* " : "")}{_document.Name} · 何切错题本";
        FileName.Text = _document.FilePath ?? _document.Name;
        FileName.ToolTip = _document.FilePath;
        SaveState.Text = _document.IsDirty ? "有未保存的更改" : _document.FilePath is null ? "尚未保存到文件" : "已保存";
    }

    private void New_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (CanLeaveDocument())
            ShowDocument(new());
    }

    private void Open_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "打开错题本", Filter = BinFilter, DefaultExt = ".bin",
            InitialDirectory = _files.InitialDirectory };
        if (picker.ShowDialog(this) != true || !CanLeaveDocument())
            return;
        try
        {
            ShowDocument(_files.Open(picker.FileName));
        }
        catch (Exception ex) when (NotebookFiles.IsFileError(ex))
        {
            string reason = ex is FormatException ? "文件内容不符合错题本格式，或数据不完整。" : ex.Message;
            MessageBox.Show(this, reason, "无法打开错题本", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Save_Executed(object sender, ExecutedRoutedEventArgs e) => SaveDocument(false);
    private void SaveAs_Executed(object sender, ExecutedRoutedEventArgs e) => SaveDocument(true);

    private bool SaveDocument(bool saveAs)
    {
        string? path = _document.FilePath;
        if (saveAs || path is null)
        {
            var picker = new SaveFileDialog { Title = "保存错题本", Filter = BinFilter, DefaultExt = ".bin",
                FileName = path is null ? "何切错题本.bin" : Path.GetFileName(path), AddExtension = true };
            picker.InitialDirectory = _files.InitialDirectory;
            if (picker.ShowDialog(this) != true)
                return false;
            path = picker.FileName;
        }
        try
        {
            _files.Save(_document, path);
            UpdateFileStatus();
            return true;
        }
        catch (Exception ex) when (NotebookFiles.IsFileError(ex))
        {
            MessageBox.Show(this, ex.Message, "无法保存错题本", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private bool CanLeaveDocument()
    {
        if (!_document.IsDirty)
            return true;
        var choice = MessageBox.Show(this, $"是否先保存“{_document.Name}”的更改？", "保存错题本",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
        return choice == MessageBoxResult.No || (choice == MessageBoxResult.Yes && SaveDocument(false));
    }

    private void Window_Closing(object? sender, CancelEventArgs e) => e.Cancel = !CanLeaveDocument();
}
