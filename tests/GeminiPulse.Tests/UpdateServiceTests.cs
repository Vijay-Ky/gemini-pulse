using GeminiPulse.Core.Services;
using Xunit;

namespace GeminiPulse.Tests;

public sealed class UpdateServiceTests
{
    private const string SampleReleaseJson = """
        {
          "tag_name": "v1.2.0",
          "draft": false,
          "prerelease": false,
          "html_url": "https://github.com/Vijay-Ky/gemini-pulse/releases/tag/v1.2.0",
          "body": "Added automatic background updates.",
          "assets": [
            {
              "name": "GeminiPulse-Setup-1.2.0.exe",
              "browser_download_url": "https://github.com/Vijay-Ky/gemini-pulse/releases/download/v1.2.0/GeminiPulse-Setup-1.2.0.exe"
            },
            {
              "name": "checksums.txt",
              "browser_download_url": "https://github.com/Vijay-Ky/gemini-pulse/releases/download/v1.2.0/checksums.txt"
            }
          ]
        }
        """;

    [Fact]
    public void ParseLatestReleaseJson_DetectsNewerVersionWithInstallerAsset()
    {
        var result = UpdateService.ParseLatestReleaseJson(SampleReleaseJson, new Version(1, 1, 1));

        Assert.True(result.UpdateAvailable);
        Assert.Equal(new Version(1, 2, 0), result.LatestVersion);
        Assert.Equal("v1.2.0", result.TagName);
        Assert.Equal("GeminiPulse-Setup-1.2.0.exe", result.InstallerFileName);
        Assert.Contains("GeminiPulse-Setup-1.2.0.exe", result.InstallerUrl);
        Assert.Contains("checksums.txt", result.ChecksumUrl);
    }

    [Fact]
    public void ParseLatestReleaseJson_ReturnsFalseWhenAlreadyUpToDate()
    {
        var same = UpdateService.ParseLatestReleaseJson(SampleReleaseJson, new Version(1, 2, 0));
        Assert.False(same.UpdateAvailable);

        var newer = UpdateService.ParseLatestReleaseJson(SampleReleaseJson, new Version(1, 3, 0));
        Assert.False(newer.UpdateAvailable);
    }

    [Fact]
    public void ParseLatestReleaseJson_IgnoresPrereleaseAndDraft()
    {
        var prereleaseJson = SampleReleaseJson.Replace("\"prerelease\": false", "\"prerelease\": true");
        var draftJson = SampleReleaseJson.Replace("\"draft\": false", "\"draft\": true");

        Assert.False(UpdateService.ParseLatestReleaseJson(prereleaseJson, new Version(1, 0, 0)).UpdateAvailable);
        Assert.False(UpdateService.ParseLatestReleaseJson(draftJson, new Version(1, 0, 0)).UpdateAvailable);
    }

    [Fact]
    public void ParseLatestReleaseJson_ReturnsFalseWhenNoSetupExeAssetExists()
    {
        var noAssetJson = """
            {
              "tag_name": "v1.2.0",
              "draft": false,
              "prerelease": false,
              "assets": [
                {
                  "name": "checksums.txt",
                  "browser_download_url": "https://example.com/checksums.txt"
                }
              ]
            }
            """;

        var result = UpdateService.ParseLatestReleaseJson(noAssetJson, new Version(1, 1, 0));
        Assert.False(result.UpdateAvailable);
        Assert.Equal(new Version(1, 2, 0), result.LatestVersion);
        Assert.Null(result.InstallerUrl);
    }

    [Theory]
    [InlineData("v1.2.0", 1, 2, 0)]
    [InlineData("1.2.3+abc123", 1, 2, 3)]
    [InlineData("V2.0.1-beta.1", 2, 0, 1)]
    public void TryParseVersion_HandlesCommonReleaseFormats(string input, int major, int minor, int build)
    {
        Assert.True(UpdateService.TryParseVersion(input, out var version));
        Assert.Equal(new Version(major, minor, build), version);
    }
}
