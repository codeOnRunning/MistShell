using System.ComponentModel;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using MistShell.Controls;
using MistShell.Models;
using MistShell.ViewModels;

namespace MistShell.Views;

public partial class RemoteFileEditorWindow : Window
{
    private readonly SftpViewModel _sftp;
    private readonly SftpFileItem _file;
    private bool _loading = true;
    private bool _dirty;
    private bool _saving;
    private bool _searchCaseSensitive;
    private SearchHighlightAdorner? _searchHighlighter;
    private string _newline = "\n";

    public RemoteFileEditorWindow(SftpViewModel sftp, SftpFileItem file)
    {
        InitializeComponent();
        _sftp = sftp;
        _file = file;
        TitleText.Text = "编辑：" + file.Name;
        PathText.Text = file.FullPath;
        StatusText.Text = "正在读取远程文件…";
        Loaded += Window_Loaded;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var text = await _sftp.ReadTextFileAsync(_file);
            _loading = true;
            _newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            EditorBox.Text = text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            _loading = false;
            _dirty = false;
            StatusText.Text = $"{_file.Name} · 已读取，Ctrl+S 保存";
            EditorBox.Focus();
        }
        catch (Exception ex)
        {
            _loading = false;
            StatusText.Text = "无法打开文件";
            MessageBox.Show(this, ex.Message, "无法打开文件", MessageBoxButton.OK, MessageBoxImage.Warning);
            Close();
        }
    }

    private void EditorBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_loading) return;
        _dirty = true;
        StatusText.Text = "未保存 · Ctrl+S 保存";
    }

    private void OpenSearch_Click(object sender, RoutedEventArgs e) => OpenSearch();

    private void OpenSearch()
    {
        var selected = EditorBox.SelectedText;
        if (!string.IsNullOrEmpty(selected) && selected.IndexOf('\n') < 0 && selected.IndexOf('\r') < 0)
            SearchBox.Text = selected.Trim();

        SearchPanel.Visibility = Visibility.Visible;
        EnsureSearchHighlighter();
        SearchBox.Focus();
        SearchBox.SelectAll();
        FindFirstMatch();
    }

    private void CloseSearch()
    {
        SearchPanel.Visibility = Visibility.Collapsed;
        _searchHighlighter?.Clear();
        EditorBox.Focus();
    }

    private void FindFirstMatch()
    {
        var matches = FindMatches();
        if (string.IsNullOrEmpty(SearchBox.Text))
        {
            SearchCountText.Text = "";
            _searchHighlighter?.Clear();
            return;
        }
        if (matches.Count == 0)
        {
            SearchCountText.Text = "无结果";
            _searchHighlighter?.Clear();
            return;
        }
        SelectMatch(matches, 0);
    }

    private void SearchNext(bool backward)
    {
        var matches = FindMatches();
        if (string.IsNullOrEmpty(SearchBox.Text))
        {
            SearchCountText.Text = "";
            _searchHighlighter?.Clear();
            return;
        }
        if (matches.Count == 0)
        {
            SearchCountText.Text = "无结果";
            _searchHighlighter?.Clear();
            return;
        }

        var current = matches.FindIndex(m =>
            m.Start == EditorBox.SelectionStart && m.Length == EditorBox.SelectionLength);
        int index;
        if (current >= 0)
        {
            index = backward
                ? (current - 1 + matches.Count) % matches.Count
                : (current + 1) % matches.Count;
        }
        else if (backward)
        {
            index = matches.FindLastIndex(m => m.Start < EditorBox.SelectionStart);
            if (index < 0) index = matches.Count - 1;
        }
        else
        {
            var selectionEnd = EditorBox.SelectionStart + EditorBox.SelectionLength;
            index = matches.FindIndex(m => m.Start >= selectionEnd);
            if (index < 0) index = 0;
        }
        SelectMatch(matches, index);
    }

    private List<(int Start, int Length)> FindMatches()
    {
        var results = new List<(int Start, int Length)>();
        var term = SearchBox.Text;
        var text = EditorBox.Text;
        if (string.IsNullOrEmpty(term) || text.Length == 0) return results;

        var comparison = _searchCaseSensitive
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;
        var index = 0;
        while (index <= text.Length - term.Length)
        {
            var found = text.IndexOf(term, index, comparison);
            if (found < 0) break;
            results.Add((found, term.Length));
            index = found + Math.Max(1, term.Length);
        }
        return results;
    }

    private void SelectMatch(List<(int Start, int Length)> matches, int index)
    {
        var match = matches[index];
        EditorBox.Select(match.Start, match.Length);
        EditorBox.ScrollToLine(EditorBox.GetLineIndexFromCharacterIndex(match.Start));
        SearchCountText.Text = $"{index + 1}/{matches.Count}";
        _searchHighlighter?.Update(matches, index);
    }

    private void EnsureSearchHighlighter()
    {
        if (_searchHighlighter is not null) return;
        var layer = AdornerLayer.GetAdornerLayer(EditorBox);
        if (layer is null) return;
        _searchHighlighter = new SearchHighlightAdorner(EditorBox);
        layer.Add(_searchHighlighter);
    }

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (SearchPanel.Visibility != Visibility.Visible) return;
        FindFirstMatch();
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        SearchNext(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
    }

    private void SearchPrev_Click(object sender, RoutedEventArgs e) => SearchNext(true);

    private void SearchNext_Click(object sender, RoutedEventArgs e) => SearchNext(false);

    private void SearchCase_Click(object sender, RoutedEventArgs e)
    {
        _searchCaseSensitive = !_searchCaseSensitive;
        SearchCaseButton.FontWeight = _searchCaseSensitive ? FontWeights.Bold : FontWeights.Normal;
        SearchCaseButton.Opacity = _searchCaseSensitive ? 1 : 0.55;
        FindFirstMatch();
    }

    private void SearchClose_Click(object sender, RoutedEventArgs e) => CloseSearch();

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_saving) return;
        _saving = true;
        StatusText.Text = "正在保存…";
        try
        {
            var normalized = EditorBox.Text.Replace("\r\n", "\n").Replace("\n", _newline);
            await _sftp.WriteTextFileAsync(_file, normalized);
            _dirty = false;
            StatusText.Text = $"{_file.Name} · 已保存";
        }
        catch (Exception ex)
        {
            StatusText.Text = "保存失败";
            MessageBox.Show(this, ex.Message, "保存失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _saving = false;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            OpenSearch();
        }
        else if (e.Key == Key.F3 && SearchPanel.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            SearchNext(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        }
        else if (e.Key == Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            Save_Click(sender, e);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (SearchPanel.Visibility == Visibility.Visible) CloseSearch();
            else Close();
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_dirty)
        {
            var result = MessageBox.Show(this, "文件还没有保存，确定关闭吗？", "MistShell",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) e.Cancel = true;
        }
        base.OnClosing(e);
    }
}
