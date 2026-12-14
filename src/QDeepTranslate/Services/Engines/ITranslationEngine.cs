using QDeepTranslate.Models;

namespace QDeepTranslate.Services.Engines;

public interface ITranslationEngine
{
    string Name { get; }
    string DisplayName { get; }
    bool RequiresApiKey { get; }
    bool IsConfigured();
    Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct = default);
}
