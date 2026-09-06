using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Documentation;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-5 unit tests against small hand-built <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// fixtures: <see cref="DocumentationPackageBuilder"/> is a pure composition over the existing 9
/// generators — it performs no analysis, no AI call, and no second evidence validation of its own.
/// </summary>
public class DocumentationPackageBuilderTests
{
    private const string ControllerId = "OrderSystem.OrderController.CreateOrder()";
    private const string ServiceId = "OrderSystem.OrderService.CreateOrder()";
    private const string RepositoryId = "OrderSystem.OrderRepository.Insert()";
    private const string TableId = "dbo.Orders";

    private static Conclusion Conclusion(string statement, ConclusionStatus status, Confidence confidence = Confidence.Medium, params EvidenceReference[] evidence) =>
        new(statement, status, confidence, evidence, "reasoning", ValidationStatus.Validated, []);

    private static KnowledgeGraph SampleGraph() => Graph(
        [
            Node(ControllerId, KnowledgeNodeKind.Method, "CreateOrder"),
            Node(ServiceId, KnowledgeNodeKind.Method, "CreateOrder"),
            Node(RepositoryId, KnowledgeNodeKind.Method, "Insert"),
            Node(TableId, KnowledgeNodeKind.Table, "Orders"),
        ],
        [
            Edge(ControllerId, ServiceId, KnowledgeEdgeKind.Calls),
            Edge(ServiceId, RepositoryId, KnowledgeEdgeKind.Calls),
            Edge(RepositoryId, TableId, KnowledgeEdgeKind.Writes),
        ]);

    private static EvidenceContextPath PrimaryPath() => new([ControllerId, ServiceId, RepositoryId, TableId]);

    private static BusinessProcessModel CreateOrderProcess() => new(
        "process:" + ControllerId, "Create Order",
        [
            new BusinessProcessStep(1, "Process order creation request", [ControllerId], Conclusion("Receives the order request.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId))),
            new BusinessProcessStep(2, "Persist order", [RepositoryId, TableId], Conclusion("Persists the order.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(RepositoryId))),
        ],
        [PrimaryPath()],
        Conclusion("Creates and persists an order.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId)),
        []);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(KnowledgeGraph? graph = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            new ProjectOverview("C:/fixtures/OrderSystem", ["C#", "SQL"], 3, 0, 3, []),
            StructuralDiscovery.Build(graph ?? SampleGraph()),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

    [Fact]
    public void Build_ProducesExactlyNineDocuments_OneOfEachRealGeneratorType()
    {
        var package = DocumentationPackageBuilder.Build(BuildUnderstanding());

        var expected = new[]
        {
            DocumentType.SystemOverview, DocumentType.SoftwareArchitecture, DocumentType.SoftwareDesign,
            DocumentType.BusinessFlow, DocumentType.UseCase, DocumentType.BusinessRule,
            DocumentType.SequenceDiagram, DocumentType.EntityRelationshipDiagram, DocumentType.ActivityDiagram,
        };

        Assert.Equal(expected.OrderBy(t => t.ToString()), package.Documents.Select(d => d.DocumentType).OrderBy(t => t.ToString()));
    }

    [Fact]
    public void Build_NeverReplacesAGeneratorsOwnOutput_EachDocumentMatchesStandaloneGeneration()
    {
        var understanding = BuildUnderstanding();
        var package = DocumentationPackageBuilder.Build(understanding);

        var packagedSd = package.Documents.Single(d => d.DocumentType == DocumentType.SoftwareDesign);
        var soloSd = DocumentGenerationService.Generate(
            understanding, new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign),
            new Documentation.SoftwareDesign.SoftwareDesignDocumentGenerator());

        Assert.Equal(DocumentSerializer.ToJson(soloSd.Document), DocumentSerializer.ToJson(packagedSd));
    }

    [Fact]
    public void SharedEvidence_FindsTheControllerNode_CitedByMultipleGenerators()
    {
        var package = DocumentationPackageBuilder.Build(BuildUnderstanding());

        var shared = package.SharedEvidence.Single(s => s.Reference.NodeId == ControllerId);
        Assert.True(shared.DocumentIds.Count >= 2);
        Assert.Equal(shared.DocumentIds.OrderBy(x => x, StringComparer.Ordinal), shared.DocumentIds);
    }

    [Fact]
    public void SharedEvidence_NeverMatchesByNameAlone_OnlyByExactEvidenceReferenceEquality()
    {
        var package = DocumentationPackageBuilder.Build(BuildUnderstanding());

        foreach (var shared in package.SharedEvidence)
        {
            foreach (var docId in shared.DocumentIds)
            {
                var document = package.Documents.Single(d => d.Id == docId);
                Assert.Contains(document.Evidence, e => e == shared.Reference);
            }
        }
    }

    [Fact]
    public void ProjectRoot_IsTakenVerbatimFromUnderstanding_NoNewIdentityScheme()
    {
        var understanding = BuildUnderstanding();
        var package = DocumentationPackageBuilder.Build(understanding);

        Assert.Equal("C:/fixtures/OrderSystem", package.ProjectRoot);
        Assert.Equal(understanding.Project!.ProjectRoot, package.ProjectRoot);
    }

    [Fact]
    public void Build_HasNoTimestampOrNonDeterministicField_RepeatedCallsAreByteIdentical()
    {
        var understanding = BuildUnderstanding();

        var json1 = DocumentationPackageSerializer.ToJson(DocumentationPackageBuilder.Build(understanding));
        var json2 = DocumentationPackageSerializer.ToJson(DocumentationPackageBuilder.Build(understanding));

        Assert.Equal(json1, json2);
    }

    [Fact]
    public void Build_WithNoEvidenceAtAll_StillProducesNineHonestDocuments()
    {
        var emptyGraph = new KnowledgeGraph([], [], [], []);
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(emptyGraph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var package = DocumentationPackageBuilder.Build(understanding);

        Assert.Equal(9, package.Documents.Count);
        Assert.Empty(package.SharedEvidence);
    }

    [Fact]
    public void AggregatedValidationStatus_MatchesTheSameRuleUsedThroughoutTheCodebase()
    {
        var package = DocumentationPackageBuilder.Build(BuildUnderstanding());

        var statuses = package.Documents.Select(d => d.ValidationStatus).ToList();
        var expected = statuses.All(s => s == ValidationStatus.Validated) ? ValidationStatus.Validated
            : statuses.All(s => s == ValidationStatus.Rejected) ? ValidationStatus.Rejected
            : ValidationStatus.Downgraded;

        Assert.Equal(expected, package.ValidationStatus);
    }

    [Fact]
    public void DocumentGenerationRequest_MaximumClaims_AppliesUniformlyAcrossEveryGeneratorInThePackage()
    {
        var understanding = BuildUnderstanding();
        var request = new DocumentGenerationRequest(Type: DocumentType.Generic, MaximumClaims: 1);

        var package = DocumentationPackageBuilder.Build(understanding, request);

        Assert.All(package.Documents, d => Assert.All(d.Sections, s => Assert.True(s.Claims.Count <= 1)));
    }
}
