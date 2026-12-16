using System.IO;
using QDeepTranslate.Models;
using QDeepTranslate.Services;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"QDeepSettingsTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void EncryptsAndPersistsApiKeysWithDpapi()
    {
        var svc = new SettingsService(_tempDir);
        var s = new AppSettings();
        svc.SetApiKeys(s, "deepl-test-key:fx", "gemini-test-key", "sk-openai-test", "sk-ant-claude-test");
        svc.Save(s);

        // Plaintext key must never appear in settings.json
        var rawJson = File.ReadAllText(svc.SettingsPath);
        Assert.DoesNotContain("gemini-test-key", rawJson);
        Assert.DoesNotContain("deepl-test-key:fx", rawJson);
        Assert.DoesNotContain("sk-ant-claude-test", rawJson);

        var reloaded = new SettingsService(_tempDir);
        Assert.Equal("deepl-test-key:fx", reloaded.GetDeepLApiKey());
        Assert.Equal("gemini-test-key", reloaded.GetGeminiApiKey());
        Assert.Equal("sk-openai-test", reloaded.GetOpenAIApiKey());
        Assert.Equal("sk-ant-claude-test", reloaded.GetClaudeApiKey());
    }

    [Fact]
    public void FallsBackToEnvironmentVariable_WhenStoredKeyIsEmpty()
    {
        string? prev = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("GEMINI_API_KEY", "env-gemini-fallback-123");
            var svc = new SettingsService(_tempDir);
            Assert.Equal("env-gemini-fallback-123", svc.GetGeminiApiKey());

            // Stored key takes precedence over env var
            var s = svc.Current;
            svc.SetApiKeys(s, null, "stored-gemini-456", null);
            svc.Save(s);
            Assert.Equal("stored-gemini-456", svc.GetGeminiApiKey());
        }
        finally
        {
            Environment.SetEnvironmentVariable("GEMINI_API_KEY", prev);
        }
    }

    [Fact]
    public void DefaultsNewOptionalFeaturesToOff_AndPreservesLegacyJsonCompatibility()
    {
        var defaults = new AppSettings();
        Assert.False(defaults.EnableSecondTranslationLayer);
        Assert.Equal("ja", defaults.SecondLayerTargetLanguage);
        Assert.False(defaults.EnableWheelZoomOnPopup);

        // Simulate legacy v1.0.2 settings.json without the new properties
        var svc = new SettingsService(_tempDir);
        File.WriteAllText(svc.SettingsPath, """
        {
          "ActiveEngine": "Google",
          "PrimaryTargetLanguage": "vi",
          "SecondaryTargetLanguage": "en",
          "Theme": "Dark"
        }
        """);

        var legacyLoaded = new SettingsService(_tempDir);
        Assert.Equal("Dark", legacyLoaded.Current.Theme);
        Assert.False(legacyLoaded.Current.EnableSecondTranslationLayer);
        Assert.Equal("ja", legacyLoaded.Current.SecondLayerTargetLanguage);
        Assert.False(legacyLoaded.Current.EnableWheelZoomOnPopup);

        // Save and reload enabled values
        legacyLoaded.Current.EnableSecondTranslationLayer = true;
        legacyLoaded.Current.SecondLayerTargetLanguage = "en";
        legacyLoaded.Current.EnableWheelZoomOnPopup = true;
        legacyLoaded.Save(legacyLoaded.Current);

        var reloaded = new SettingsService(_tempDir);
        Assert.True(reloaded.Current.EnableSecondTranslationLayer);
        Assert.Equal("en", reloaded.Current.SecondLayerTargetLanguage);
        Assert.True(reloaded.Current.EnableWheelZoomOnPopup);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
