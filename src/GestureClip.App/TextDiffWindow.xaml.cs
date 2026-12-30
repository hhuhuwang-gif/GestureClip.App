using System.Windows;
using GestureClip.App.ViewModels;
using GestureClip.Features.Clipboard;

namespace GestureClip.App;

public partial class TextDiffWindow : Window
{
    private readonly string _report;

    public TextDiffWindow(TextDiffPresentation presentation)
    {
        InitializeComponent();
        var diff = presentation.Diff;
        _report = diff.BuildReport(presentation.LeftLabel, presentation.RightLabel);
        SubtitleText.Text = $"左（{presentation.LeftLabel}）  ↔  右（{presentation.RightLabel}）";
        SummaryText.Text = $"新增 {diff.Summary.Added} 行 · 删除 {diff.Summary.Removed} 行 · 相同 {diff.Summary.Same} 行";
        DiffList.ItemsSource = diff.Lines.Select(line => new DiffLineRow(line)).ToArray();
    }

    private void CopyReportButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(_report);
            CopyStatusText.Text = "已复制差异结果，可直接粘贴";
        }
        catch (Exception ex)
        {
            CopyStatusText.Text = $"复制失败：{ex.Message}";
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private sealed record DiffLineRow(TextDiffLine Line)
    {
        public bool IsAdded => Line.Kind == TextDiffLineKind.Added;
        public bool IsRemoved => Line.Kind == TextDiffLineKind.Removed;
        public string Marker => Line.Kind switch
        {
            TextDiffLineKind.Added => "+",
            TextDiffLineKind.Removed => "-",
            _ => " "
        };
        public string LineNumbers => $"{Line.OldLineNumber?.ToString() ?? "·",4} {Line.NewLineNumber?.ToString() ?? "·",4}";
        public string Text => Line.Text.Length == 0 ? " " : Line.Text;
    }
}
