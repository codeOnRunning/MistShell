using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MistShell.Views;

public partial class ColorPickerDialog : Window
{
    private Color _color;
    private double _hue;
    private double _saturation = 1;
    private double _value = 1;
    private bool _updating;
    private bool _dragging;

    public ColorPickerDialog(Color initialColor)
    {
        InitializeComponent();
        _color = initialColor;
        Loaded += (_, _) => SetFromColor(_color);
    }

    public Color SelectedColor => _color;

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void ColorArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        ColorArea.CaptureMouse();
        UpdateFromPoint(e.GetPosition(ColorArea));
        e.Handled = true;
    }

    private void ColorArea_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
        UpdateFromPoint(e.GetPosition(ColorArea));
    }

    private void ColorArea_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _dragging = false;
        if (ColorArea.IsMouseCaptured) ColorArea.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void ColorArea_LostMouseCapture(object sender, MouseEventArgs e) => _dragging = false;

    private void UpdateFromPoint(Point point)
    {
        if (ColorArea.ActualWidth <= 1 || ColorArea.ActualHeight <= 1) return;
        var saturation = Math.Clamp(point.X / ColorArea.ActualWidth, 0, 1);
        var value = Math.Clamp(1 - point.Y / ColorArea.ActualHeight, 0, 1);
        ApplyHsv(HueSlider.Value, saturation, value, true);
    }

    private void HueSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating) return;
        ApplyHsv(e.NewValue, _saturation, _value, true);
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating) return;
        if (TryParseHex(HexBox.Text, out var color))
            SetFromColor(color);
    }

    private void ApplyHsv(double hue, double saturation, double value, bool updateHex)
    {
        _hue = ((hue % 360) + 360) % 360;
        _saturation = Math.Clamp(saturation, 0, 1);
        _value = Math.Clamp(value, 0, 1);
        _color = HsvToRgb(_hue, _saturation, _value);

        _updating = true;
        try
        {
            HueStop.Color = HsvToRgb(_hue, 1, 1);
            SetMarker(_saturation, _value);
            PreviewText.Foreground = new SolidColorBrush(_color);
            if (updateHex) HexBox.Text = ToHex(_color);
        }
        finally
        {
            _updating = false;
        }
    }

    private void SetFromColor(Color color)
    {
        _color = color;
        var hsv = RgbToHsv(color);
        _hue = hsv.Hue;
        _saturation = hsv.Saturation;
        _value = hsv.Value;

        _updating = true;
        try
        {
            HueSlider.Value = _hue;
            HueStop.Color = HsvToRgb(_hue, 1, 1);
            SetMarker(_saturation, _value);
            PreviewText.Foreground = new SolidColorBrush(_color);
            HexBox.Text = ToHex(_color);
        }
        finally
        {
            _updating = false;
        }
    }

    private void SetMarker(double saturation, double value)
    {
        if (ColorArea.ActualWidth <= 1 || ColorArea.ActualHeight <= 1) return;
        ColorMarker.Margin = new Thickness(
            saturation * ColorArea.ActualWidth - ColorMarker.Width / 2,
            (1 - value) * ColorArea.ActualHeight - ColorMarker.Height / 2,
            0, 0);
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static bool TryParseHex(string? text, out Color color)
    {
        color = Colors.Black;
        var value = (text ?? "").Trim();
        if (value.Length == 6) value = "#" + value;
        if (value.Length != 7 || value[0] != '#') return false;
        try
        {
            if (ColorConverter.ConvertFromString(value) is not Color parsed) return false;
            color = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static (double Hue, double Saturation, double Value) RgbToHsv(Color color)
    {
        var r = color.R / 255d;
        var g = color.G / 255d;
        var b = color.B / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        double hue = 0;
        if (delta > 0.00001)
        {
            if (max == r) hue = 60 * (((g - b) / delta) % 6);
            else if (max == g) hue = 60 * ((b - r) / delta + 2);
            else hue = 60 * ((r - g) / delta + 4);
        }
        if (hue < 0) hue += 360;
        var saturation = max <= 0.00001 ? 0 : delta / max;
        return (hue, saturation, max);
    }

    private static Color HsvToRgb(double hue, double saturation, double value)
    {
        var h = ((hue % 360) + 360) % 360;
        var c = value * saturation;
        var x = c * (1 - Math.Abs((h / 60) % 2 - 1));
        var m = value - c;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x)
        };
        return Color.FromRgb(
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }
}
