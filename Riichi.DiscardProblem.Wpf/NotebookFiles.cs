using System.IO;
using System.Text;

namespace Riichi.DiscardProblem.Wpf;

internal sealed class NotebookFiles(string localAppData)
{
    private readonly string? _historyFile = Path.IsPathFullyQualified(localAppData)
        ? Path.Combine(localAppData, "riichi-notebook", "last-notebook.txt")
        : null;

    internal string? LastPath { get; private set; }

    internal string InitialDirectory
    {
        get
        {
            string? directory = Path.GetDirectoryName(LastPath);
            return Directory.Exists(directory) ? directory : "";
        }
    }

    internal NotebookDocument Restore()
    {
        if (!File.Exists(_historyFile))
            return new();

        try
        {
            string path = File.ReadAllText(_historyFile).TrimEnd('\r', '\n');
            if (!Path.IsPathFullyQualified(path))
                return new();
            LastPath = Path.GetFullPath(path);
            return NotebookDocument.Open(LastPath);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            // Keep the remembered path in case the notebook is only temporarily unavailable.
            return new();
        }
    }

    internal NotebookDocument Open(string path)
    {
        var document = NotebookDocument.Open(path);
        Remember(document.FilePath!);
        return document;
    }

    internal void Save(NotebookDocument document, string path)
    {
        document.Save(path);
        Remember(document.FilePath!);
    }

    private void Remember(string path)
    {
        LastPath = path;
        if (_historyFile is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_historyFile)!);
            WriteAtomically(_historyFile, Encoding.UTF8.GetBytes(path));
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            // A preferences write failure must not invalidate a successful open or save.
        }
    }

    internal static bool IsFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or OverflowException or NotSupportedException;

    internal static void WriteAtomically(string target, ReadOnlySpan<byte> data)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
