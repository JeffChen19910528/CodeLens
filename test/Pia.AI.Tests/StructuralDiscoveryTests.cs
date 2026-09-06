using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-6-1/6-6-2 §41: model + discovery + evidence + safety + limits tests, using hand-built graphs.</summary>
public class StructuralDiscoveryTests
{
    private static Core.Models.KnowledgeGraph SampleGraph() => Graph(
        [
            Node("project", KnowledgeNodeKind.Project, "Sample"),
            Node("A.cs", KnowledgeNodeKind.SourceFile, "A.cs"),
            Node("namespace:Sample", KnowledgeNodeKind.Namespace, "Sample"),
            Node("Sample.OrderService", KnowledgeNodeKind.Class, "OrderService", evidence: Ev("A.cs", 1)),
            Node("Sample.OrderRepository", KnowledgeNodeKind.Class, "OrderRepository", evidence: Ev("A.cs", 5)),
            Node("Sample.OrderService.CreateOrder()", KnowledgeNodeKind.Method, "CreateOrder", evidence: Ev("A.cs", 2)),
            Node("Sample.OrderRepository.Insert()", KnowledgeNodeKind.Method, "Insert", evidence: Ev("A.cs", 6)),
            Node("schema:dbo", KnowledgeNodeKind.Schema, "dbo"),
            Node("dbo.Orders", KnowledgeNodeKind.Table, "Orders", evidence: Ev("Schema.sql", 1)),
            Node("SQL-1", KnowledgeNodeKind.SqlStatement, "Insert Orders", evidence: Ev("A.cs", 6)),
        ],
        [
            Edge("namespace:Sample", "Sample.OrderService", KnowledgeEdgeKind.Contains, evidence: null),
            Edge("namespace:Sample", "Sample.OrderRepository", KnowledgeEdgeKind.Contains, evidence: null),
            Edge("schema:dbo", "dbo.Orders", KnowledgeEdgeKind.Contains, evidence: null),
            Edge("Sample.OrderService", "Sample.OrderRepository", KnowledgeEdgeKind.DependsOn),
            Edge("Sample.OrderService.CreateOrder()", "Sample.OrderRepository.Insert()", KnowledgeEdgeKind.Calls),
            Edge("Sample.OrderRepository.Insert()", "SQL-1", KnowledgeEdgeKind.ExecutesSql),
            Edge("SQL-1", "dbo.Orders", KnowledgeEdgeKind.Writes),
        ]);

    // ---- Model tests ----

    [Fact]
    public void SystemUnderstanding_CanBeCreated_FromKnowledgeGraph()
    {
        var understanding = SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(SampleGraph());

        Assert.NotNull(understanding.Structure);
    }

    [Fact]
    public void StructuralSystemModel_CanBeCreated_Directly()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.NotNull(model.Summary);
    }

    [Fact]
    public void JsonSerialization_RoundTrips()
    {
        var understanding = SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(SampleGraph(), new ProjectOverview("root", ["C#"], 1, 0, 1, []));

        var json = SystemUnderstandingSerializer.ToJson(understanding);
        var roundTripped = SystemUnderstandingSerializer.FromJson(json);

        Assert.NotNull(roundTripped);
        Assert.Equal(understanding.Structure.Summary.TypeCount, roundTripped!.Structure.Summary.TypeCount);
        Assert.Equal(understanding.Structure.Types.Count, roundTripped.Structure.Types.Count);
        Assert.Equal(understanding.Structure.ExecutionPaths.Count, roundTripped.Structure.ExecutionPaths.Count);
        Assert.Equal(understanding.Structure.CandidateEntryPoints.Count, roundTripped.Structure.CandidateEntryPoints.Count);
        Assert.Equal(understanding.Warnings, roundTripped.Warnings);
        Assert.Equal(understanding.IsTruncated, roundTripped.IsTruncated);
    }

    [Fact]
    public void JsonOutput_NeverContainsApiKeyField()
    {
        var understanding = SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(SampleGraph());

        Assert.DoesNotContain("ApiKey", SystemUnderstandingSerializer.ToJson(understanding));
    }

    // ---- Discovery tests ----

    [Fact]
    public void ProjectMetadata_IsPreserved_WhenSupplied()
    {
        var project = new ProjectOverview("C:/root", ["C#"], 5, 1, 6, []);

        var understanding = SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(SampleGraph(), project);

        Assert.Same(project, understanding.Project);
    }

    [Fact]
    public void NamespaceGrouping_ReflectsExistingContainsEdges()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        var group = Assert.Single(model.NamespaceGroups, g => g.GroupKey == "Sample");
        Assert.Contains("Sample.OrderService", group.MemberNodeIds);
        Assert.Contains("Sample.OrderRepository", group.MemberNodeIds);
    }

    [Fact]
    public void TypeDiscovery_FindsClasses()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Contains(model.Types, t => t.Id == "Sample.OrderService");
        Assert.Contains(model.Types, t => t.Id == "Sample.OrderRepository");
    }

    [Fact]
    public void MethodDiscovery_FindsMethods()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Contains(model.Methods, m => m.Id == "Sample.OrderService.CreateOrder()");
        Assert.Contains(model.Methods, m => m.Id == "Sample.OrderRepository.Insert()");
    }

    [Fact]
    public void DatabaseObjectDiscovery_FindsTables()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Contains(model.DatabaseObjects, d => d.Id == "dbo.Orders" && d.Kind == KnowledgeNodeKind.Table);
    }

    [Fact]
    public void SqlStatementDiscovery_FindsStatements()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Contains(model.SqlStatements, s => s.Id == "SQL-1");
    }

    [Fact]
    public void DependencySummary_ReflectsDependsOnEdges()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Contains(model.Dependencies, e => e.SourceId == "Sample.OrderService" && e.TargetId == "Sample.OrderRepository");
    }

    [Fact]
    public void CallSummary_ReflectsCallsEdges()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Contains(model.CallRelationships, e => e.SourceId == "Sample.OrderService.CreateOrder()" && e.TargetId == "Sample.OrderRepository.Insert()");
    }

    [Fact]
    public void DatabaseAccessSummary_ReflectsExecutesSqlAndWrites()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Contains(model.DatabaseAccess, e => e.Kind == KnowledgeEdgeKind.ExecutesSql);
        Assert.Contains(model.DatabaseAccess, e => e.Kind == KnowledgeEdgeKind.Writes && e.TargetId == "dbo.Orders");
    }

    [Fact]
    public void CandidateEntryPointDiscovery_FindsRootMethod_WithMediumConfidence()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        var entryPoint = Assert.Single(model.CandidateEntryPoints, e => e.NodeId == "Sample.OrderService.CreateOrder()");
        Assert.Equal(Confidence.Medium, entryPoint.Confidence);
        Assert.NotEqual(Confidence.High, entryPoint.Confidence);
    }

    [Fact]
    public void CandidateEntryPointDiscovery_ExcludesMethodsWithIncomingCalls()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.DoesNotContain(model.CandidateEntryPoints, e => e.NodeId == "Sample.OrderRepository.Insert()");
    }

    [Fact]
    public void ExecutionPaths_ArePreserved_FromExistingContextBuilder()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Contains(model.ExecutionPaths, p => p.NodeIds.Contains("Sample.OrderService.CreateOrder()") && p.NodeIds.Contains("dbo.Orders"));
    }

    // ---- Evidence tests ----

    [Fact]
    public void Evidence_IsPreserved_ForNodesThatHaveIt()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Contains(model.Evidence, e => e.NodeId == "Sample.OrderService");
    }

    [Fact]
    public void Confidence_OnEdges_IsPreservedVerbatim()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls, confidence: Confidence.Medium)]);

        var model = StructuralDiscovery.Build(graph);

        Assert.Equal(Confidence.Medium, model.CallRelationships.Single().Confidence);
    }

    [Fact]
    public void UnresolvedRelationship_IsCounted_ButTargetNeverGuessed()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method)],
            [Edge("A", null, KnowledgeEdgeKind.Calls, status: ResolutionStatus.Unresolved)]);

        var model = StructuralDiscovery.Build(graph);

        Assert.Equal(1, model.Summary.UnresolvedRelationshipCount);
        Assert.Contains(model.CallRelationships, e => e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);
    }

    [Fact]
    public void DynamicSqlCandidate_IsCounted_WithoutFabricatingATableEdge()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("SQL-1", KnowledgeNodeKind.SqlStatement, "Select ?")],
            [Edge("A", "SQL-1", KnowledgeEdgeKind.ExecutesSql)]);

        var model = StructuralDiscovery.Build(graph);

        Assert.Equal(1, model.Summary.DynamicSqlStatementCandidateCount);
        Assert.DoesNotContain(model.DatabaseAccess, e => e.Kind is KnowledgeEdgeKind.Reads or KnowledgeEdgeKind.Writes);
    }

    // ---- Safety tests ----

    [Fact]
    public void StructuralDiscovery_NeverMutatesTheKnowledgeGraph()
    {
        var graph = SampleGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        StructuralDiscovery.Build(graph);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
    }

    [Fact]
    public void StructuralDiscovery_NeverFabricatesNodesOrEdges()
    {
        var graph = SampleGraph();
        var model = StructuralDiscovery.Build(graph);

        var graphNodeIds = graph.Nodes.Select(n => n.Id).ToHashSet();
        Assert.All(model.Types.Concat(model.Methods).Concat(model.DatabaseObjects).Concat(model.SqlStatements),
            n => Assert.Contains(n.Id, graphNodeIds));

        var graphEdgeKeys = graph.Edges.Select(e => (e.SourceId, e.TargetId, e.Kind)).ToHashSet();
        Assert.All(model.Dependencies.Concat(model.CallRelationships).Concat(model.DatabaseAccess),
            e => Assert.Contains((e.SourceId, e.TargetId, e.Kind), graphEdgeKeys));
    }

    [Fact]
    public void Model_ContainsNoFabricatedApiEndpointsOrExternalSystems()
    {
        // Phase 5 never produces ApiEndpoint/ExternalSystem node instances (no analyzer for
        // them yet) — structural discovery must not invent any either.
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.DoesNotContain(model.Types, t => t.Kind == KnowledgeNodeKind.ApiEndpoint);
        Assert.DoesNotContain(model.Types, t => t.Kind == KnowledgeNodeKind.ExternalSystem);
    }

    [Fact]
    public void Model_NeverGroupsNodesIntoASemanticBusinessModule()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        // Grouping keys are always real, existing Namespace/Schema labels — never an invented
        // business-sounding name that doesn't correspond to an actual Knowledge Graph node.
        Assert.All(model.NamespaceGroups, g => Assert.DoesNotContain("Module", g.GroupKey, StringComparison.OrdinalIgnoreCase));
        Assert.All(model.DatabaseSchemaGroups, g => Assert.DoesNotContain("Module", g.GroupKey, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void StructuralModelTypes_NeverExposeABusinessLevelMember()
    {
        // Reflection-based guard: StructuralSystemModel/SystemStructureSummary (Phase 6-6-1/6-6-2's
        // purely structural projection) must never grow a business-level member — that invariant is
        // unaffected by Phase 6-6-5 attaching semantic layers to the *composed* SystemUnderstanding
        // container below, since Structural Discovery itself still performs no interpretation.
        var forbidden = new[] { "BusinessProcess", "BusinessRule", "BusinessConcept", "UseCase", "Actor", "SystemPurpose" };
        var types = new[] { typeof(StructuralSystemModel), typeof(SystemStructureSummary) };

        foreach (var type in types)
        {
            foreach (var property in type.GetProperties())
            {
                Assert.All(forbidden, term => Assert.DoesNotContain(term, property.Name, StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    [Fact]
    public void UnifiedSystemUnderstanding_NeverExposesOutOfScopeBusinessLevelMembers()
    {
        // "BusinessProcess"/"BusinessConcept"/"SystemPurpose" are deliberately no longer forbidden
        // on the top-level SystemUnderstanding container — Phase 6-6-5 explicitly composes
        // Interpretation/BusinessProcesses onto it. BusinessRule/UseCase/Actor remain out of scope.
        var forbidden = new[] { "BusinessRule", "UseCase", "Actor" };

        foreach (var property in typeof(SystemUnderstanding.SystemUnderstanding).GetProperties())
        {
            Assert.All(forbidden, term => Assert.DoesNotContain(term, property.Name, StringComparison.OrdinalIgnoreCase));
        }
    }

    // ---- Limits tests ----

    [Fact]
    public void MaxNodes_IsRespected_AndTruncationIsReported()
    {
        var nodes = new List<KnowledgeNode>();
        for (var i = 0; i < 10; i++)
        {
            nodes.Add(Node($"Sample.Type{i}", KnowledgeNodeKind.Class, $"Type{i}"));
        }

        var model = StructuralDiscovery.Build(Graph(nodes, []), new StructuralDiscoveryOptions(MaxNodes: 3));

        Assert.Equal(3, model.Types.Count);
        Assert.True(model.IsTruncated);
        Assert.NotNull(model.TruncationReason);
    }

    [Fact]
    public void MaxEdges_IsRespected()
    {
        var nodes = new List<KnowledgeNode> { Node("Root", KnowledgeNodeKind.Class) };
        var edges = new List<KnowledgeEdge>();
        for (var i = 0; i < 10; i++)
        {
            nodes.Add(Node($"Target{i}", KnowledgeNodeKind.Class));
            edges.Add(Edge("Root", $"Target{i}", KnowledgeEdgeKind.DependsOn));
        }

        var model = StructuralDiscovery.Build(Graph(nodes, edges), new StructuralDiscoveryOptions(MaxEdges: 4));

        Assert.Equal(4, model.Dependencies.Count);
        Assert.True(model.IsTruncated);
    }

    [Fact]
    public void MaxExecutionPaths_IsRespected()
    {
        var model = StructuralDiscovery.Build(SampleGraph(), new StructuralDiscoveryOptions(MaxExecutionPaths: 0));

        Assert.Empty(model.ExecutionPaths);
    }

    [Fact]
    public void NoTruncation_WhenEverythingFits()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.False(model.IsTruncated);
        Assert.Null(model.TruncationReason);
    }

    [Fact]
    public void Discovery_IsDeterministic_AcrossRepeatedCalls()
    {
        var graph = SampleGraph();

        var first = StructuralDiscovery.Build(graph);
        var second = StructuralDiscovery.Build(graph);

        Assert.Equal(first.Types.Select(t => t.Id), second.Types.Select(t => t.Id));
        Assert.Equal(first.CandidateEntryPoints.Select(e => e.NodeId), second.CandidateEntryPoints.Select(e => e.NodeId));
        Assert.Equal(SystemUnderstandingSerializer.ToJson(SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(graph)),
            SystemUnderstandingSerializer.ToJson(SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(graph)));
    }
}
