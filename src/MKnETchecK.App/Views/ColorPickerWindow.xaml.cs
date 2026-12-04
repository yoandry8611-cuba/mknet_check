using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MKnETchecK.App.Services;

namespace MKnETchecK.App.Views;

public partial class ColorPickerWindow : Window, INotifyPropertyChanged
{
    private static readonly string[] Colors =
    {
        "#FFE5252A","#FFEF4444","#FFFF6A00","#FFFF8C00","#FFFACC15","#FF84CC16","#FF22C55E","#FF14B8A6",
        "#FF06B6D4","#FF3B82F6","#FF6366F1","#FFA855F7","#FFEC4899","#FFFFFFFF","#FF9CA3AF","#FF6B7280",
        "#FF3A3A42","#FF2A2A30","#FF1E1E22","#FF18181B","#FF0B0B0D","#FF000000","#80000000","#00000000",
    };
    private bool _busy;
    private readonly Color _old;
    public event PropertyChangedEventHandler? PropertyChanged;
    public Brush NewBrush { get; private set; } = Brushes.Black;
    public Brush OldBrush { get; }
    public string? Result { get; private set; }

    private ColorPickerWindow(string hex, bool allowAlpha)
    {
        InitializeComponent();
        _old = BrushCache.ParseColor(hex);
        OldBrush = new SolidColorBrush(_old);
        DataContext = this;
        if (!allowAlpha) AlphaRow.Visibility = Visibility.Collapsed;
        foreach (var c in Colors)
        {
            var color = BrushCache.ParseColor(c);
            var b = new Button
            {
                Width = 30, Height = 30, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(0), Tag = color, ToolTip = c,
                Background = new SolidColorBrush(color), BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(90, 255, 255, 255)),
            };
            b.Click += (_, _) => SetColor((Color)b.Tag);
            Palette.Children.Add(b);
        }
        SetColor(_old);
    }

    private void SetColor(Color c)
    {
        _busy = true;
        SR.Value = c.R; SG.Value = c.G; SB.Value = c.B; SA.Value = c.A;
        HexBox.Text = BrushCache.ToHex(c);
        NewBrush = new SolidColorBrush(c);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NewBrush)));
        _busy = false;
    }

    private void OnSlider(object s, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_busy || SR == null || SG == null || SB == null || SA == null) return;
        SetColor(Color.FromArgb((byte)SA.Value, (byte)SR.Value, (byte)SG.Value, (byte)SB.Value));
    }

    private void OnHexChanged(object s, TextChangedEventArgs e)
    {
        if (_busy) return;
        var t = HexBox.Text.Trim();
        if (!t.StartsWith("#")) t = "#" + t;
        if (t.Length != 7 && t.Length != 9) return;
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(t);
            if (t.Length == 7) c.A = 255;
            _busy = true;
            SR.Value = c.R; SG.Value = c.G; SB.Value = c.B; SA.Value = c.A;
            NewBrush = new SolidColorBrush(c);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NewBrush)));
            _busy = false;
        }
        catch { _busy = false; }
    }

    private void OnOk(object s, RoutedEventArgs e)
    {
        Result = BrushCache.ToHex(Color.FromArgb((byte)SA.Value, (byte)SR.Value, (byte)SG.Value, (byte)SB.Value));
        DialogResult = true;
    }
    private void OnCancel(object s, RoutedEventArgs e) => DialogResult = false;

    /// <summary>Devuelve "#AARRGGBB" o null si se cancela.</summary>
    public static string? Pick(Window owner, string currentHex, bool allowAlpha = true)
    {
        var w = new ColorPickerWindow(currentHex, allowAlpha) { Owner = owner };
        return w.ShowDialog() == true ? w.Result : null;
    }
}
