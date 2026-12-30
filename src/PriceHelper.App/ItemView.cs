using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PriceHelper.Core.Items;
using PriceHelper.Core.Prices;

namespace PriceHelper.App;

/// <param name="Copied">The item as the game described it; null when it was picked from the price list.</param>
/// <param name="Similar">The search for items like it, when it has prefixes or suffixes to compare.</param>
internal sealed record ItemToShow(ItemCheck Check, string Kind, string IconName, CopiedItem? Copied, SimilarSearch? Similar = null)
{
    public static ItemToShow Of(CopiedItem item, PriceBook prices, ModifierNames names) => new(
        ItemCheck.Of(item, prices),
        item.Rarity is "Currency" or "Normal" ? item.Class : $"{item.Rarity} · {item.Base ?? item.Class}{(item.Corrupted ? " · corrupted" : "")}",
        item.Class == "Tablet" && item.Rarity != "Unique" ? item.Base ?? item.Title : item.Name ?? "", item, SimilarSearch.For(item, names));

    /// <summary>An item just looked up on the Currency Exchange.</summary>
    public static ItemToShow Of(string name, string ratio, PriceBook prices) => new(
        new(name, prices.Known(prices.Find(name)!, 1), [ratio, .. ItemCheck.Background(name, prices.Find(name)!, prices)], prices.Find(name)),
        "Currency Exchange", name, null);

    public static ItemToShow Of(Listed listed, PriceBook prices) => new(
        new(listed.Name, prices.Known(listed.Price, 1), [.. ItemCheck.Background(listed.Name, listed.Price, prices)], listed.Price),
        listed.Category, listed.Name, null);
}

/// <summary>Everything known about one item: picture, price, week and trade site button. Used on the card and in the panel.</summary>
internal static class ItemView
{
    public static StackPanel Build(ItemToShow item, PriceBook prices, double width, Action openTrade)
    {
        var (check, found) = (item.Check, item.Check.Found);
        var all = new StackPanel { Width = width };

        var head = new DockPanel { Margin = new Thickness(0, 0, 24, 0) }; // room for the card's close button
        if (Look.Icon(item.IconName) is { } icon)
        {
            var picture = new Border { Width = 48, Height = 48, Background = Look.Colour("Raised"), BorderBrush = Look.Colour("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 12, 0), Child = new Image { Source = icon, Margin = new Thickness(4) } };
            DockPanel.SetDock(picture, Dock.Left);
            head.Children.Add(picture);
        }
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Text(check.Title, 15, Look.Ink, FontWeights.SemiBold));
        names.Children.Add(Text(item.Kind, 12, Look.Quiet));
        head.Children.Add(names);
        all.Children.Add(head);

        if (check.Price is { } price && found is not null)
        {
            var value = new TextBlock { Margin = new Thickness(0, 12, 0, 0) };
            value.Inlines.Add(new System.Windows.Documents.Run(price) { FontSize = 28, FontWeight = FontWeights.Bold, Foreground = Look.Gold });
            if (prices.OtherText(found, check.Count) is { } other)
                value.Inlines.Add(new System.Windows.Documents.Run("   " + other) { FontSize = 14, Foreground = Look.Quiet });
            all.Children.Add(value);
        }
        if (item.Similar is { } similar)
        {
            all.Children.Add(SimilarView.Build(similar, openTrade));
            return all;
        }
        foreach (var note in check.Notes)
        {
            var line = Text(note, 12.5, note.StartsWith("No sure price") ? Look.Warn : check.Price is null ? Look.Ink : Look.Quiet);
            line.Margin = new Thickness(0, check.Price is null ? 8 : 3, 0, 0);
            all.Children.Add(line);
        }
        if (found is not null)
        {
            if (check.Price is not null && Look.Chart(found, width, 46) is { } chart)
            {
                chart.Margin = new Thickness(0, 12, 0, 0);
                all.Children.Add(chart);
            }
            var facts = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (check.Price is not null && Look.Change(found) is { Length: > 0 } change)
            {
                var week = new TextBlock { FontSize = 12.5 };
                week.Inlines.Add(new System.Windows.Documents.Run(change) { Foreground = Look.ChangeColour(found), FontWeight = FontWeights.SemiBold });
                week.Inlines.Add(new System.Windows.Documents.Run(" in 7 days") { Foreground = Look.Quiet });
                facts.Children.Add(week);
            }
            string? amount = found.OnSale is { } sale ? $"{sale:N0} on sale" : found.Traded is { } traded ? string.Create(CultureInfo.InvariantCulture, $"{traded:#,0} traded") : null;
            if (amount is not null)
                facts.Children.Add(new TextBlock { Text = amount, FontSize = 12.5, Foreground = Look.Quiet, TextAlignment = TextAlignment.Right });
            all.Children.Add(facts);
            var source = Text(found.SoldAt is not null ? "Chart and trades: poe.ninja's average" : found.OnSale is null ? "From the trades poe.ninja knows. What you get can be less" : "From what is on sale, by poe.ninja", 11.5, Look.Quiet);
            source.Margin = new Thickness(0, 6, 0, 0);
            all.Children.Add(source);
        }
        // Currency is sold on the in-game exchange, not on the trade site.
        if (item.Copied is null or { Rarity: "Currency" })
            return all;
        var trade = new Button { Content = "Find it on the trade site", Style = (Style)Application.Current.FindResource("Push"), Margin = new Thickness(0, 12, 0, 0), Focusable = false };
        trade.Click += (_, _) => openTrade();
        all.Children.Add(trade);
        return all;
    }

    internal static TextBlock Text(string text, double size, Brush colour, FontWeight? weight = null) =>
        new() { Text = text, FontSize = size, Foreground = colour, FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
}
