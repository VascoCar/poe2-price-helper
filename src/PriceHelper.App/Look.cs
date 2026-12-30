using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using PriceHelper.Core;
using PriceHelper.Core.Prices;
using Path = System.IO.Path;

namespace PriceHelper.App;

/// <summary>The app's colours, item pictures and small charts.</summary>
internal static class Look
{
    private static readonly ItemIcons Files = new(Path.Combine(AppContext.BaseDirectory, "data"));
    private static readonly Dictionary<string, ImageSource?> Loaded = [];

    public static Brush Ink => Colour("Ink");
    public static Brush Quiet => Colour("Quiet");
    public static Brush Gold => Colour("Gold");
    public static Brush Warn => Colour("Warn");

    public static Brush Colour(string name) => (Brush)Application.Current.FindResource(name);

    public static ImageSource? Icon(string name)
    {
        if (Loaded.TryGetValue(name, out var known))
            return known;
        BitmapImage? picture = null;
        if (Files.Find(name) is { } bytes)
        {
            picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = new MemoryStream(bytes);
            picture.EndInit();
            picture.Freeze();
        }
        return Loaded[name] = picture;
    }

    public static string Change(Price price) => price.Change is { } change ? change.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + "%" : "";

    public static Brush ChangeColour(Price price) => price.Change switch { > 0 => Colour("Up"), < 0 => Colour("Down"), _ => Quiet };

    /// <summary>The week as a line, or null when there are too few days to draw one.</summary>
    public static FrameworkElement? Chart(Price price, double width, double height)
    {
        if (price.Week is not { Count: > 2 } week)
            return null;
        double low = (double)week.Min(), high = (double)week.Max(), span = Math.Max(1, high - low);
        var points = week.Select((v, i) => new Point(i * width / (week.Count - 1), height - 3 - ((double)v - low) / span * (height - 6))).ToArray();
        var colour = ChangeColour(price);
        var under = new Polygon { Points = [.. points, new Point(width, height), new Point(0, height)], Fill = colour, Opacity = .12 };
        var line = new Polyline { Points = [.. points], Stroke = colour, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        var chart = new System.Windows.Controls.Canvas { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left };
        chart.Children.Add(under);
        chart.Children.Add(line);
        return chart;
    }
}

/// <summary>One line of a price list on the screen.</summary>
internal sealed class Row(string name, string price, string? chaos, Price? found, ItemToShow item)
{
    public string Name => name;
    public string Price => price;
    public string? Chaos => chaos;
    public string Change => found is null || found.Trust == Trust.Unchecked ? "" : Look.Change(found);
    public Brush ChangeColour => found is null ? Look.Quiet : Look.ChangeColour(found);
    public ImageSource? Icon => Look.Icon(item.IconName);
    public ItemToShow Item => item;
}
