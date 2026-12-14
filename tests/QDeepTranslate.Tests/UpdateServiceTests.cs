using QDeepTranslate.Services;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class UpdateServiceTests
{
    [Theory]
    [InlineData("1.0.0", "v1.1.0", true)]
    [InlineData("1.0.0", "v1.0.1", true)]
    [InlineData("1.0.0", "1.2.0-beta", true)]
    [InlineData("1.0.0", "v1.0.0", false)]
    [InlineData("1.1.0", "v1.0.9", false)]
    [InlineData("1.0.0", "", false)]
    public void ComparesSemanticVersionsCorrectly(string current, string latestTag, bool expectedNewer)
    {
        Assert.Equal(expectedNewer, UpdateService.IsNewerVersion(current, latestTag));
    }

    [Fact]
    public void ParsesGitHubLatestReleaseJsonWithExeAsset()
    {
        const string json = """
        {
          "tag_name": "v1.2.0",
          "html_url": "https://github.com/demo/QDeepTranslate/releases/tag/v1.2.0",
          "body": "- Improved OCR accuracy\n- Faster rewrite",
          "assets": [
            {
              "name": "README.txt",
              "size": 1024,
              "browser_download_url": "https://github.com/demo/QDeepTranslate/releases/download/v1.2.0/README.txt"
            },
            {
              "name": "QDeepTranslate.exe",
              "size": 26500000,
              "browser_download_url": "https://github.com/demo/QDeepTranslate/releases/download/v1.2.0/QDeepTranslate.exe"
            }
          ]
        }
        """;

        var res = UpdateService.ParseGitHubReleaseJson(json, "1.0.0");

        Assert.True(res.Success);
        Assert.True(res.HasUpdate);
        Assert.Equal("1.2.0", res.LatestVersion);
        Assert.Equal(26500000, res.AssetSizeBytes);
        Assert.EndsWith("QDeepTranslate.exe", res.DownloadUrl);
        Assert.Contains("Improved OCR accuracy", res.ReleaseNotes);
    }
}
