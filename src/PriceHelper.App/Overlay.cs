using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PriceHelper.Core;

namespace PriceHelper.App;

/// <summary>Draws the labels over the game. Clicks go through it and it never takes the focus.</summary>
internal sealed class Overlay : System.Windows.Window
{
    private static readonly Brush Plate = Frozen(Color.FromArgb(225, 18, 18, 20));
    private static readonly Brush Plain = Frozen(Colors.White), Best = Frozen(Color.FromRgb(120, 230, 120)), Unknown = Frozen(Color.FromRgb(170, 170, 170)), Chaos = Frozen(Color.FromRgb(214, 196, 150));

    private readonly Canvas canvas = new();
    private readonly DispatcherTimer hide = new() { Interval = TimeSpan.FromSeconds(12) };

    public Overlay()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Content = canvas;
        hide.Tick += (_, _) => Clear();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        nint window = new WindowInteropHelper(this).Handle;
        // No focus, clicks pass through, not in Alt+Tab.
        Windows.SetWindowLongPtrW(window, -20, Windows.GetWindowLongPtrW(window, -20) | 0x08000000 | 0x20 | 0x80);
    }

    /// <summary>Takes the labels away; must be done before the screen is read, or they would be read too.</summary>
    public void Clear()
    {
        hide.Stop();
        canvas.Children.Clear();
        Hide();
    }

    /// <param name="game">Where the game's picture lies, in screen pixels.</param>
    /// <param name="line">Said near the top of the game besides.</param>
    public void Show(OpenCvSharp.Rect game, IReadOnlyList<ScreenLabel> labels, string? line = null)
    {
        Place(game);
        foreach (var label in labels)
            Add(game, label.X, label.Y, label.Text, label.Best ? Best : !label.Priced ? Unknown : Plain, label.Best, label.Chaos, label.Priced);
        if (line is not null)
            Add(game, game.Width / 2, game.Height / 24, line, Plain, false);
    }

    /// <summary>One line near the top of the game.</summary>
    public void Message(OpenCvSharp.Rect game, string text)
    {
        Place(game);
        Add(game, game.Width / 2, game.Height / 12, text, Plain, false);
    }

    private static TextBlock Text(string text, double size, Brush colour, FontWeight weight) =>
        new() { Text = text, FontSize = size, Foreground = colour, FontWeight = weight, TextWrapping = TextWrapping.Wrap };

    private static double Size(OpenCvSharp.Rect game, double dpi) => Math.Max(11, game.Height / 1440.0 * 19 / dpi);

    private void Place(OpenCvSharp.Rect game)
    {
        canvas.Children.Clear();
        Show();
        Windows.SetWindowPos(new WindowInteropHelper(this).Handle, -1, game.X, game.Y, game.Width, game.Height, 0x0010);
        hide.Stop();
        hide.Start();
    }

    private void Add(OpenCvSharp.Rect game, int x, int y, string content, Brush colour, bool framed, string? smaller = null, bool priced = true)
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, size = Size(game, dpi);
        var lines = new StackPanel();
        // Words go below each other: in Ritual one square is hardly wider than a price.
        var words = Text(priced ? content : content.Replace(' ', '\n'), priced ? size : size * .75, colour, FontWeights.SemiBold);
        words.TextAlignment = TextAlignment.Center;
        lines.Children.Add(words);
        if (smaller is not null)
            lines.Children.Add(new TextBlock { Text = smaller, FontSize = Math.Max(9.5, size * .75), Foreground = Chaos, HorizontalAlignment = HorizontalAlignment.Center, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, LineHeight = Math.Max(9.5, size * .75) * 1.1 });
        var text = new Border
        {
            Background = Plate,
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(size / 3, 0, size / 3, 1),
            BorderThickness = new Thickness(framed ? 1.5 : 0),
            BorderBrush = Best,
            Child = lines,
        };
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(text, x / dpi - text.DesiredSize.Width / 2);
        // The second line goes above the place of a single one, so that nothing reaches into the item below.
        Canvas.SetTop(text, y / dpi - text.DesiredSize.Height / 2 - (smaller is null ? 0 : size * .4));
        canvas.Children.Add(text);
    }

    private static Brush Frozen(Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        return brush;
    }
}
