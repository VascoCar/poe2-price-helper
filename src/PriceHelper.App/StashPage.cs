using System.IO;
using System.Windows;
using System.Windows.Controls;
using PriceHelper.Core.Prices;
using PriceHelper.Core.Stash;

namespace PriceHelper.App;

/// <summary>Stash: what the player has, and what it surely sells for.</summary>
internal sealed class StashPage(StashList stash, Func<PriceBook?> book, Func<string?> league, Action<string> tell)
{
    private readonly StackPanel page = new() { Margin = new Thickness(22, 16, 22, 16) };

    public UIElement Build()
    {
        Draw();
        return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    }

    /// <summary>Takes over a list just read. Says what is still open.</summary>
    public string Take(IReadOnlyList<OwnedItem> read, PriceBook prices)
    {
        if (league() is not { } name)
            return "";
        Change(() => stash.Take(name, read, DateTimeOffset.Now));
        int unread = read.Count(r => r.Name is null || r.Count is null);
        int open = stash.Of(name, prices).Count(l => l.Trust is Trust.Unchecked or Trust.Estimate);
        return "Added to your stash list. Scroll down and press again for more"
            + (open > 0 ? $". {open} still need a price from the game" : "") + (unread > 0 ? $". {unread} could not be read" : "");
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
        var groups = lines.ToLookup(l => l.Trust);
        int kinds = lines.Count - groups[Trust.Money].Count(), sure = groups[Trust.Confirmed].Count();
        var sum = new StackPanel();
        sum.Children.Add(ItemView.Text(sure == 0 ? "No price checked yet" : Money(prices, groups[Trust.Confirmed].Sum(l => l.Divine)), 24, Look.Gold, FontWeights.Bold));
        sum.Children.Add(ItemView.Text($"{sure} of {kinds} kinds of items checked in the game. Only those are counted.", 12, Look.Quiet));
        head.Children.Add(sum);
        page.Children.Add(head);

        Group(Trust.Confirmed, "Sell these first", "Sell prices you saw in the game in the last 24 hours. The ratio can move, so look once more before a big sale.");
        Group(Trust.Unchecked, "Check these in the game", "Few or no trades, so nobody can say from here what they sell for. Those that may be worth most come first.");
        Group(Trust.Estimate, "Estimates", "Averages of many trades from poe.ninja. What you get for them can be less.");
        Group(Trust.Money, "Your money", null);
        Add("How to check a price", 13.5, Look.Gold, 18, FontWeights.SemiBold);
        Add("On the Currency Exchange, put the item under \"I Have\" and Exalted Orbs under \"I Want\", then press the reading key. The price goes into this list.", 13, Look.Ink, 6);
        Add("An item you have sold stays here until you remove it or start again.", 11.5, Look.Quiet, 8);
        Add("Read more of your stash", 13.5, Look.Gold, 16, FontWeights.SemiBold);
        Steps();

        void Group(Trust trust, string title, string? about)
        {
            if (!groups[trust].Any())
                return;
            Add(title, 13.5, Look.Gold, 18, FontWeights.SemiBold);
            if (about is not null)
                Add(about, 12, Look.Quiet, 2);
            foreach (var line in groups[trust])
                page.Children.Add(Row(name, line, prices));
        }
    }

    private void Steps()
    {
        Add("1.  Open the Currency Exchange, click \"I Have\" and choose \"Owned\".", 13, Look.Ink, 6);
        Add("2.  Press the reading key (F6 unless you changed it). Every stack in view is listed here.", 13, Look.Ink, 4);
        Add("3.  Scroll down and press it again, until you have seen everything. Nothing is counted twice.", 13, Look.Ink, 4);
        Add("Gear and uniques are not on that list. For those, point at the item in your stash and press Ctrl+C.", 12, Look.Quiet, 8);
    }

    private UIElement Row(string name, StashLine line, PriceBook prices)
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var remove = new Button { Content = "✕", Style = (Style)Application.Current.FindResource("Small"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Remove from this list" };
        remove.Click += (_, _) => Change(() => stash.Remove(name, line.Item.Name));
        Right(remove);
        if (line.Trust == Trust.Unchecked)
            Right(Beside(line.Price?.Traded is { } traded ? $"about {Math.Ceiling(traded):0} traded lately" : "no trades known", 12, Look.Quiet, 160));
        else if (line.Price is { } price)
        {
            var shown = price with { Thin = line.Trust == Trust.Estimate };
            Right(Beside(prices.ChaosText(price, line.Item.Count) ?? "", 12, Look.Quiet, 74));
            Right(Beside(prices.Text(shown, line.Item.Count), 13.5, Look.Ink, 86, FontWeights.SemiBold));
            Right(Beside(line.Item.Count > 1 ? prices.Text(shown, 1) + " each" : "", 12, Look.Quiet, 110));
            if (price.SoldAt is { } at)
                Right(Beside("seen " + at.LocalDateTime.ToString("HH:mm"), 12, Look.Quiet, 80));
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
