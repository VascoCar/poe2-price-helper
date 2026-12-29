using System.Text.RegularExpressions;
using Xunit;

namespace PriceHelper.Tests;

/// <summary>The plan's safety rules, checked on our own source: these calls must never appear.</summary>
public class SafetyTests
{
    [Theory]
    [InlineData("SetWindowsHookEx|GetAsyncKeyState|GetRawInputData", "watching the keyboard in the background")]
    [InlineData("SendInput|keybd_event|mouse_event|SetCursorPos|SendKeys", "pressing keys or moving the mouse")]
    [InlineData("ReadProcessMemory|WriteProcessMemory|VirtualAllocEx|CreateRemoteThread", "touching the game's memory")]
    [InlineData(@"api/trade|LatestClient\.txt|Client\.txt|poe2_production_Config", "trade requests or reading game files")]
    [InlineData(@"HttpMethod\.(Post|Put|Patch)|(Post|Put|Patch)(AsJson)?Async\(|MultipartFormDataContent|Upload|FtpWebRequest|TcpClient|Socket", "sending anything from this PC, such as saved pictures")]
    public void Source_has_no_forbidden_call(string pattern, string why)
    {
        var files = Directory.EnumerateFiles(Path.Combine(Repo.Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")).ToArray();
        Assert.NotEmpty(files);
        var hits = files.Where(f => Regex.IsMatch(File.ReadAllText(f), pattern)).Select(Path.GetFileName);
        Assert.True(!hits.Any(), $"{why}: {string.Join(", ", hits)}");
    }
}
