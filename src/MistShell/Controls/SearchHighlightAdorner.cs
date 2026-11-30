using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace MistShell.Controls;

public sealed class SearchHighlightAdorner : Adorner
{
    private static readonly Brush MatchBrush = CreateBrush(Color.FromArgb(80, 255, 196, 0));
    private static readonly Brush ActiveMatchBrush = CreateBrush(Color.FromArgb(150, 255, 145, 0));
    private readonly TextBox _textBox;
    private IReadOnlyList<(int Start, int Length)> _matches = Array.Empty<(int, int)>();
    private int _activeIndex = -1;

    public SearchHighlightAdorner(TextBox textBox) : base(textBox)
    {
        _textBox = textBox;
        IsHitTestVisible = false;
        textBox.AddHandler(ScrollViewer.ScrollChangedEvent,
            new ScrollChangedEventHandler((_, _) => InvalidateVisual()), true);
        textBox.SizeChanged += (_, _) => InvalidateVisual();
    }

    public void Update(IReadOnlyList<(int Start, int Length)> matches, int activeIndex)
    {
        _matches = matches;
        _activeIndex = activeIndex;
        InvalidateVisual();
    }

    public void Clear() => Update(Array.Empty<(int, int)>(), -1);

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (_matches.Count == 0) return;

        for (var i = 0; i < _matches.Count; i++)
        {
            var match = _matches[i];
            var start = _textBox.GetRectFromCharacterIndex(match.Start, false);
            var end = _textBox.GetRectFromCharacterIndex(match.Start + match.Length, true);
            if (start.IsEmpty || end.IsEmpty || Math.Abs(start.Top - end.Top) > 1) continue;

            var rect = new Rect(
                start.Left,
                start.Top,
                Math.Max(1, end.Left - start.Left),
                start.Height);
            drawingContext.DrawRectangle(i == _activeIndex ? ActiveMatchBrush : MatchBrush, null, rect);
        }
    }

    private static Brush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
