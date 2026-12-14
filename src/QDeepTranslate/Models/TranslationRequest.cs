namespace QDeepTranslate.Models;

public sealed class TranslationRequest
{
    public required string Text { get; init; }
    public string SourceLanguage { get; init; } = "auto";
    public required string TargetLanguage { get; init; }
    public string? PreferredEngine { get; init; }
    public IReadOnlyList<GlossaryEntry> GlossaryMatches { get; init; } = Array.Empty<GlossaryEntry>();
}
