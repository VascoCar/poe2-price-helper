using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using PriceHelper.Core;
using PriceHelper.Core.Exchange;
using PriceHelper.Core.Items;
using PriceHelper.Core.Prices;
using PriceHelper.Core.Stash;

namespace PriceHelper.App;

/// <summary>
/// The window over the game: price list, checked items, settings. It also holds the keys and the reading.
/// It sits in the taskbar, so it can always be found again.
/// </summary>
internal sealed partial class MainWindow : Window
{
    private const int HotKeyMessage = 0x0312, ClipboardMessage = 0x031D, ReadKey = 1, PanelKey = 2;
    private const uint NoRepeat = 0x4000, FirstFunctionKey = 0x70;
    private const string Everything = "All items";
    private static readonly TimeSpan Usual = TimeSpan.FromMinutes(10), Soon = TimeSpan.FromSeconds(20);

    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Poe2PriceHelper");

    private readonly Overlay overlay = new();
    private readonly Card card = new();
    private readonly ObservableCollection<Row> seen = [];
    private readonly DispatcherTimer refresh = new() { Interval = Usual };
    private readonly NinjaSource source = new(Path.Combine(Folder, "prices"));
    private readonly Task<ScreenReader> reader = Task.Run(() =>
    {
        var ready = new ScreenReader(Path.Combine(AppContext.BaseDirectory, "data"));
        ready.WarmUp();
        return ready;
    });
    private readonly Lazy<ModifierNames> modifierNames = new(() => new(Path.Combine(AppContext.BaseDirectory, "data")));
    private readonly Updater updater = new();
    private readonly SeenPrices seenPrices = new(Path.Combine(Folder, "seen-prices.json"));
    private readonly FarmPage farming;
    private readonly StashPage stash;
    private PriceBook? book;
    private uint seenClipboard = Windows.GetClipboardSequenceNumber();
    private nint game;
    private CancellationTokenSource? load;
    private Task loading = Task.CompletedTask;
    private bool reading, usingKeys, updateNow;

    public MainWindow()
    {
        InitializeComponent();
        for (int n = 5; n <= 11; n++)
        {
            ReadBox.Items.Add("F" + n);
            PanelBox.Items.Add("F" + n);
        }
        ReadBox.SelectedItem = SavedKey("key.txt", "F6");
        PanelBox.SelectedItem = SavedKey("panel-key.txt", "F7");
        CopyShows.IsChecked = Saved("copy-shows.txt") != "no";
        KeepWhere.Text = "Saved in " + Path.Combine(Folder, "pictures") + " and never sent anywhere.";
        Categories.ItemsSource = NinjaSource.CategoryNames.Prepend(Everything);
        Categories.SelectedIndex = 0;
        CheckedItems.ItemsSource = seen;
        farming = new(new(Path.Combine(Folder, "farm-runs.json")), () => book, () => League.SelectedItem as string, Saved, Save, text => Status.Text = text);
        FarmsPage.Content = farming.Build();
        stash = new(new(Path.Combine(Folder, "stash.json")), () => book, () => League.SelectedItem as string, text => Status.Text = text);
        StashPlace.Content = stash.Build();

        ReadBox.SelectionChanged += (_, _) => UseKeys();
        PanelBox.SelectionChanged += (_, _) => UseKeys();
        League.SelectionChanged += (_, _) => ChangeLeague();
        Header.MouseLeftButtonDown += (_, _) => DragMove();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape)
                HidePanel();
        };
        refresh.Tick += (_, _) => LoadPrices();
        refresh.Start();
        Loaded += (_, _) => { LoadPrices(); Search.Focus(); _ = CheckForUpdateAsync(); };
        Closed += (_, _) =>
        {
            updater.InstallAfterExit(restart: updateNow);
            Application.Current.Shutdown();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        nint window = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(window)!.AddHook(OnMessage);
        _ = Windows.AddClipboardFormatListener(window);
        UseKeys();
    }

    private nint OnMessage(nint window, int message, nint wide, nint @long, ref bool handled)
    {
        if (message == HotKeyMessage)
        {
            handled = true;
            if (wide == PanelKey)
                TogglePanel();
            else
                _ = ReadOnceAsync();
        }
        // Windows says that something was copied. It is looked at once, and only when the game is in front:
        // then the player pressed Ctrl+C there.
        else if (message == ClipboardMessage && CopyShows.IsChecked == true && Windows.GameInFront() is { } area && NewlyCopied() is { } item)
        {
            if (book is { } current)
                Check(area, item, current);
            else
                overlay.Message(area, "Prices are still loading, try again in a few seconds");
        }
        return 0;
    }

    // ---- Pages

    private void ShowPage(object sender, RoutedEventArgs e)
    {
        if (SettingsPage is null)
            return; // still being built
        PricesPage.Visibility = Shown(PricesTab);
        CheckedPage.Visibility = Shown(CheckedTab);
        FarmsPage.Visibility = Shown(FarmsTab);
        StashPlace.Visibility = Shown(StashTab);
        SettingsPage.Visibility = Shown(SettingsTab);

        static Visibility Shown(RadioButton tab) => tab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        // A search looks everywhere, whatever category was open.
        if (Search.Text.Trim().Length > 0 && Categories.SelectedIndex != 0)
            Categories.SelectedIndex = 0; // lists again
        else
            List();
    }

    private void OnCategory(object sender, SelectionChangedEventArgs e)
    {
        if (Categories.SelectedIndex > 0)
            Search.Clear();
        List();
    }

    private void List()
    {
        if (Items is null)
            return;
        var text = Search.Text.Trim();
        if (book is not { } current)
        {
            Items.ItemsSource = null;
            Nothing.Text = "Loading prices...";
            Nothing.Visibility = Visibility.Visible;
            return;
        }
        var category = Categories.SelectedItem as string;
        var listed = text.Length > 0 ? current.Search(text, 200) : current.All.Where(l => category == Everything || l.Category == category);
        var rows = listed.Select(l => new Row(l.Name, current.Text(l.Price, 1), current.ChaosText(l.Price, 1), l.Price, ItemToShow.Of(l, current))).ToArray();
        Items.ItemsSource = rows;
        if (rows.Length > 0)
            Items.ScrollIntoView(rows[0]);
        Nothing.Text = text.Length > 0 ? "Nothing with that name has a price in this league." : "Nothing here has a price in this league yet.";
        Nothing.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnItem(object sender, SelectionChangedEventArgs e) => ShowDetail(Detail, Items);

    private void OnCheckedItem(object sender, SelectionChangedEventArgs e) => ShowDetail(CheckedDetail, CheckedItems);

    private void ShowDetail(Border where, ListBox list)
    {
        if (list.SelectedItem is Row row && book is { } current)
        {
            // A rare with many modifiers is higher than the panel.
            where.Child = new ScrollViewer { Content = ItemView.Build(row.Item, current, 236, () => OpenTrade(row.Item)), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 14, 0), Focusable = false };
            where.Visibility = Visibility.Visible;
        }
        else
            where.Visibility = Visibility.Collapsed;
    }

    private void OpenTrade(ItemToShow item)
    {
        if (League.SelectedItem is not string name)
            return;
        card.Clear();
        Process.Start(new ProcessStartInfo((item.Similar?.Page(name) ?? ItemCheck.TradePage(item.Copied, name, book)).AbsoluteUri) { UseShellExecute = true });
    }

    private void OnCopyShows(object sender, RoutedEventArgs e) => Save("copy-shows.txt", CopyShows.IsChecked == true ? "yes" : "no");

    private void OnHide(object sender, RoutedEventArgs e) => HidePanel();

    private void OnQuit(object sender, RoutedEventArgs e) => Close();

    // Once at the start, and when the player asks. A new version is put in place when the app closes, never while it is in use.
    private async Task CheckForUpdateAsync()
    {
        UpdateButton.IsEnabled = false;
        VersionText.Text = updater.Looking;
        VersionText.Text = await updater.FetchAsync();
        UpdateButton.Content = updater.Ready ? "Restart and update" : "Find updates";
        UpdateButton.IsEnabled = true;
    }

    private void OnUpdate(object sender, RoutedEventArgs e)
    {
        if (!updater.Ready)
        {
            _ = CheckForUpdateAsync();
            return;
        }
        updateNow = true;
        Close();
    }

    private void TogglePanel()
    {
        if (WindowState != WindowState.Minimized && IsActive)
        {
            HidePanel();
            return;
        }
        game = Windows.GameInFront() is null ? 0 : Windows.GetForegroundWindow();
        overlay.Clear();
        card.Clear();
        WindowState = WindowState.Normal;
        Activate();
        PricesTab.IsChecked = true;
        Search.Focus();
        Search.SelectAll();
    }

    // Back to where the player was, so that no Alt+Tab is needed.
    private void HidePanel()
    {
        WindowState = WindowState.Minimized;
        if (game != 0)
            Windows.SetForegroundWindow(game);
    }

    // ---- Keys and choices

    // Windows tells us only about these two keys, and only when they are pressed.
    private void UseKeys()
    {
        if (usingKeys)
            return;
        usingKeys = true;
        nint window = new WindowInteropHelper(this).Handle;
        string? taken = null;
        foreach (var (id, box, file) in new[] { (ReadKey, ReadBox, "key.txt"), (PanelKey, PanelBox, "panel-key.txt") })
        {
            Windows.UnregisterHotKey(window, id);
            var name = (string)box.SelectedItem;
            if (!Windows.RegisterHotKey(window, id, NoRepeat, FirstFunctionKey + uint.Parse(name[1..]) - 1))
                taken = name;
            Save(file, name);
        }
        Status.Text = taken is null ? "" : $"{taken} is already in use. Please choose another key in Settings.";
        usingKeys = false;
    }

    private string SavedKey(string file, string usual) => Saved(file) is { } saved && ReadBox.Items.Contains(saved) ? saved : usual;

    private static string? Saved(string name)
    {
        var file = Path.Combine(Folder, name);
        return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
    }

    private void Save(string name, string value)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, name), value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Your choice could not be saved: " + e.Message;
        }
    }

    // Prices of the old league must never be shown for the new one.
    private void ChangeLeague()
    {
        if (League.SelectedItem is not string chosen || chosen == Saved("league.txt") && book is not null)
            return;
        Save("league.txt", chosen);
        book = null;
        seen.Clear();
        overlay.Clear();
        card.Clear();
        List();
        farming.Draw();
        stash.Draw();
        LoadPrices();
    }

    // ---- One item

    /// <summary>The item the player copied since we last looked, or null.</summary>
    private CopiedItem? NewlyCopied()
    {
        uint now = Windows.GetClipboardSequenceNumber();
        if (now == seenClipboard)
            return null;
        try
        {
            var item = CopiedItem.Parse(Clipboard.ContainsText() ? Clipboard.GetText() : null);
            seenClipboard = now;
            return item;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null; // another program holds the clipboard; the next press tries again
        }
    }

    private void Check(OpenCvSharp.Rect area, CopiedItem item, PriceBook current)
    {
        var shown = ItemToShow.Of(item, current, modifierNames.Value);
        // One line per item, the latest on top; some copies are also announced twice.
        if (seen.FirstOrDefault(r => r.Item.Copied == item) is { } before)
            seen.Remove(before);
        seen.Insert(0, new Row(item.Count > 1 ? $"{item.Count} x {item.Title}" : item.Title, shown.Check.Price ?? "no price",
            shown.Check is { Price: not null, Found: { } found } ? current.ChaosText(found, item.Count) : null, shown.Check.Found, shown));
        NoneChecked.Visibility = Visibility.Collapsed;
        overlay.Clear();
        var content = ItemView.Build(shown, current, Card.ContentWidth, () => OpenTrade(shown));
        if (farming.Count(item, current) is { } counted)
            content.Children.Add(new TextBlock { Text = counted, FontSize = 12.5, Foreground = Look.Gold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        card.Show(area, Windows.Mouse(), content);
    }

    // ---- A reward window

    private async Task ReadOnceAsync()
    {
        if (reading)
            return;
        reading = true;
        try
        {
            if (Windows.GameInFront() is not { } game)
            {
                Status.Text = "The game was not in front, so nothing was read.";
                return;
            }
            if (book is not { } current)
            {
                Tell(game, "Prices are still loading, try again in a few seconds");
                return;
            }
            if (NewlyCopied() is { } item)
            {
                Check(game, item, current);
                return;
            }
            var watch = Stopwatch.StartNew();
            WindowState = WindowState.Minimized; // the panel must not cover what is read
            overlay.Clear();
            card.Clear();
            _ = Windows.DwmFlush(); // our labels are off the screen from here on
            using var picture = Windows.Capture(game);
            long captured = watch.ElapsedMilliseconds;
            overlay.Message(game, "Reading...");
            long waited = 0;
            var (labels, offer, owned) = await Task.Run<(IReadOnlyList<ScreenLabel>, ExchangeOffer?, IReadOnlyList<OwnedItem>)>(async () =>
            {
                var ready = await reader;
                waited = watch.ElapsedMilliseconds;
                // Before the reward windows: names on the Currency Exchange could be taken for rewards.
                if (ready.ReadExchange(picture, current) is { } seen)
                    return ([], seen, []);
                if (ready.ReadOwned(picture, current) is { Count: > 0 } list)
                    return (ScreenReader.Labels(list, current), null, list);
                var rewards = ready.Read(picture, current);
                return (rewards, null, []);
            });
            long done = watch.ElapsedMilliseconds;
            if (offer is not null)
                Remember(game, offer);
            else if (owned.Count > 0)
            {
                overlay.Show(game, labels, stash.Take(owned, current));
                Status.Text = $"Last read: {owned.Count} stacks, in {done / 1000.0:0.0} s. See the page Stash.";
            }
            else if (labels.Count > 0)
            {
                overlay.Show(game, labels, labels.Any(l => !l.Priced && l.Text != "?")
                    ? "No sure price for some. Look them up once on the Currency Exchange with the same key, and they count for an hour" : null);
                Status.Text = $"Last read: {labels.Count} rewards, {labels.Count(l => !l.Priced)} without a sure price, in {done / 1000.0:0.0} s.";
            }
            else
                Tell(game, "No reward window, Currency Exchange offer or list of what you own could be read. For one item, point at it and press Ctrl+C");
            Log($"{game.Width}x{game.Height}, {labels.Count} labels, offer {offer}: picture {captured} ms, waiting for the reader {waited - captured} ms, reading {done - waited} ms, showing {watch.ElapsedMilliseconds - done} ms");
            if (Keep.IsChecked == true)
                await Task.Run(() => File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(Folder, "pictures")).FullName, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png"), picture.ToBytes(".png")));
        }
        catch (Exception e)
        {
            overlay.Clear();
            Status.Text = "Reading failed: " + e.Message;
            Log(e.ToString());
        }
        finally
        {
            reading = false;
        }
    }

    // The game's own ratio is the real price, so it goes before poe.ninja's average from now on.
    private void Remember(OpenCvSharp.Rect game, ExchangeOffer offer)
    {
        var ratio = $"Market ratio {offer.Want} : {offer.Have}";
        if (book is not { } current || League.SelectedItem is not string name || SeenPrices.From(offer, current, name, DateTimeOffset.Now) is not { } price)
        {
            Tell(game, $"{ratio}: not used. Put the item on one side and Exalted, Chaos or Divine Orbs on the other");
            return;
        }
        try
        {
            seenPrices.Add(price);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log("seen prices: " + e.Message);
        }
        current.Use(seenPrices.Of(name, DateTimeOffset.Now));
        List();
        stash.Draw();
        overlay.Clear();
        card.Show(game, Windows.Mouse(), ItemView.Build(ItemToShow.Of(price.Item, ratio + (price.Selling ? ", selling" : ", buying. Swap the two sides for the sell price"), current), current, Card.ContentWidth, () => { }));
        Status.Text = $"{price.Item}: {ratio.ToLowerInvariant()}, {(price.Selling ? "selling" : "buying")}";
    }

    // The player looks at the game, not at this window.
    private void Tell(OpenCvSharp.Rect game, string text)
    {
        overlay.Message(game, text);
        Status.Text = text + ".";
    }

    // How long each step took on this PC; the only way to see why it is slow somewhere else.
    internal static void Log(string text)
    {
        try
        {
            var file = Path.Combine(Directory.CreateDirectory(Folder).FullName, "log.txt");
            if (new FileInfo(file) is { Exists: true, Length: > 200_000 })
                File.Delete(file);
            File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // A newer load ends the one before it, so the last chosen league always wins.
    private void LoadPrices()
    {
        load?.Cancel();
        load = new CancellationTokenSource();
        loading = LoadPricesAsync(loading, load.Token);
    }

    private async Task LoadPricesAsync(Task before, CancellationToken token)
    {
        await before;
        if (token.IsCancellationRequested)
            return;
        try
        {
            if (book is null)
                Status.Text = "Loading prices...";
            if (League.Items.Count == 0)
            {
                var leagues = await source.LeaguesAsync(token);
                foreach (var name in leagues)
                    League.Items.Add(name);
                // Choosing it starts the load, which ends this one.
                League.SelectedItem = NinjaSource.PickLeague(leagues, Saved("league.txt"));
                return;
            }
            var chosen = (string)League.SelectedItem;
            var watch = Stopwatch.StartNew();
            var loaded = await Task.Run(() => source.LoadAsync(chosen, early => Dispatcher.Invoke(() => { if (!token.IsCancellationRequested) Use(chosen, early); }), token), token);
            token.ThrowIfCancellationRequested();
            Use(chosen, loaded);
            Log($"prices of {chosen}: {loaded.Book.Count}, {loaded.Missing} categories missing, {watch.ElapsedMilliseconds} ms");
            AskAgain(good: loaded.Missing == 0);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (book is null)
                Status.Text = "Prices could not be loaded, trying again soon: " + e.Message;
            Log("prices: " + e.Message);
            AskAgain(good: false);
        }
    }

    private void Use(string name, Loaded loaded)
    {
        book = loaded.Book;
        book.Use(seenPrices.Of(name, DateTimeOffset.Now));
        List();
        farming.Draw();
        stash.Draw();
        Status.Text = $"{book.Rate}.  {book.Count} prices from poe.ninja, checked at {loaded.CheckedAt.LocalDateTime:HH:mm} on {loaded.CheckedAt.LocalDateTime:d MMM}"
            + (loaded.Missing > 0 ? $". {loaded.Missing} categories did not load, trying again soon" : "");
    }

    // After a failure soon, then less and less often.
    private void AskAgain(bool good) =>
        refresh.Interval = good ? Usual : refresh.Interval == Usual ? Soon : TimeSpan.FromSeconds(Math.Min(refresh.Interval.TotalSeconds * 2, Usual.TotalSeconds - 1));
}
