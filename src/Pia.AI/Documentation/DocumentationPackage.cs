using Pia.AI.Reasoning;

namespace Pia.AI.Documentation;

/// <summary>
/// Phase 7-5: a coherent bundle of every existing Phase 7-4 <see cref="Document"/>, generated from
/// exactly one shared <see cref="SystemUnderstanding.SystemUnderstanding"/> snapshot — this is the
/// entire integration mechanism. Cross-document consistency is never "checked" after the fact by
/// comparing rendered text or asking AI whether two documents agree; it is structurally guaranteed
/// because every contained <see cref="Document"/> was produced by feeding the *same*, already-
/// validated <see cref="SystemUnderstanding.SystemUnderstanding"/> into each generator's own,
/// unmodified <see cref="IDocumentGenerator.Generate"/> — the same real classes, methods, database
/// objects, business processes, and control-flow facts, because there is only ever one copy of them
/// in memory. No generator was rewritten to build this; <see cref="DocumentationPackageBuilder"/> is
/// purely additive composition.
/// </summary>
/// <param name="ProjectRoot">
/// The analyzed project's identity, taken verbatim from <see cref="SystemUnderstanding.SystemUnderstanding.Project"/>
/// — the same value <c>SystemUnderstandingFormatter</c> already renders in its own "Project" section,
/// not a new identity scheme. Deliberately no generation timestamp/analyzer-version field: those
/// would make identical analysis input produce different package output run to run, which nothing
/// in this codebase's existing architecture requires.
/// </param>
/// <param name="Documents">Every Phase 7-4 <see cref="Document"/>, each exactly as its own generator + <see cref="DocumentValidator"/> already produced it — never re-validated, never re-rendered, never modified.</param>
/// <param name="SharedEvidence">
/// The only "cross-reference" mechanism this phase introduces: a real <see cref="EvidenceReference"/>
/// that appears in more than one <see cref="Document.Evidence"/> list, deterministically discovered
/// by exact structural equality over already-validated evidence — never by comparing names, never by
/// re-parsing rendered Markdown, never by asking AI. A method id cited by both Software Design and
/// Sequence Diagram, for example, surfaces here automatically because both documents happen to cite
/// the literal same <see cref="EvidenceReference"/> value.
/// </param>
/// <param name="ValidationStatus">Aggregated the same way every other multi-source result in this codebase aggregates (<c>Validated</c> only if every document validated cleanly, <c>Rejected</c> only if all did not, <c>Downgraded</c> otherwise) — never a new aggregation rule.</param>
public sealed record DocumentationPackage(
    string? ProjectRoot,
    IReadOnlyList<Document> Documents,
    IReadOnlyList<SharedEvidenceReference> SharedEvidence,
    ValidationStatus ValidationStatus,
    bool IsTruncated,
    string? TruncationReason,
    IReadOnlyList<string> Warnings);

/// <summary>One real <see cref="EvidenceReference"/> cited by two or more <see cref="Document"/>s in a <see cref="DocumentationPackage"/> — see the package's own remarks for how this is discovered.</summary>
public sealed record SharedEvidenceReference(EvidenceReference Reference, IReadOnlyList<string> DocumentIds);
