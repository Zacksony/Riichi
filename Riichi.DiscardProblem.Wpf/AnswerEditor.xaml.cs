using System.Windows;

namespace Riichi.DiscardProblem.Wpf;

internal partial class AnswerEditor : Window
{
    private readonly NotebookDocument _document;
    private readonly ProblemEntry _entry;

    internal AnswerEditor(NotebookDocument document, ProblemEntry entry)
    {
        _document = document;
        _entry = entry;
        InitializeComponent();
        HandText.Text = entry.HandText;
        Answer.LoadAnswer(entry.Problem.Hand, entry.Answer);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _document.SetAnswer(_entry.Problem, Answer.ReadAnswer());
            DialogResult = true;
        }
        catch (ArgumentException)
        {
            ErrorText.Text = "答案包含无法保存的字符，请检查解题说明。";
        }
    }
}
