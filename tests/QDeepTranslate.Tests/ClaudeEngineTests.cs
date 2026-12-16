using QDeepTranslate.Services.Engines;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class ClaudeEngineTests
{
    [Fact]
    public void ParseClaudeText_JoinsTextBlocks_AndSkipsThinking()
    {
        const string json = "{\"content\":[{\"type\":\"thinking\",\"thinking\":\"...\"},{\"type\":\"text\",\"text\":\" Xin chào \"},{\"type\":\"text\",\"text\":\"bạn\"}]}";
        Assert.Equal("Xin chào bạn", AiLlmEngine.ParseClaudeText(json));
    }

    [Theory]
    [InlineData("{\"content\":[]}")]
    [InlineData("{\"id\":\"x\"}")]
    [InlineData("not json")]
    public void ParseClaudeText_ReturnsEmpty_OnMissingOrInvalidContent(string json)
    {
        Assert.Equal(string.Empty, AiLlmEngine.ParseClaudeText(json));
    }

    [Fact]
    public void ExtractClaudeError_ReadsErrorMessage()
    {
        const string json = "{\"type\":\"error\",\"error\":{\"type\":\"not_found_error\",\"message\":\"model: foo\"}}";
        Assert.Equal("model: foo", AiLlmEngine.ExtractClaudeError(json));
    }
}
