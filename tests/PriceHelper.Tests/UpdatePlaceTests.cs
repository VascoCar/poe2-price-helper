using PriceHelper.Core.Updates;
using Xunit;

namespace PriceHelper.Tests;

public class UpdatePlaceTests
{
    [Fact]
    public void The_file_beside_the_app_says_where_updates_are()
    {
        Assert.Equal("https://example.com/releases/latest/download", Read("https://example.com/releases/latest/download\r\n"));
        Assert.Equal(Path.GetTempPath(), Read(Path.GetTempPath()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://example.com/releases")] // could be changed on the way
    [InlineData("ftp://example.com/releases")]
    [InlineData("releases")]
    public void Any_other_place_is_not_used(string text) => Assert.Null(Read(text));

    [Fact]
    public void Without_the_file_there_are_no_updates() => Assert.Null(UpdatePlace.Read(Directory.CreateTempSubdirectory().FullName));

    private static string? Read(string text)
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(folder, "updates.txt"), text);
        return UpdatePlace.Read(folder);
    }
}
