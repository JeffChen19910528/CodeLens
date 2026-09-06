using Pia.AI.Documentation.BusinessAnalysis;
using Pia.AI.Documentation.BusinessFlow;
using Pia.AI.Documentation.Diagrams;
using Pia.AI.Documentation.SoftwareArchitecture;
using Pia.AI.Documentation.SoftwareDesign;
using Pia.AI.Reasoning;

namespace Pia.AI.Documentation;

/// <summary>
/// Phase 7-5: builds a <see cref="DocumentationPackage"/> by running every existing Phase 7-4
/// generator, unmodified, against exactly one shared <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// instance via the existing <see cref="DocumentGenerationService.Generate"/> entry point — the same
/// generate-then-validate pipeline every individual `pia <doc>` CLI command already uses. This class
/// performs no analysis, no AI call, and no second validation pass of its own; it is pure,
/// deterministic composition.
/// </summary>
public static class DocumentationPackageBuilder
{
    private static readonly (DocumentType Type, IDocumentGenerator Generator)[] Generators =
    [
        (DocumentType.SystemOverview, new GenericDocumentGenerator()),
        (DocumentType.SoftwareArchitecture, new SoftwareArchitectureDocumentGenerator()),
        (DocumentType.SoftwareDesign, new SoftwareDesignDocumentGenerator()),
        (DocumentType.BusinessFlow, new BusinessFlowDocumentGenerator()),
        (DocumentType.UseCase, new UseCaseDocumentGenerator()),
        (DocumentType.BusinessRule, new BusinessRuleDocumentGenerator()),
        (DocumentType.SequenceDiagram, new SequenceDiagramDocumentGenerator()),
        (DocumentType.ActivityDiagram, new ActivityDiagramDocumentGenerator()),
        (DocumentType.EntityRelationshipDiagram, new ErdDocumentGenerator()),
    ];

    public static DocumentationPackage Build(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null)
    {
        request ??= new DocumentGenerationRequest();

        var results = Generators
            .Select(g => DocumentGenerationService.Generate(understanding, request with { Type = g.Type }, g.Generator))
            .ToList();

        var documents = results.Select(r => r.Document).ToList();
        var sharedEvidence = BuildSharedEvidence(documents);

        var warnings = results.SelectMany(r => r.Warnings)
            .Concat(understanding.Warnings)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var isTruncated = documents.Any(d => d.IsTruncated) || understanding.IsTruncated;
        var truncationReasons = documents.Select(d => d.TruncationReason)
            .Append(understanding.TruncationReason)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var overallValidation = AggregateValidationStatus(documents.Select(d => d.ValidationStatus).ToList());

        return new DocumentationPackage(
            understanding.Project?.ProjectRoot,
            documents,
            sharedEvidence,
            overallValidation,
            isTruncated,
            truncationReasons.Count > 0 ? string.Join("; ", truncationReasons) : null,
            warnings);
    }

    /// <summary>
    /// The only "consistency check" this phase performs: a real <see cref="EvidenceReference"/>
    /// (exact structural equality, never a name/string comparison) that appears in more than one
    /// document's already-validated <see cref="Document.Evidence"/> list. Deterministically ordered
    /// so repeated builds from the same input always produce the same list in the same order.
    /// </summary>
    private static List<SharedEvidenceReference> BuildSharedEvidence(IReadOnlyList<Document> documents)
    {
        var documentIdsByReference = new Dictionary<EvidenceReference, List<string>>();

        foreach (var document in documents)
        {
            foreach (var reference in document.Evidence)
            {
                if (!documentIdsByReference.TryGetValue(reference, out var documentIds))
                {
                    documentIds = [];
                    documentIdsByReference[reference] = documentIds;
                }

                if (!documentIds.Contains(document.Id, StringComparer.Ordinal))
                {
                    documentIds.Add(document.Id);
                }
            }
        }

        return documentIdsByReference
            .Where(kvp => kvp.Value.Count > 1)
            .Select(kvp => new SharedEvidenceReference(kvp.Key, kvp.Value.OrderBy(id => id, StringComparer.Ordinal).ToList()))
            .OrderBy(s => ReferenceSortKey(s.Reference), StringComparer.Ordinal)
            .ToList();
    }

    private static string ReferenceSortKey(EvidenceReference reference) =>
        reference.NodeId ?? $"{reference.EdgeSourceId}->{reference.EdgeTargetId}:{reference.EdgeKind}";

    /// <summary>The same aggregation rule every other multi-source result in this codebase already uses (<c>SystemUnderstanding.Unify</c>, <c>BusinessProcessInterpretationService</c>, ...) — never a new rule invented for the package.</summary>
    private static ValidationStatus AggregateValidationStatus(IReadOnlyList<ValidationStatus> statuses)
    {
        if (statuses.Count == 0)
        {
            return ValidationStatus.Validated;
        }

        if (statuses.All(s => s == ValidationStatus.Validated))
        {
            return ValidationStatus.Validated;
        }

        if (statuses.All(s => s == ValidationStatus.Rejected))
        {
            return ValidationStatus.Rejected;
        }

        return ValidationStatus.Downgraded;
    }
}
