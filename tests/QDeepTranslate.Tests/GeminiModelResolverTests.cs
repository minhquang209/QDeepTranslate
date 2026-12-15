using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using QDeepTranslate.Models;
using QDeepTranslate.Services;
using QDeepTranslate.Services.Engines;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class GeminiModelResolverTests
{
    [Fact]
    public void PrefersFastFlashLiteModelsAndExcludesNonChatModels()
    {
        var rawModels = new[]
        {
            "models/embedding-001",
            "models/gemini-2.0-flash",
            "models/gemini-2.5-flash",
            "models/gemini-3.1-flash-image",
            "models/gemini-3.5-transcribe",
            "models/lyria-3.5",
            "models/gemini-4-neon",
            "models/gemini-3.5-flash-lite",
            "models/gemini-3.8-flash",
            "models/gemini-flash-latest",
            "models/gemini-flash-lite-latest",
            "models/imagen-3.0-generate-002"
        };

        var ranked = GeminiModelResolver.RankFlashCandidates(rawModels, excludeModel: "gemini-2.5-flash");

        Assert.DoesNotContain("embedding-001", ranked);
        Assert.DoesNotContain("imagen-3.0-generate-002", ranked);
        Assert.DoesNotContain("gemini-3.1-flash-image", ranked);
        Assert.DoesNotContain("gemini-3.5-transcribe", ranked);
        Assert.DoesNotContain("gemini-2.5-flash", ranked);
        Assert.Equal("gemini-flash-lite-latest", ranked[0]);
        Assert.Equal("gemini-3.5-flash-lite", ranked[1]);
    }

    [Fact]
    public async Task RewriteAsync_RespectsOverallTimeoutCap_WhenEndpointHangs()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"QDeepAiTimeout_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var settings = new SettingsService(tempDir);
            settings.SetApiKeys(settings.Current, null, "test-gemini-key", null);
            settings.Current.GeminiModel = "gemini-flash-lite-latest";

            int generateCalls = 0;
            var handler = new StubHttpMessageHandler(async (req, ct) =>
            {
                if (req.RequestUri!.AbsolutePath.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
                {
                    return StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                    { "models": [
                        { "name": "models/gemini-2.5-flash-lite", "supportedGenerationMethods": ["generateContent"] },
                        { "name": "models/gemini-3.5-flash-lite", "supportedGenerationMethods": ["generateContent"] }
                    ]}
                    """);
                }

                Interlocked.Increment(ref generateCalls);
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, "{}");
            });

            using var http = new HttpClient(handler);
            var engine = new AiLlmEngine(
                http,
                settings,
                textPerAttemptTimeout: TimeSpan.FromMilliseconds(140),
                textTotalTimeout: TimeSpan.FromMilliseconds(320));

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var res = await engine.RewriteAsync("Test sentence", RewriteStyle.Standard, Array.Empty<GlossaryEntry>());
            sw.Stop();

            Assert.False(res.Success);
            Assert.False(string.IsNullOrWhiteSpace(res.ErrorMessage));
            Assert.InRange(generateCalls, 1, 3);
            Assert.True(sw.ElapsedMilliseconds < 2500, $"Expected fast bounded timeout, took {sw.ElapsedMilliseconds} ms");
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task RewriteAsync_FallsBackAndReportsStatus_WhenPrimaryReturns503()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"QDeepAiFallback_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var settings = new SettingsService(tempDir);
            settings.SetApiKeys(settings.Current, null, "test-gemini-key", null);
            settings.Current.GeminiModel = "gemini-flash-lite-latest";

            int generateCalls = 0;
            var handler = new StubHttpMessageHandler((req, _) =>
            {
                if (req.RequestUri!.AbsolutePath.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
                {
                    return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                    { "models": [
                        { "name": "models/gemini-2.5-flash-lite", "supportedGenerationMethods": ["generateContent"] },
                        { "name": "models/gemini-3.5-flash-lite", "supportedGenerationMethods": ["generateContent"] }
                    ]}
                    """));
                }

                int call = Interlocked.Increment(ref generateCalls);
                if (call == 1)
                {
                    return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.ServiceUnavailable, """
                    { "error": { "message": "Model overloaded" } }
                    """));
                }

                return Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                { "candidates": [{ "content": { "parts": [{ "text": "Polished sentence." }] } }] }
                """));
            });

            using var http = new HttpClient(handler);
            var engine = new AiLlmEngine(http, settings);
            var statuses = new List<string>();

            var res = await engine.RewriteAsync(
                "Test sentence",
                RewriteStyle.Standard,
                Array.Empty<GlossaryEntry>(),
                onStatus: s => statuses.Add(s));

            Assert.True(res.Success);
            Assert.Equal("Polished sentence.", res.TranslatedText);
            Assert.Equal(2, generateCalls);
            Assert.Single(statuses);
            Assert.Contains("dự phòng", statuses[0]);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _handler(request, cancellationToken);

        public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
