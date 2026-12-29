using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PriceHelper.Core.Farms;
using PriceHelper.Core.Items;
using PriceHelper.Core.Prices;

namespace PriceHelper.App;

/// <summary>Farms: route tips, a run with its loot, and what each farm has brought so far.</summary>
/// <param name="saved">A small choice kept on this PC, by name.</param>
internal sealed class FarmPage(FarmLog log, Func<PriceBook?> book, Func<string?> league, Func<string, string?> saved, Action<string, string> save, Action<string> tell)
{
    private readonly ListBox farms = new() { Style = (Style)Application.Current.FindResource("Plain"), FontSize = 13 };
    private readonly StackPanel page = new() { Margin = new Thickness(22, 16, 22, 16) };
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private TextBlock? time;
    private CurrentRun? run;
    private string runLeague = "";

    public UIElement Build()
    {
        foreach (var farm in Farm.All)
            farms.Items.Add(new ListBoxItem { Tag = farm });
        farms.SelectedIndex = 0;
        farms.SelectionChanged += (_, _) => Draw();
        clock.Tick += (_, _) => ShowTime();
        var all = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(190) }, new ColumnDefinition() } };
        all.Children.Add(new Border { Child = farms, BorderBrush = Look.Colour("Line"), BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(8, 10, 4, 10) });
        var scroll = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        Grid.SetColumn(scroll, 1);
        all.Children.Add(scroll);
        Draw();
        return all;
    }

    private Farm Chosen => (Farm)((ListBoxItem)farms.SelectedItem).Tag;

    /// <summary>Counts a copied item as loot of the run going on. Null when there is no run.</summary>
    public string? Count(CopiedItem item, PriceBook prices)
    {
        if (run is null)
            return null;
        run.Add(item, prices);
        Draw();
        return $"Loot of your {run.Farm} run: {Money(run.Divine)}" + (run.Unpriced > 0 ? $", {run.Unpriced} without a price" : "");
    }

    /// <summary>Shows everything again, after a change of prices or league.</summary>
    public void Draw()
    {
        if (page.IsKeyboardFocusWithin && Keyboard is TextBox)
            return; // never take the text away while the player types
        foreach (ListBoxItem row in farms.Items)
        {
            var farm = (Farm)row.Tag;
            var lines = new StackPanel();
            lines.Children.Add(ItemView.Text(farm.Name, 13.5, Look.Ink));
            if (league() is { } name && log.Of(name, farm.Name) is { } so)
                lines.Children.Add(ItemView.Text(Money(so.PerHour) + " per hour", 11.5, so.PerHour < 0 ? Look.Warn : Look.Gold));
            row.Content = lines;
        }
        page.Children.Clear();
        time = null;
        var chosen = Chosen;
        Add(chosen.Name, 18, Look.Ink, 0, FontWeights.SemiBold);
        Add("Sells: " + chosen.Sells, 12.5, Look.Quiet, 2);
        if (run is not null && run.Farm == chosen.Name)
            DrawRun(run);
        else
            DrawStart(chosen);
        DrawTips("Route tips for " + chosen.Name.ToLowerInvariant(), chosen.Tips);
        DrawTips("On any open map", Farm.OpenMap);
        Add("From guides for patch 1.0, not yet tried by us in the game.", 11.5, Look.Quiet, 8);
    }

    private static object? Keyboard => System.Windows.Input.Keyboard.FocusedElement;

    private void DrawStart(Farm farm)
    {
        if (run is not null)
        {
            Add($"A {run.Farm} run is going on. Finish it before you start another.", 12.5, Look.Warn, 12);
            DrawResults(farm);
            return;
        }
        var line = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        var label = ItemView.Text("One run costs you", 13, Look.Ink);
        label.VerticalAlignment = VerticalAlignment.Center;
        var cost = Amount(saved(CostFile(farm)) ?? "0");
        var start = Push("Start a run");
        start.Margin = new Thickness(16, 0, 0, 0);
        start.Click += (_, _) =>
        {
            if (book() is not { ExaltedPerDivine: > 0 } prices || league() is not { } name)
            {
                tell("Prices are still loading, try again in a few seconds.");
                return;
            }
            if (FarmLog.Amount(cost.Text) is not { } exalted)
            {
                tell("Please type the cost as a number, such as 12.5.");
                return;
            }
            save(CostFile(farm), cost.Text.Trim());
            runLeague = name;
            run = new CurrentRun(farm.Name, exalted / prices.ExaltedPerDivine, DateTimeOffset.Now);
            clock.Start();
            start.Focus(); // out of the text box, so that the page may be drawn again
            Draw();
        };
        foreach (var part in new UIElement[] { label, cost, Unit("ex"), start })
            line.Children.Add(part);
        page.Children.Add(line);
        Add("Tablets, waystones, logbooks and entry items. During the run, press Ctrl+C on what you find and it is added up.", 12, Look.Quiet, 6);
        DrawResults(farm);
    }

    private void DrawRun(CurrentRun now)
    {
        var head = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        var finish = Push("Finish run");
        finish.Click += (_, _) => End(keep: true);
        var drop = Push("Throw away");
        drop.Margin = new Thickness(8, 0, 0, 0);
        drop.Click += (_, _) => End(keep: false);
        foreach (var button in new[] { drop, finish })
        {
            DockPanel.SetDock(button, Dock.Right);
            head.Children.Add(button);
        }
        var sum = new StackPanel();
        sum.Children.Add(ItemView.Text(Money(now.Divine), 24, Look.Gold, FontWeights.Bold));
        time = ItemView.Text("", 12, Look.Quiet);
        sum.Children.Add(time);
        head.Children.Add(sum);
        page.Children.Add(head);
        ShowTime();
        if (now.Loot.Count == 0)
            Add("Nothing counted yet. In the game, point at your loot and press Ctrl+C.", 12.5, Look.Quiet, 8);
        foreach (var loot in now.Loot)
            page.Children.Add(Row(loot));
    }

    private UIElement Row(Loot loot)
    {
        var line = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var steps = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (sign, by) in new[] { ("−", -1), ("+", 1) })
        {
            var step = Small(sign);
            step.Width = 24;
            step.Click += (_, _) =>
            {
                loot.Change(by);
                Draw();
            };
            steps.Children.Add(step);
        }
        DockPanel.SetDock(steps, Dock.Right);
        line.Children.Add(steps);
        UIElement worth;
        if (loot.Each is { } each)
        {
            var text = ItemView.Text(Money(each * loot.Count), 13, Look.Ink, FontWeights.SemiBold);
            text.Margin = new Thickness(0, 0, 12, 0);
            text.VerticalAlignment = VerticalAlignment.Center;
            worth = text;
        }
        else
        {
            // No average price: the player can say what it is worth.
            var typed = Amount("");
            typed.ToolTip = "What one is worth, in Exalted Orbs";
            void Take()
            {
                if (FarmLog.Amount(typed.Text) is { } exalted && book() is { ExaltedPerDivine: > 0 } prices)
                    loot.Each = exalted / prices.ExaltedPerDivine;
            }
            typed.KeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                    farms.Focus(); // leaving the box takes the number
            };
            typed.LostKeyboardFocus += (_, _) =>
            {
                Take();
                farms.Dispatcher.BeginInvoke(Draw); // once the focus has really moved
            };
            var box = new StackPanel { Orientation = Orientation.Horizontal, Children = { typed, Unit("ex") }, Margin = new Thickness(0, 0, 12, 0) };
            worth = box;
        }
        DockPanel.SetDock(worth, Dock.Right);
        line.Children.Add(worth);
        var name = ItemView.Text(loot.Count == 1 ? loot.Item.Title : $"{loot.Count} x {loot.Item.Title}", 13, loot.Count == 0 ? Look.Quiet : Look.Ink);
        name.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(name);
        return line;
    }

    private void End(bool keep)
    {
        clock.Stop();
        try
        {
            if (keep && run is not null)
                log.Add(run.Finish(runLeague, DateTimeOffset.Now));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            tell("The run could not be saved: " + e.Message);
        }
        run = null;
        Draw();
    }

    private void DrawResults(Farm farm)
    {
        if (league() is not { } name || log.Of(name, farm.Name) is not { } so)
            return;
        Add($"{Money(so.PerHour)} per hour", 24, so.PerHour < 0 ? Look.Warn : Look.Gold, 14, FontWeights.Bold);
        Add($"{Money(so.PerRun)} per run, over {so.Runs} {(so.Runs == 1 ? "run" : "runs")}. Loot at the prices of that day, cost taken off." + (so.Runs < 5 ? " Few runs, so luck counts a lot." : ""), 12, Look.Quiet, 0);
        foreach (var past in log.Runs(name, farm.Name).Take(5).ToArray())
        {
            var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var remove = Small("✕");
            remove.ToolTip = "Remove this run";
            remove.Click += (_, _) =>
            {
                log.Remove(past);
                Draw();
            };
            DockPanel.SetDock(remove, Dock.Right);
            line.Children.Add(remove);
            line.Children.Add(ItemView.Text($"{past.Started.LocalDateTime:d MMM HH:mm}   {Money(past.Profit)} in {past.Seconds / 60.0:0.#} min" + (past.Unpriced > 0 ? $", {past.Unpriced} without a price" : ""), 12.5, Look.Ink));
            page.Children.Add(line);
        }
    }

    private void DrawTips(string title, IReadOnlyList<string> tips)
    {
        Add(title, 13.5, Look.Gold, 20, FontWeights.SemiBold);
        foreach (var tip in tips)
        {
            var line = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
            var dot = ItemView.Text("•", 13, Look.Quiet);
            dot.Width = 14;
            line.Children.Add(dot);
            line.Children.Add(ItemView.Text(tip, 13, Look.Ink));
            page.Children.Add(line);
        }
    }

    private void ShowTime()
    {
        if (time is not null && run is not null)
            time.Text = $"{DateTimeOffset.Now - run.Started:h\\:mm\\:ss} so far" + (run.Unpriced > 0 ? $", {run.Unpriced} without a price" : "");
    }

    private string Money(decimal divine)
    {
        if (book() is not { ExaltedPerDivine: > 0 } prices)
            return "...";
        return (divine < 0 ? "-" : "") + prices.Text(new Price(Math.Abs(divine), false), 1);
    }

    private static string CostFile(Farm farm) => "cost-" + farm.Name.ToLowerInvariant().Replace(' ', '-') + ".txt";

    private void Add(string text, double size, System.Windows.Media.Brush colour, double above, FontWeight? weight = null)
    {
        var block = ItemView.Text(text, size, colour, weight);
        block.Margin = new Thickness(0, above, 0, 0);
        page.Children.Add(block);
    }

    private static TextBox Amount(string text) => new() { Text = text, Width = 74, Margin = new Thickness(10, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };

    private static TextBlock Unit(string text)
    {
        var unit = ItemView.Text(text, 13, Look.Quiet);
        unit.VerticalAlignment = VerticalAlignment.Center;
        return unit;
    }

    private static Button Push(string text) => new() { Content = text, Style = (Style)Application.Current.FindResource("Push"), VerticalAlignment = VerticalAlignment.Center };

    private static Button Small(string text) => new() { Content = text, Style = (Style)Application.Current.FindResource("Small"), Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
}
