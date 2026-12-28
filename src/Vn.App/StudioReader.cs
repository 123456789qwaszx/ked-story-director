using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using System.Text;

namespace Ked.Workspace;

// Keep the existing editor mounted. The temporary surface has no write bindings.
internal sealed class StudioReader : Grid
{
    private readonly Control _editor;
    private readonly Grid _panel = new() { Margin = new Thickness(12), RowDefinitions = new("Auto,Auto,*"), RowSpacing = 8, IsVisible = false };
    private readonly ComboBox _outline = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _search = new() { PlaceholderText = "전체 검색 · Ctrl+F" };
    private readonly TextBlock _result = new();
    internal TextBox Document { get; } = new()
    {
        IsReadOnly = true, AcceptsReturn = true, IsUndoEnabled = false, FontSize = 15,
        VerticalContentAlignment = VerticalAlignment.Top
    };
    private readonly List<int> _positions = [];

    public StudioReader(Window host)
    {
        _editor = (Control)host.Content!;
        host.Content = null;
        Children.Add(_editor);
        Children.Add(_panel);
        host.Content = this;
        var tools = new Grid { ColumnDefinitions = new("*,*,Auto,Auto,Auto,Auto"), ColumnSpacing = 5 };
        void Add(Control item)
        {
            SetColumn(item, tools.Children.Count);
            tools.Children.Add(item);
        }
        void ButtonFor(string title, Action run)
        {
            var button = new Button { Content = title };
            button.Click += (_, _) => run();
            Add(button);
        }
        Add(_outline);
        Add(_search);
        ButtonFor("이전", () => Find(true));
        ButtonFor("다음", () => Find(false));
        ButtonFor("−", () => Document.FontSize = Math.Max(11, Document.FontSize - 2));
        ButtonFor("＋", () => Document.FontSize = Math.Min(35, Document.FontSize + 2));
        var banner = new WrapPanel();
        banner.Children.Add(new TextBlock { Text = "읽기 전용 · Workbench에서 편집을 완료하면 새 내용으로 돌아옵니다.   " });
        banner.Children.Add(_result);
        _panel.Children.Add(banner);
        SetRow(tools, 1);
        _panel.Children.Add(tools);
        ScrollViewer.SetHorizontalScrollBarVisibility(Document, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(Document, ScrollBarVisibility.Auto);
        SetRow(Document, 2);
        _panel.Children.Add(Document);
        _outline.SelectionChanged += (_, _) =>
        {
            if (_outline.SelectedIndex is int i && i >= 0 && i < _positions.Count) Jump(_positions[i], 0);
        };
        _panel.KeyDown += (_, e) =>
        {
            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control) { _search.Focus(); _search.SelectAll(); }
            else if (e.Key == Key.F3 || e.Key == Key.Enter && _search.IsFocused) Find(e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            else return;
            e.Handled = true;
        };
    }

    public void ShowSnapshot(IEnumerable<(string Name, string Text)> files, string? line)
    {
        var text = new StringBuilder();
        List<string> items = [];
        _outline.ItemsSource = null;
        _positions.Clear();
        foreach (var (name, source) in files)
        {
            items.Add(name);
            _positions.Add(text.Length);
            text.Append("// ").Append(name).Append('\n');
            foreach (string row in source.ReplaceLineEndings("\n").Split('\n'))
            {
                if (row.StartsWith("title:", StringComparison.Ordinal))
                {
                    items.Add("    " + row[6..].Trim());
                    _positions.Add(text.Length);
                }
                text.Append(row).Append('\n');
            }
        }
        _outline.ItemsSource = items;
        Document.Text = text.ToString();
        _result.Text = _search.Text = "";
        _editor.IsEnabled = _editor.IsVisible = false;
        _panel.IsVisible = true;
        int index = line == null ? 0 : Math.Max(0, Document.Text.IndexOf("#line:" + line, StringComparison.Ordinal));
        _outline.SelectedIndex = _positions.FindLastIndex(p => p <= index);
        Jump(index, 0);
    }

    private void Jump(int i, int length)
    {
        Document.CaretIndex = Document.SelectionStart = i;
        Document.SelectionEnd = i + length;
        Document.ScrollToLine(Document.Text.AsSpan(0, i).Count('\n'));
    }

    private void Find(bool reverse)
    {
        if (_search.Text is not { Length: > 0 } query || Document.Text is not { } text) return;
        var start = Math.Min(Document.SelectionStart, Document.SelectionEnd);
        var end = Math.Max(Document.SelectionStart, Document.SelectionEnd);
        const StringComparison mode = StringComparison.OrdinalIgnoreCase;
        int i = reverse ? text[..start].LastIndexOf(query, mode) : text.IndexOf(query, end, mode);
        if (i < 0) i = reverse ? text.LastIndexOf(query, mode) : text.IndexOf(query, mode);
        _result.Text = i < 0 ? "검색 결과 없음" : "";
        if (i >= 0) Jump(i, query.Length);
    }

    public void Restore()
    {
        _panel.IsVisible = false;
        Document.Text = null;
        _editor.IsVisible = _editor.IsEnabled = true;
    }
}
