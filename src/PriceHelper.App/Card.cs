using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PriceHelper.App;

/// <summary>The price of one item, beside it. It can be clicked but never takes the focus, so the game keeps its keys.</summary>
internal sealed class Card : Window
{
    private const double Inside = 290;

    private readonly Border frame;
    private readonly DispatcherTimer hide = new() { Interval = TimeSpan.FromSeconds(12) };

    public Card()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        frame = new Border { Background = Look.Colour("Ground"), BorderBrush = Look.Gold, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 14, 16, 14) };
        Content = frame;
        hide.Tick += (_, _) => { if (!IsMouseOver) Clear(); };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        nint window = new WindowInteropHelper(this).Handle;
        // No focus when clicked, not in Alt+Tab.
        Windows.SetWindowLongPtrW(window, -20, Windows.GetWindowLongPtrW(window, -20) | 0x08000000 | 0x80);
    }

    public void Clear()
    {
        hide.Stop();
        Hide();
    }

    /// <param name="game">Where the game's picture lies, in screen pixels.</param>
    public void Show(OpenCvSharp.Rect game, OpenCvSharp.Point mouse, FrameworkElement content)
    {
        var close = new Button { Content = "✕", Style = (Style)FindResource("Push"), Padding = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -8, -10, 0), Focusable = false };
        close.Click += (_, _) => Clear();
        frame.Child = new Grid { Children = { content, close } };
        Show();
        UpdateLayout();
        double dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        int width = (int)(ActualWidth * dpi), height = (int)(ActualHeight * dpi), gap = game.Height / 60;
        // The stash and the inventory each take a side of the screen; the card goes next to them, off the game's own item text.
        int side = (int)(game.Height * .616), at = mouse.X - game.X;
        int x = at > game.Width - side ? game.Width - side - width - gap : at < side ? side + gap : at + gap * 2;
        x = Math.Clamp(x, 0, Math.Max(0, game.Width - width));
        int y = Math.Clamp(mouse.Y - game.Y - height / 2, 0, Math.Max(0, game.Height - height));
        Windows.SetWindowPos(new WindowInteropHelper(this).Handle, -1, game.X + x, game.Y + y, 0, 0, 0x0010 | 0x0001);
        hide.Stop();
        hide.Start();
    }

    public static double ContentWidth => Inside;
}
