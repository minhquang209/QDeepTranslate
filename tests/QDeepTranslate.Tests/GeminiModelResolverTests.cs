using QDeepTranslate.Services;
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
}
