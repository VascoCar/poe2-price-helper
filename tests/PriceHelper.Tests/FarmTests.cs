using PriceHelper.Core.Farms;
using PriceHelper.Core.Items;
using PriceHelper.Core.Prices;
using Xunit;

namespace PriceHelper.Tests;

public class FarmTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);

    private static PriceBook Book()
    {
        var book = new PriceBook();
        book.AddExchange("{\"core\":{\"rates\":{\"exalted\":100},\"primary\":\"divine\"},\"items\":[{\"id\":\"o\",\"name\":\"Omen of Light\"},{\"id\":\"c\",\"name\":\"Chaos Orb\"}],"
            + "\"lines\":[{\"id\":\"o\",\"primaryValue\":2},{\"id\":\"c\",\"primaryValue\":0.05}]}");
        return book;
    }

    private static CopiedItem Stack(string name, int count) => CopiedItem.Parse($"Item Class: Stackable Currency\nRarity: Currency\n{name}\n--------\nStack Size: {count}/20\n")!;

    private static CopiedItem Rare(string name) => CopiedItem.Parse($"Item Class: Rings\nRarity: Rare\n{name}\nGold Ring\n--------\nItem Level: 80\n")!;

    [Fact]
    public void Copied_loot_is_added_up()
    {
        var run = new CurrentRun("Abyss", 0, Start);
        var book = Book();
        run.Add(Stack("Omen of Light", 1), book);
        run.Add(Stack("Chaos Orb", 4), book);
        run.Add(Rare("Vortex Loop"), book);
        Assert.Equal(2.2m, run.Divine);
        Assert.Equal(1, run.Unpriced);
    }

    [Fact]
    public void Copying_the_same_thing_again_does_not_count_it_twice()
    {
        var run = new CurrentRun("Abyss", 0, Start);
        var book = Book();
        run.Add(Stack("Chaos Orb", 4), book);
        run.Add(Stack("Chaos Orb", 6), book); // the stack has grown
        run.Add(Rare("Vortex Loop"), book);
        run.Add(Rare("Vortex Loop"), book);
        run.Add(Rare("Doom Turn"), book);
        Assert.Equal([1, 1, 6], run.Loot.Select(l => l.Count)); // the latest is on top
    }

    [Fact]
    public void The_player_can_correct_the_loot()
    {
        var run = new CurrentRun("Abyss", 0, Start);
        run.Add(Rare("Vortex Loop"), Book());
        run.Loot[0].Each = 1.5m;
        run.Loot[0].Change(1);
        Assert.Equal(3m, run.Divine);
        Assert.Equal(0, run.Unpriced);
        run.Loot[0].Change(-5);
        Assert.Equal(0m, run.Divine);
    }

    [Fact]
    public void Profit_is_per_run_and_per_hour_and_belongs_to_one_league()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var log = new FarmLog(file);
            Assert.Null(log.Of("HC", "Abyss"));
            log.Add(Finished("Abyss", loot: 2, cost: .2m, minutes: 10));
            log.Add(Finished("Abyss", loot: 1, cost: .2m, minutes: 20));
            log.Add(Finished("Ritual", loot: 50, cost: 0, minutes: 5));

            var result = new FarmLog(file).Of("HC", "Abyss")!; // read again from the disk
            Assert.Equal((2, 1.3m, 5.2m), (result.Runs, result.PerRun, result.PerHour));
            Assert.Null(log.Of("Softcore", "Abyss"));

            log.Remove(log.Runs("HC", "Abyss").First()); // the latest one
            Assert.Equal((1, 1.8m), (log.Of("HC", "Abyss")!.Runs, log.Of("HC", "Abyss")!.PerRun));
        }
        finally
        {
            File.Delete(file);
        }

        static FarmRun Finished(string farm, decimal loot, decimal cost, int minutes) => new("HC", farm, Start, minutes * 60, cost, loot, 0);
    }

    [Fact]
    public void A_finished_run_keeps_its_time_and_loot()
    {
        var run = new CurrentRun("Abyss", .1m, Start);
        run.Add(Stack("Omen of Light", 1), Book());
        Assert.Equal(new FarmRun("HC", "Abyss", Start, 720, .1m, 2m, 0), run.Finish("HC", Start.AddMinutes(12)));
    }

    [Fact]
    public void A_damaged_file_starts_again()
    {
        var file = Path.GetTempFileName();
        File.WriteAllText(file, "{not json");
        Assert.Empty(new FarmLog(file).Runs("HC", "Abyss"));
        File.Delete(file);
    }

    [Fact]
    public void Every_farm_has_tips() => Assert.All(Farm.All, f => Assert.True(f.Tips.Count > 0 && f.Sells.Length > 0 && f.Tips.All(t => t.Length < 170), f.Name));

    [Theory]
    [InlineData("12.5", 12.5)]
    [InlineData("12,5", 12.5)]
    [InlineData(" 3 ", 3.0)]
    [InlineData("", null)]
    [InlineData("-2", null)]
    [InlineData("abc", null)]
    public void Typed_amounts_are_read(string text, double? value) => Assert.Equal((decimal?)value, FarmLog.Amount(text));
}
