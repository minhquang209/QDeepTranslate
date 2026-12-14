namespace QDeepTranslate.Models;

public sealed record GlossaryEntry(
    string Source,
    string Target,
    string Note = "");
