using Pia.AI.Reasoning;

namespace Pia.AI.Documentation;

/// <summary>
/// The final output of <see cref="DocumentGenerationService"/> (Phase 7-1 §7) — the outcome of
/// running <see cref="IDocumentGenerator.Generate"/> then <see cref="DocumentValidator.Validate"/>.
/// <see cref="Errors"/> is distinct from <see cref="Warnings"/>: an error means generation itself
/// failed unexpectedly (Phase 7-1 §7 "a document generation failure MUST NOT erase successful
/// SystemUnderstanding information" — <see cref="Failed"/> still returns a real, if minimal,
/// <see cref="Document"/> rather than throwing), while warnings are normal, honest signals
/// (truncation, unavailable interpretation, a downgraded claim) carried over from the underlying
/// <see cref="SystemUnderstanding.SystemUnderstanding"/> and from validation itself.
/// </summary>
public sealed record DocumentGenerationResult(
    Document Document,
    ValidationStatus ValidationStatus,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors,
    bool IsTruncated,
    string? TruncationReason)
{
    public static DocumentGenerationResult Failed(string error)
    {
        var document = new Document(
            "document:failed", "Document Generation Failed", DocumentType.Generic,
            [], [], [error], ValidationStatus.Rejected, false, null);

        return new DocumentGenerationResult(document, ValidationStatus.Rejected, [], [error], false, null);
    }
}
