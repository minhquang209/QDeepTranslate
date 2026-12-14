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
        svc.SetApiKeys(s, "deepl-test-key:fx", "gemini-test-key", "sk-openai-test");
        svc.Save(s);

        // Plaintext key must never appear in settings.json
        var rawJson = File.ReadAllText(svc.SettingsPath);
        Assert.DoesNotContain("gemini-test-key", rawJson);
        Assert.DoesNotContain("deepl-test-key:fx", rawJson);

        var reloaded = new SettingsService(_tempDir);
        Assert.Equal("deepl-test-key:fx", reloaded.GetDeepLApiKey());
        Assert.Equal("gemini-test-key", reloaded.GetGeminiApiKey());
        Assert.Equal("sk-openai-test", reloaded.GetOpenAIApiKey());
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

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }
}
