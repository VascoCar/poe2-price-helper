using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PriceHelper.Core.Prices;

/// <param name="CheckedAt">When poe.ninja last confirmed this answer; the app shows it as the age of the prices.</param>
public sealed record Answer(string Body, DateTimeOffset CheckedAt);

/// <param name="CheckedAt">Age of the oldest category in the book.</param>
/// <param name="Missing">Categories that could not be brought up to date; ask again soon.</param>
public sealed record Loaded(PriceBook Book, DateTimeOffset CheckedAt, int Missing);

/// <summary>Asks poe.ninja politely: at most hourly per category, a few at a time, and only for what changed.</summary>
public sealed class NinjaSource(string cacheFolder, HttpMessageHandler handler, TimeProvider clock) : IDisposable
{
    // PoE2 prices change about once an hour there.
    private static readonly TimeSpan MaximumAge = TimeSpan.FromMinutes(60);

    public static readonly string[] ExchangeTypes = ["Currency", "Ritual", "Expedition", "Verisium", "Runes", "UncutGems", "LineageSupportGems", "Fragments", "Essences", "SoulCores", "Idols", "Delirium", "Breach", "Abyss", "Forgemarks"];
    public static readonly string[] UniqueTypes = ["UniqueArmours", "UniqueWeapons", "UniqueAccessories", "UniqueJewels", "UniqueFlasks", "UniqueCharms", "UniqueSanctumRelics", "UniqueTablets", "PrecursorTablets"];

    /// <summary>How the app calls them, in the same order: exchange types, then unique types.</summary>
    public static readonly string[] CategoryNames = ["Currency", "Ritual omens", "Expedition", "Verisium", "Runes", "Uncut gems", "Lineage gems", "Fragments", "Essences", "Soul cores", "Idols", "Delirium", "Breach", "Abyss", "Forgemarks",
        "Unique armour", "Unique weapons", "Unique accessories", "Unique jewels", "Unique flasks", "Unique charms", "Unique relics", "Unique tablets", "Tablets"];

    private sealed record Cached(string Body, DateTimeOffset CheckedAt, string? Tag);

    private readonly HttpClient client = new(handler) { BaseAddress = new Uri("https://poe.ninja"), Timeout = TimeSpan.FromSeconds(10) };
    private readonly SemaphoreSlim turn = new(4);

    public NinjaSource(string cacheFolder) : this(cacheFolder, new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }, TimeProvider.System) { }

    public async Task<string[]> LeaguesAsync(CancellationToken token)
    {
        var answer = await GetAsync("/poe2/api/economy/leagues", token);
        using var leagues = JsonDocument.Parse(answer.Body);
        return leagues.RootElement.EnumerateArray().Select(l => l.GetProperty("name").GetString()!).ToArray();
    }

    /// <summary>The saved league while it runs, else the current Hardcore league, else a permanent one.</summary>
    public static string PickLeague(IReadOnlyList<string> leagues, string? saved) =>
        saved is not null && leagues.Contains(saved) ? saved
        : leagues.FirstOrDefault(l => l.StartsWith("HC ") && l != "HC Early Access")
            ?? leagues.FirstOrDefault(l => l == "Hardcore")
            ?? leagues[0];

    /// <summary>
    /// All prices of a league. Saved prices, however old, come first through <paramref name="early"/>,
    /// so the app can be used at once. A category that fails is counted and does not hold up the others.
    /// </summary>
    public async Task<Loaded> LoadAsync(string league, Action<Loaded>? early, CancellationToken token)
    {
        var paths = ExchangeTypes.Select(t => Path("exchange/current/", t)).Concat(UniqueTypes.Select(t => Path("stash/current/item/", t))).ToArray();
        var saved = await Task.WhenAll(paths.Select(p => ReadAsync(FileOf(p), token)));
        if (early is not null && saved.Any(s => s is not null) && saved.Any(s => !Fresh(s)))
            early(Build(saved.Select(s => s is null ? null : new Answer(s.Body, s.CheckedAt)).ToArray(), 0));

        int failed = 0;
        var answers = await Task.WhenAll(paths.Select(async (path, i) =>
        {
            try
            {
                return await GetAsync(path, token);
            }
            catch (Exception e) when (!token.IsCancellationRequested && e is (HttpRequestException or IOException or TaskCanceledException))
            {
                Interlocked.Increment(ref failed);
                return null;
            }
        }));
        if (answers.All(a => a is null))
            throw new HttpRequestException("poe.ninja did not answer.");
        return Build(answers, failed);

        string Path(string part, string type) => $"/poe2/api/economy/{part}overview?league={Uri.EscapeDataString(league)}&type={type}";
    }

    private static Loaded Build(Answer?[] answers, int failed)
    {
        var book = new PriceBook();
        for (int i = 0; i < answers.Length; i++)
            if (answers[i] is { } answer)
            {
                if (i < ExchangeTypes.Length)
                    book.AddExchange(answer.Body, CategoryNames[i]);
                else
                    book.AddUniques(answer.Body, CategoryNames[i]);
            }
        return new(book, answers.Where(a => a is not null).Min(a => a!.CheckedAt), failed);
    }

    private string FileOf(string path) => System.IO.Path.Combine(cacheFolder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..16] + ".json");

    private bool Fresh(Cached? cached) => cached is not null && clock.GetUtcNow() - cached.CheckedAt < MaximumAge;

    public async Task<Answer> GetAsync(string path, CancellationToken token)
    {
        var file = FileOf(path);
        var cached = await ReadAsync(file, token);
        if (Fresh(cached))
            return new(cached!.Body, cached.CheckedAt);

        await turn.WaitAsync(token);
        try
        {
            var fresh = await AskAsync(path, cached, token);
            await WriteAsync(file, fresh, token);
            return new(fresh.Body, fresh.CheckedAt);
        }
        // Old prices with an honest age are better than none.
        catch (Exception e) when (cached is not null && !token.IsCancellationRequested && e is (HttpRequestException or IOException or TaskCanceledException))
        {
            return new(cached.Body, cached.CheckedAt);
        }
        finally
        {
            turn.Release();
        }
    }

    private async Task<Cached> AskAsync(string path, Cached? cached, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("User-Agent", "poe2-price-helper/0.1");
        if (cached?.Tag is { } tag)
            request.Headers.TryAddWithoutValidation("If-None-Match", tag);
        using var response = await client.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.NotModified && cached is not null)
            return cached with { CheckedAt = clock.GetUtcNow() };
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(token);
        try
        {
            using var _ = JsonDocument.Parse(body);
        }
        catch (JsonException e)
        {
            throw new IOException($"poe.ninja did not answer {path} with price data.", e);
        }
        // Read as sent: poe.ninja leaves out the quotes that .NET insists on.
        var newTag = response.Headers.NonValidated.TryGetValues("ETag", out var tags) ? tags.ToString() : null;
        return new(body, clock.GetUtcNow(), newTag);
    }

    private static async Task<Cached?> ReadAsync(string file, CancellationToken token)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<Cached>(await File.ReadAllTextAsync(file, token)) : null;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null; // damaged copy: ask again
        }
    }

    // Written beside the file and then moved, so a crash never leaves half a copy.
    private async Task WriteAsync(string file, Cached entry, CancellationToken token)
    {
        Directory.CreateDirectory(cacheFolder);
        await File.WriteAllTextAsync(file + ".part", JsonSerializer.Serialize(entry), token);
        File.Move(file + ".part", file, overwrite: true);
    }

    public void Dispose() => client.Dispose();
}
