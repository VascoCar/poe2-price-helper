using System.IO;
using System.Windows;
using System.Windows.Controls;
using PriceHelper.Core.Exchange;
using PriceHelper.Core.Prices;
using PriceHelper.Core.Stash;

namespace PriceHelper.App;

/// <summary>Stash: what the player has, the most valuable stack first.</summary>
internal sealed class StashPage(StashList stash, Func<PriceBook?> book, Func<string?> league, Action<string> tell)
{
    // The stacks that make up this share of the value stand first.
    private const decimal MostOfIt = .8m;

    private readonly StackPanel page = new() { Margin = new Thickness(22, 16, 22, 16) };

    public UIElement Build()
    {
        Draw();
        return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    }

    /// <summary>Takes over a list just read. Says what the player has in all by now.</summary>
    public string Take(IReadOnlyList<OwnedItem> read, PriceBook prices)
    {
        if (league() is not { } name)
            return "";
        Change(() => stash.Take(name, read, DateTimeOffset.Now));
        int unread = read.Count(r => r.Name is null || r.Count is null);
        return $"Your stash so far: {Money(prices, stash.Of(name, prices).Sum(l => l.Divine))}. Scroll down and press again for more"
            + (unread > 0 ? $". {unread} marked ? could not be read" : "");
    }

    public void Draw()
    {
        page.Children.Clear();
        if (book() is not { } prices || league() is not { } name)
        {
            Add("Loading prices...", 13, Look.Quiet, 0);
            return;
        }
        var lines = stash.Of(name, prices);
        if (lines.Count == 0)
        {
            Add("See what your stash is worth", 18, Look.Ink, 0, FontWeights.SemiBold);
            Steps();
            return;
        }
        var head = new DockPanel();
        var again = new Button { Content = "Start again", Style = (Style)Application.Current.FindResource("Push"), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Empties this list. Nothing changes in the game." };
        again.Click += (_, _) => Change(() => stash.Clear(name));
        DockPanel.SetDock(again, Dock.Right);
        head.Children.Add(again);
        decimal all = lines.Sum(l => l.Divine);
        int without = lines.Count(l => l.Price is null);
        var sum = new StackPanel();
        sum.Children.Add(ItemView.Text(Money(prices, all), 24, Look.Gold, FontWeights.Bold));
        sum.Children.Add(ItemView.Text($"{lines.Count} kinds of items, last read {lines.Max(l => l.Item.At).LocalDateTime:d MMM HH:mm}" + (without > 0 ? $", {without} without a price" : ""), 12, Look.Quiet));
        head.Children.Add(sum);
        page.Children.Add(head);

        decimal before = 0;
        string? title = null;
        // Prices are counted in money, so it is not for sale.
        bool IsMoney(StashLine line) => SeenPrices.Monies.Contains(line.Item.Name);
        decimal goods = lines.Where(l => !IsMoney(l)).Sum(l => l.Divine);
        foreach (var line in lines.OrderBy(l => l.Price is null ? 2 : IsMoney(l) ? 1 : 0))
        {
            var part = line.Price is null ? "No price in this league" : IsMoney(line) ? "Your money" : before < goods * MostOfIt ? "Sell these first: most of the value" : "The rest";
            if (part != title)
                Add(title = part, 13.5, Look.Gold, 18, FontWeights.SemiBold);
            page.Children.Add(Row(name, line, prices));
            before += line.Divine;
        }
        Add("Averages from poe.ninja, not offers. ~ means few are traded, so look at the ratio on the Currency Exchange before you sell. An item you have sold stays here until you remove it or start again.", 11.5, Look.Quiet, 16);
        Add("Read more", 13.5, Look.Gold, 16, FontWeights.SemiBold);
        Steps();
    }

    private void Steps()
    {
        Add("1.  Open the Currency Exchange, click \"I Have\" and choose \"Owned\".", 13, Look.Ink, 6);
        Add("2.  Press the reading key (F6 unless you changed it). Each stack gets its price and is listed here.", 13, Look.Ink, 4);
        Add("3.  Scroll down and press it again, until you have seen everything. Nothing is counted twice.", 13, Look.Ink, 4);
        Add("Gear and uniques are not on that list. For those, point at the item in your stash and press Ctrl+C.", 12, Look.Quiet, 8);
    }

    private UIElement Row(string name, StashLine line, PriceBook prices)
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var remove = new Button { Content = "✕", Style = (Style)Application.Current.FindResource("Small"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Remove from this list" };
        remove.Click += (_, _) => Change(() => stash.Remove(name, line.Item.Name));
        Right(remove);
        if (line.Price is { } price)
        {
            Right(Beside(prices.ChaosText(price, line.Item.Count) ?? "", 12, Look.Quiet, 74));
            Right(Beside(prices.Text(price, line.Item.Count), 13.5, Look.Ink, 86, FontWeights.SemiBold));
            Right(Beside(line.Item.Count > 1 ? prices.Text(price, 1) + " each" : "", 12, Look.Quiet, 120));
        }
        if (Look.Icon(line.Item.Name) is { } icon)
            row.Children.Add(new Image { Source = icon, Width = 26, Height = 26, Margin = new Thickness(0, 0, 10, 0) });
        var title = ItemView.Text($"{line.Item.Count} x {line.Item.Name}", 13, Look.Ink);
        title.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(title);
        return row;

        void Right(UIElement part)
        {
            DockPanel.SetDock(part, Dock.Right);
            row.Children.Add(part);
        }
    }

    private static TextBlock Beside(string text, double size, System.Windows.Media.Brush colour, double width, FontWeight? weight = null)
    {
        var block = ItemView.Text(text, size, colour, weight);
        (block.Width, block.TextAlignment, block.VerticalAlignment) = (width, TextAlignment.Right, VerticalAlignment.Center);
        return block;
    }

    private void Change(Action change)
    {
        try
        {
            change();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            tell("The list could not be saved: " + e.Message);
        }
        Draw();
    }

    private static string Money(PriceBook prices, decimal divine) => prices.Text(new Price(divine, false), 1);

    private void Add(string text, double size, System.Windows.Media.Brush colour, double above, FontWeight? weight = null)
    {
        var block = ItemView.Text(text, size, colour, weight);
        block.Margin = new Thickness(0, above, 0, 0);
        page.Children.Add(block);
    }
}
