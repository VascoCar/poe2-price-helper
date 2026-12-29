using System.Windows;
using System.Windows.Controls;
using PriceHelper.Core.Items;

namespace PriceHelper.App;

/// <summary>The list of prefixes and suffixes to tick and loosen, and the button that opens the trade site with them.</summary>
internal static class SimilarView
{
    public static StackPanel Build(SimilarSearch search, Action openTrade)
    {
        var all = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        all.Children.Add(ItemView.Text("Tick what makes it valuable", 12.5, Look.Quiet));
        var redraw = new List<Action>();
        foreach (var row in search.Rows)
            all.Children.Add(Row(row, redraw));

        all.Children.Add(Choice("Values", [("Same", 0), ("-10%", 10), ("-20%", 20), ("Any", 100)], () => search.Looseness, percent =>
        {
            search.Loosen(percent);
            redraw.ForEach(r => r());
        }));
        all.Children.Add(Choice("Must have", [("All", 0), ("All but 1", 1), ("All but 2", 2)], () => search.MayMiss, miss => search.MayMiss = miss));

        var open = new Button { Content = "Find similar items", Style = (Style)Application.Current.FindResource("Push"), Margin = new Thickness(0, 12, 0, 0), Focusable = false, BorderBrush = Look.Gold, Foreground = Look.Gold };
        open.Click += (_, _) => openTrade();
        all.Children.Add(open);
        var hint = ItemView.Text("Opens the official trade site, cheapest first." + (search.Rows.Any(r => r.Modifier.Side is not null) ? "" : " Copy with Ctrl+Alt+C to see which are prefixes and which are suffixes."), 11.5, Look.Quiet);
        hint.Margin = new Thickness(0, 6, 0, 0);
        all.Children.Add(hint);
        return all;
    }

    private static UIElement Row(SimilarRow row, List<Action> redraw)
    {
        bool known = row.Modifier.Ids.Count > 0;
        var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        if (known && row.HasLimit)
        {
            var steps = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            foreach (var (sign, direction) in new[] { ("−", -1), ("+", 1) })
            {
                var step = Small(sign);
                step.Width = 24;
                step.Click += (_, _) =>
                {
                    row.Step(direction);
                    redraw.ForEach(r => r());
                };
                steps.Children.Add(step);
            }
            DockPanel.SetDock(steps, Dock.Right);
            line.Children.Add(steps);
        }
        var words = new StackPanel();
        words.Children.Add(ItemView.Text(row.Modifier.Text, 12.5, known ? Look.Ink : Look.Quiet));
        var below = ItemView.Text("", 11.5, Look.Quiet);
        void Draw()
        {
            below.Text = string.Join(" · ", new[] { row.Modifier.Side, known ? row.Limit : "the trade site can't look for this" }.Where(t => t is not null));
            below.Visibility = below.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Draw();
        redraw.Add(Draw);
        words.Children.Add(below);
        var tick = new CheckBox { Content = words, IsChecked = row.Ticked, IsEnabled = known, Focusable = false, Cursor = System.Windows.Input.Cursors.Hand };
        tick.Click += (_, _) => row.Ticked = tick.IsChecked == true;
        line.Children.Add(tick);
        return line;
    }

    private static UIElement Choice(string name, (string Text, int Value)[] choices, Func<int> current, Action<int> choose)
    {
        var line = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var label = ItemView.Text(name, 12, Look.Quiet);
        label.Width = 62;
        label.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(label);
        var buttons = new WrapPanel();
        void Draw()
        {
            foreach (var (button, choice) in buttons.Children.Cast<Button>().Zip(choices))
                button.Foreground = choice.Value == current() ? Look.Gold : Look.Quiet;
        }
        foreach (var (text, value) in choices)
        {
            var button = Small(text);
            button.Click += (_, _) =>
            {
                choose(value);
                Draw();
            };
            buttons.Children.Add(button);
        }
        Draw();
        line.Children.Add(buttons);
        return line;
    }

    private static Button Small(string text) => new() { Content = text, Style = (Style)Application.Current.FindResource("Small"), Margin = new Thickness(0, 0, 4, 0), Focusable = false };
}
