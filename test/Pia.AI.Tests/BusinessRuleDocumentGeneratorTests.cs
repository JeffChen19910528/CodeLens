using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Documentation;
using Pia.AI.Documentation.BusinessAnalysis;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-4C tests against small hand-built <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// instances: <see cref="BusinessRuleDocumentGenerator"/> is a pure, no-AI, deterministic projection
/// of already-validated <see cref="StructuralSystemModel"/>/<see cref="BusinessProcessResult"/> data —
/// the central principle is PROGRAM CONDITION != BUSINESS RULE: real Confirmed structural evidence
/// (a foreign key, a database write) never by itself promotes a <see cref="BusinessRule"/> above
/// <see cref="ConclusionStatus.Inferred"/>.
/// </summary>
public class BusinessRuleDocumentGeneratorTests
{
    private const string ControllerId = "OrderSystem.OrderController.CreateOrder()";
    private const string ServiceId = "OrderSystem.OrderService.CreateOrder()";
    private const string RepositoryId = "OrderSystem.OrderRepository.Insert()";
    private const string OrdersTableId = "dbo.Orders";
    private const string CustomersTableId = "dbo.Customers";
    private const string OrdersCustomerIdColumn = "dbo.Orders.CustomerId";
    private const string CustomersCustomerIdColumn = "dbo.Customers.CustomerId";

    private static Conclusion Conclusion(string statement, ConclusionStatus status, Confidence confidence = Confidence.Medium, params EvidenceReference[] evidence) =>
        new(statement, status, confidence, evidence, "reasoning", ValidationStatus.Validated, []);

    private static KnowledgeGraph SampleGraph(bool includeForeignKey = true, bool includeWrite = true) => Graph(
        [
            Node(ControllerId, KnowledgeNodeKind.Method, "CreateOrder"),
            Node(ServiceId, KnowledgeNodeKind.Method, "CreateOrder"),
            Node(RepositoryId, KnowledgeNodeKind.Method, "Insert"),
            Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"),
            Node(CustomersTableId, KnowledgeNodeKind.Table, "Customers"),
        ],
        [
            Edge(ControllerId, ServiceId, KnowledgeEdgeKind.Calls),
            Edge(ServiceId, RepositoryId, KnowledgeEdgeKind.Calls),
            .. includeWrite ? new[] { Edge(RepositoryId, OrdersTableId, KnowledgeEdgeKind.Writes) } : [],
            .. includeForeignKey ? new[] { Edge(OrdersCustomerIdColumn, CustomersCustomerIdColumn, KnowledgeEdgeKind.ForeignKey) } : [],
        ]);

    private static EvidenceContextPath PrimaryPath() => new([ControllerId, ServiceId, RepositoryId, OrdersTableId]);

    private static BusinessProcessModel CreateOrderProcess(string? id = null) => new(
        id ?? "process:" + ControllerId, "Create Order",
        [],
        [PrimaryPath()],
        Conclusion("Creates and persists an order.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId)),
        []);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(
        BusinessProcessResult? businessProcesses = null, KnowledgeGraph? graph = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph ?? SampleGraph()),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses ?? new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

    private static Document GenerateRules(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null) =>
        new BusinessRuleDocumentGenerator().Generate(understanding, request ?? new DocumentGenerationRequest(Type: DocumentType.BusinessRule));

    // ---- Structure ----

    [Fact]
    public void DocumentType_BusinessRule_Exists()
    {
        Assert.True(Enum.IsDefined(DocumentType.BusinessRule));
    }

    [Fact]
    public void Generate_ProducesADocumentOfTypeBusinessRule()
    {
        var document = GenerateRules(BuildUnderstanding());
        Assert.Equal(DocumentType.BusinessRule, document.DocumentType);
    }

    [Fact]
    public void Generate_Produces10SectionsInFixedOrder()
    {
        var document = GenerateRules(BuildUnderstanding());
        var expectedIds = new[]
        {
            "business-rule-overview", "business-rules", "rule-conditions", "rule-actions",
            "related-use-cases", "related-business-processes", "data-effects",
            "rule-confidence-and-status", "unknowns-limitations", "evidence-traceability",
        };

        Assert.Equal(expectedIds, document.Sections.OrderBy(s => s.Order).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void DocumentGenerationService_Generate_AcceptsTheBusinessRuleGeneratorExplicitly()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.BusinessRule), new BusinessRuleDocumentGenerator());
        Assert.Equal(DocumentType.BusinessRule, result.Document.DocumentType);
        Assert.Empty(result.Errors);
    }

    // ---- A. BusinessRule model ----

    [Fact]
    public void FullRule_PairsForeignKeyAndWrite_AsInferred()
    {
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

        var rule = Assert.Single(rules);
        Assert.Equal(ConclusionStatus.Inferred, rule.Conclusion.Status);
        Assert.Single(rule.Conditions);
        Assert.Single(rule.Actions);
    }

    [Fact]
    public void FullRule_NeverConfirmed_RegardlessOfUnderlyingEvidenceStrength()
    {
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        Assert.DoesNotContain(rules, r => r.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public void Rule_DeterministicId_UsesProcessAndIndexConvention()
    {
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        Assert.Equal($"rule:process:{ControllerId}:1", rules.Single().Id);
    }

    [Fact]
    public void Rule_Confidence_IsMediumForAFullPair()
    {
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        Assert.Equal(Confidence.Medium, rules.Single().Conclusion.Confidence);
    }

    [Fact]
    public void Rule_Evidence_UnionsConditionAndActionEvidence()
    {
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        var rule = rules.Single();
        Assert.Equal(2, rule.Conclusion.Evidence.Count);
    }

    [Fact]
    public void NoForeignKeyNoWrite_ProducesNoRules()
    {
        var graph = SampleGraph(includeForeignKey: false, includeWrite: false);
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        Assert.Empty(rules);
    }

    [Fact]
    public void EmptyConditionsAndActions_IsAValidRuleShape()
    {
        var rule = new BusinessRule("rule:test:1", [], [], null, null, Conclusion("x", ConclusionStatus.Unknown, Confidence.Unknown));
        Assert.Empty(rule.Conditions);
        Assert.Empty(rule.Actions);
    }

    // ---- D. Rule derivation ----

    [Fact]
    public void ConditionWithoutAction_ProducesUnknownRule()
    {
        var graph = SampleGraph(includeForeignKey: true, includeWrite: false);
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

        var rule = Assert.Single(rules);
        Assert.Equal(ConclusionStatus.Unknown, rule.Conclusion.Status);
        Assert.Single(rule.Conditions);
        Assert.Empty(rule.Actions);
        Assert.Equal(ConclusionStatus.Confirmed, rule.Conditions[0].Conclusion.Status);
    }

    [Fact]
    public void ActionWithoutCondition_ProducesUnknownRule()
    {
        var graph = SampleGraph(includeForeignKey: false, includeWrite: true);
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

        var rule = Assert.Single(rules);
        Assert.Equal(ConclusionStatus.Unknown, rule.Conclusion.Status);
        Assert.Empty(rule.Conditions);
        Assert.Single(rule.Actions);
        Assert.Equal(ConclusionStatus.Confirmed, rule.Actions[0].Conclusion.Status);
    }

    [Fact]
    public void MultipleProcesses_EachProducesItsOwnFullRule()
    {
        var second = CreateOrderProcess("process:" + ServiceId) with { ExecutionPaths = [new EvidenceContextPath([ServiceId, RepositoryId, OrdersTableId])] };
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(), second], [], ValidationStatus.Validated, false, null);

        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), businessProcesses);
        Assert.Equal(2, rules.Count);
        Assert.Equal(2, rules.Count(r => r.Conclusion.Status == ConclusionStatus.Inferred));
    }

    [Fact]
    public void ProcessWithNoTablesInScope_ProducesNoRules()
    {
        var noTableProcess = CreateOrderProcess() with { ExecutionPaths = [new EvidenceContextPath([ControllerId, ServiceId])] };
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [noTableProcess], [], ValidationStatus.Validated, false, null));
        Assert.Empty(rules);
    }

    // ---- B. Condition model ----

    [Fact]
    public void Condition_ExpressionPreservesRawEdgeRepresentation_NeverRewritten()
    {
        var condition = BusinessRuleDocumentGenerator.BuildCondition(Edge(OrdersCustomerIdColumn, CustomersCustomerIdColumn, KnowledgeEdgeKind.ForeignKey));
        Assert.Equal($"{OrdersCustomerIdColumn} REFERENCES {CustomersCustomerIdColumn}", condition.Expression);
        Assert.DoesNotContain("high-value", condition.Expression, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Condition_IsConfirmed_ForARealForeignKeyEdge()
    {
        var condition = BusinessRuleDocumentGenerator.BuildCondition(Edge(OrdersCustomerIdColumn, CustomersCustomerIdColumn, KnowledgeEdgeKind.ForeignKey));
        Assert.Equal(ConclusionStatus.Confirmed, condition.Conclusion.Status);
        Assert.Single(condition.Conclusion.Evidence);
    }

    [Fact]
    public void Condition_InvalidEvidence_IsRejectedByDocumentValidator()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding());
        var claim = new DocumentClaim("t#1", new Conclusion(
            "order.Amount > 10000", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge("OrderSystem.FakeTable.Amount", "OrderSystem.FakeThreshold", KnowledgeEdgeKind.ForeignKey)], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    [Fact]
    public void Condition_UnknownConstruction_IsAValidShape()
    {
        var condition = new BusinessRuleCondition("unresolved expression", Conclusion("cannot be established", ConclusionStatus.Unknown, Confidence.Unknown));
        Assert.Equal(ConclusionStatus.Unknown, condition.Conclusion.Status);
    }

    // ---- C. Action model ----

    [Fact]
    public void Action_DescriptionPreservesRawEdgeRepresentation_NeverRewritten()
    {
        var action = BusinessRuleDocumentGenerator.BuildAction(Edge(RepositoryId, OrdersTableId, KnowledgeEdgeKind.Writes));
        Assert.Equal($"{RepositoryId} WRITES {OrdersTableId}", action.Description);
        Assert.DoesNotContain("workflow", action.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Action_IsConfirmed_ForARealWriteEdge()
    {
        var action = BusinessRuleDocumentGenerator.BuildAction(Edge(RepositoryId, OrdersTableId, KnowledgeEdgeKind.Writes));
        Assert.Equal(ConclusionStatus.Confirmed, action.Conclusion.Status);
    }

    [Fact]
    public void Action_UnresolvedTarget_NeverPickedUpByRuleDerivation()
    {
        var unresolvedWrite = new KnowledgeEdge(RepositoryId, null, KnowledgeEdgeKind.Writes, Confidence.Low, ResolutionStatus.Unresolved, null);
        var graph = Graph(
            [Node(ControllerId, KnowledgeNodeKind.Method), Node(ServiceId, KnowledgeNodeKind.Method), Node(RepositoryId, KnowledgeNodeKind.Method), Node(OrdersTableId, KnowledgeNodeKind.Table), Node(CustomersTableId, KnowledgeNodeKind.Table)],
            [Edge(ControllerId, ServiceId, KnowledgeEdgeKind.Calls), Edge(ServiceId, RepositoryId, KnowledgeEdgeKind.Calls), unresolvedWrite, Edge(OrdersCustomerIdColumn, CustomersCustomerIdColumn, KnowledgeEdgeKind.ForeignKey)]);

        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

        // The unresolved write has TargetId == null, so it can never match a table and can never form a rule.
        Assert.DoesNotContain(rules, r => r.Actions.Any(a => a.Description.Contains("(unresolved)")));
    }

    [Fact]
    public void Action_DynamicSqlSafe_NoWriteEdgeMeansNoFabricatedAction()
    {
        // Dynamic SQL (no resolved Reads/Writes edge at all) simply produces zero action evidence —
        // never a fabricated target, matching every other phase's dynamic-SQL handling.
        var graph = SampleGraph(includeForeignKey: true, includeWrite: false);
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        Assert.DoesNotContain(rules, r => r.Actions.Count > 0);
    }

    // ---- E. Status ----

    [Fact]
    public void ConditionConfirmed_WhileRuleIsInferred()
    {
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        var rule = rules.Single();

        Assert.Equal(ConclusionStatus.Confirmed, rule.Conditions[0].Conclusion.Status);
        Assert.Equal(ConclusionStatus.Confirmed, rule.Actions[0].Conclusion.Status);
        Assert.Equal(ConclusionStatus.Inferred, rule.Conclusion.Status);
    }

    [Fact]
    public void ActionConfirmed_WhileRuleIsUnknown()
    {
        var graph = SampleGraph(includeForeignKey: false, includeWrite: true);
        var rule = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();

        Assert.Equal(ConclusionStatus.Confirmed, rule.Actions[0].Conclusion.Status);
        Assert.Equal(ConclusionStatus.Unknown, rule.Conclusion.Status);
    }

    [Fact]
    public void SemanticStatus_NeverExceedsEvidence_WhenProcessItselfIsUnknown()
    {
        var unknownProcess = CreateOrderProcess() with { Conclusion = Conclusion("cannot be established", ConclusionStatus.Unknown, Confidence.Unknown) };
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [unknownProcess], [], ValidationStatus.Downgraded, false, null));

        // The rule's own status is derived only from the condition/action evidence pairing, never
        // from the owning process's own status — but it must still never become Confirmed.
        Assert.DoesNotContain(rules, r => r.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    // ---- F. Use case mapping ----

    [Fact]
    public void Rule_MapsToExistingUseCaseId_ViaTheSharedConvention()
    {
        var rule = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.Equal($"usecase:process:{ControllerId}", rule.UseCaseId);
    }

    [Fact]
    public void Rule_NeverCreatesANewUseCase()
    {
        var assembly = typeof(BusinessRuleDocumentGenerator).Assembly;
        Assert.DoesNotContain(assembly.GetTypes(), t => t.Name == "BusinessRuleUseCase" || t.Name == "RuleUseCase");
    }

    [Fact]
    public void MultipleRulesPerUseCase_AllShareTheSameUseCaseId()
    {
        var graph = Graph(
            [Node(ControllerId, KnowledgeNodeKind.Method), Node(ServiceId, KnowledgeNodeKind.Method), Node(RepositoryId, KnowledgeNodeKind.Method), Node(OrdersTableId, KnowledgeNodeKind.Table), Node(CustomersTableId, KnowledgeNodeKind.Table), Node("dbo.Products", KnowledgeNodeKind.Table)],
            [
                Edge(ControllerId, ServiceId, KnowledgeEdgeKind.Calls),
                Edge(ServiceId, RepositoryId, KnowledgeEdgeKind.Calls),
                Edge(RepositoryId, OrdersTableId, KnowledgeEdgeKind.Writes),
                Edge(OrdersCustomerIdColumn, CustomersCustomerIdColumn, KnowledgeEdgeKind.ForeignKey),
                Edge("dbo.Orders.ProductId", "dbo.Products.ProductId", KnowledgeEdgeKind.ForeignKey),
            ]);
        var process = CreateOrderProcess() with { ExecutionPaths = [new EvidenceContextPath([ControllerId, ServiceId, RepositoryId, OrdersTableId, "dbo.Products"])] };

        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [process], [], ValidationStatus.Validated, false, null));

        Assert.Equal(2, rules.Count);
        Assert.All(rules, r => Assert.Equal(rules[0].UseCaseId, r.UseCaseId));
    }

    [Fact]
    public void DeterministicMapping_RepeatedProjection_ProducesIdenticalUseCaseIds()
    {
        var rules1 = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        var rules2 = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        Assert.Equal(rules1.Single().UseCaseId, rules2.Single().UseCaseId);
    }

    // ---- G. Business process ----

    [Fact]
    public void Rule_BusinessProcessId_PreservedVerbatim()
    {
        var rule = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.Equal("process:" + ControllerId, rule.BusinessProcessId);
    }

    [Fact]
    public void Rule_NeverCreatesANewBusinessProcessType()
    {
        var assembly = typeof(BusinessRuleDocumentGenerator).Assembly;
        Assert.DoesNotContain(assembly.GetTypes(), t => t.Name == "RuleBusinessProcess" || t.Name == "BusinessRuleProcess");
    }

    [Fact]
    public void Rule_ReusesTheProcessExecutionPath_NeverANewTraversal()
    {
        var process = CreateOrderProcess();
        var rule = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [process], [], ValidationStatus.Validated, false, null)).Single();

        // The rule's evidence is scoped by the process's own ExecutionPaths; changing the process's
        // path (not the graph) changes what rules are found — proving no independent traversal exists.
        var narrowedProcess = process with { ExecutionPaths = [new EvidenceContextPath([ControllerId, ServiceId])] };
        var narrowedRules = BusinessRuleDocumentGenerator.ProjectBusinessRules(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [narrowedProcess], [], ValidationStatus.Validated, false, null));

        Assert.NotEmpty(rule.Conditions.Concat<object>(rule.Actions));
        Assert.Empty(narrowedRules);
    }

    // ---- H. Data effects ----

    [Fact]
    public void DataEffects_ShowsWrite()
    {
        // Data Effects reuses the existing, shared DocumentEvidenceHelpers.BuildProcessScopedDataEffectClaims
        // (Phase 7-4A/7-4B) unchanged — it scopes ForeignKey edges by direct node-id membership, which
        // never matches a column-level foreign key id against table-level execution-path node ids. The
        // Rule Conditions section (not Data Effects) is where this generator's own foreign key evidence,
        // correlated via the owning-table lookup, is shown.
        var document = GenerateRules(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "data-effects");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Writes") && c.Conclusion.Statement.Contains(OrdersTableId));
    }

    [Fact]
    public void DataEffects_ShowsReads_WhenPresent()
    {
        var graph = Graph(
            [Node(ControllerId, KnowledgeNodeKind.Method), Node(ServiceId, KnowledgeNodeKind.Method), Node(RepositoryId, KnowledgeNodeKind.Method), Node(OrdersTableId, KnowledgeNodeKind.Table), Node(CustomersTableId, KnowledgeNodeKind.Table)],
            [
                Edge(ControllerId, ServiceId, KnowledgeEdgeKind.Calls),
                Edge(ServiceId, RepositoryId, KnowledgeEdgeKind.Calls),
                Edge(RepositoryId, OrdersTableId, KnowledgeEdgeKind.Reads),
                Edge(OrdersCustomerIdColumn, CustomersCustomerIdColumn, KnowledgeEdgeKind.ForeignKey),
            ]);

        var document = GenerateRules(BuildUnderstanding(graph: graph));
        var section = document.Sections.Single(s => s.Id == "data-effects");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Reads"));
    }

    [Fact]
    public void DataEffects_NeverInventsADatabaseObject()
    {
        var document = GenerateRules(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "data-effects");
        Assert.DoesNotContain(section.Claims, c => c.Conclusion.Statement.Contains("dbo.Payments"));
    }

    // ---- I. Authorization / N. Method name safety ----

    [Theory]
    [InlineData("CheckPermission")]
    [InlineData("RequireManagerApproval")]
    [InlineData("ApproveOrder")]
    [InlineData("ValidateOrder")]
    [InlineData("EnsureCustomer")]
    [InlineData("CalculateDiscount")]
    public void MethodNames_NeverBecomeSemanticTruth_NoMatterHowSuggestive(string suggestiveMethodName)
    {
        var suggestiveMethodId = "OrderSystem.OrderService." + suggestiveMethodName + "()";
        var graph = Graph(
            [
                Node(ControllerId, KnowledgeNodeKind.Method), Node(ServiceId, KnowledgeNodeKind.Method),
                Node(RepositoryId, KnowledgeNodeKind.Method), Node(suggestiveMethodId, KnowledgeNodeKind.Method),
                Node(OrdersTableId, KnowledgeNodeKind.Table), Node(CustomersTableId, KnowledgeNodeKind.Table),
            ],
            [
                Edge(ControllerId, ServiceId, KnowledgeEdgeKind.Calls),
                Edge(ServiceId, RepositoryId, KnowledgeEdgeKind.Calls),
                Edge(ServiceId, suggestiveMethodId, KnowledgeEdgeKind.Calls),
                Edge(RepositoryId, OrdersTableId, KnowledgeEdgeKind.Writes),
                Edge(OrdersCustomerIdColumn, CustomersCustomerIdColumn, KnowledgeEdgeKind.ForeignKey),
            ]);

        var document = GenerateRules(BuildUnderstanding(graph: graph));
        var allText = string.Join("\n", document.Sections.SelectMany(s => s.Claims).Select(c => c.Conclusion.Statement));

        // The suggestively-named method is real Calls-edge evidence this generator does not even
        // consult for rule derivation (only ForeignKey/Writes are) — so it never appears in any
        // Business Rule claim, and no claim ever promotes its name into a semantic statement.
        Assert.DoesNotContain(suggestiveMethodName, allText, StringComparison.Ordinal);
    }

    // ---- J/K/L/M. Validation, state transition, exception handling, loop safety ----
    // The current Knowledge Graph vocabulary captures no if-statement/branch/switch/try-catch/loop
    // node or edge kind at all (see BusinessRuleDocumentGenerator's own doc comment) — so this
    // generator cannot derive rule evidence from any of them, and therefore can never fabricate a
    // validation/state-transition/exception/loop-derived business statement. These tests confirm the
    // absence holds for a graph that only contains such Confirmed structural facts as DB writes/FKs.

    [Fact]
    public void ValidationLogic_NoConditionEvidenceExists_SoNoInventedValidationRule()
    {
        var document = GenerateRules(BuildUnderstanding());
        var allText = string.Join("\n", document.Sections.SelectMany(s => s.Claims).Select(c => c.Conclusion.Statement));
        Assert.DoesNotContain("must not be null", allText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("required field", allText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void StateTransition_NoStatusFieldEvidenceExists_SoNoInventedLifecycleRule()
    {
        var document = GenerateRules(BuildUnderstanding());
        var allText = string.Join("\n", document.Sections.SelectMany(s => s.Claims).Select(c => c.Conclusion.Statement));
        Assert.DoesNotContain("lifecycle", allText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("transition", allText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExceptionHandling_NeverBecomesABusinessRule()
    {
        var assembly = typeof(BusinessRuleDocumentGenerator).Assembly;
        Assert.DoesNotContain(assembly.GetTypes(), t => t.Name.Contains("Exception") && t.Namespace == typeof(BusinessRuleDocumentGenerator).Namespace);
    }

    [Fact]
    public void Loops_NeverProduceAnAutomaticMustContainRule()
    {
        var document = GenerateRules(BuildUnderstanding());
        var allText = string.Join("\n", document.Sections.SelectMany(s => s.Claims).Select(c => c.Conclusion.Statement));
        Assert.DoesNotContain("must contain at least one item", allText, StringComparison.OrdinalIgnoreCase);
    }

    // ---- O. Hallucination ----

    [Theory]
    [InlineData("Orders over $10,000 require approval")]
    [InlineData("Customers must exist before ordering")]
    [InlineData("Only administrators may approve orders")]
    [InlineData("Orders require at least one item")]
    [InlineData("Discounts are limited to 10%")]
    [InlineData("Payment is required before shipment")]
    [InlineData("Inventory must be available before order creation")]
    [InlineData("Managers approve high-value orders")]
    [InlineData("Customers cannot cancel completed orders")]
    [InlineData("Users may only modify their own orders")]
    public void ForbiddenBusinessStatements_NeverAppearAnywhereInTheDocument(string forbiddenStatement)
    {
        var document = GenerateRules(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);
        Assert.DoesNotContain(forbiddenStatement, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FabricatedCondition_NeverBecomesConfirmed_ViaDocumentValidator()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding());
        var claim = new DocumentClaim("t#1", new Conclusion(
            "Only administrators may approve orders.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForNode("OrderSystem.AdminRole")], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    // ---- P. Mermaid ----

    [Fact]
    public void Mermaid_ArtifactExists_ForTheFullRule()
    {
        var document = GenerateRules(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "business-rules");
        Assert.Single(section.Artifacts);
        Assert.Equal(DocumentArtifactKind.Mermaid, section.Artifacts[0].Kind);
    }

    [Fact]
    public void Mermaid_ArtifactId_IsDeterministic()
    {
        var document1 = GenerateRules(BuildUnderstanding());
        var document2 = GenerateRules(BuildUnderstanding());
        Assert.Equal(document1.Sections.Single(s => s.Id == "business-rules").Artifacts[0].Id, document2.Sections.Single(s => s.Id == "business-rules").Artifacts[0].Id);
    }

    [Fact]
    public void Mermaid_ShowsConditionAndActionNodes_WithEdge()
    {
        var document = GenerateRules(BuildUnderstanding());
        var content = document.Sections.Single(s => s.Id == "business-rules").Artifacts[0].Content;

        Assert.Contains("flowchart TD", content);
        Assert.Contains("C[\"", content);
        Assert.Contains("A[\"", content);
        Assert.Contains("C --> A", content);
    }

    [Fact]
    public void Mermaid_NoEdgeGenerated_ForAConditionOnlyOrActionOnlyRule()
    {
        var graph = SampleGraph(includeForeignKey: true, includeWrite: false);
        var document = GenerateRules(BuildUnderstanding(graph: graph));

        // Only "full" rules (condition AND action both present) get a diagram at all.
        Assert.Empty(document.Sections.Single(s => s.Id == "business-rules").Artifacts);
    }

    [Fact]
    public void Mermaid_NoFabricatedActorOrUseCaseNode()
    {
        var document = GenerateRules(BuildUnderstanding());
        var content = document.Sections.Single(s => s.Id == "business-rules").Artifacts[0].Content;
        Assert.DoesNotContain("Actor", content);
        Assert.DoesNotContain("Customer submits", content);
    }

    [Fact]
    public void Mermaid_DeterministicContent_AcrossRepeatedGeneration()
    {
        var document1 = GenerateRules(BuildUnderstanding());
        var document2 = GenerateRules(BuildUnderstanding());
        Assert.Equal(
            document1.Sections.Single(s => s.Id == "business-rules").Artifacts[0].Content,
            document2.Sections.Single(s => s.Id == "business-rules").Artifacts[0].Content);
    }

    // ---- Q. Document / Formatter / Serializer ----

    [Fact]
    public void Format_RendersAll10SectionTitles()
    {
        var document = GenerateRules(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.Contains("Business Rule Overview", text);
        Assert.Contains("Business Rules", text);
        Assert.Contains("Rule Conditions", text);
        Assert.Contains("Rule Actions", text);
        Assert.Contains("Related Use Cases", text);
        Assert.Contains("Related Business Processes", text);
        Assert.Contains("Data Effects", text);
        Assert.Contains("Rule Confidence and Status", text);
        Assert.Contains("Unknowns and Limitations", text);
        Assert.Contains("Evidence and Traceability", text);
    }

    [Fact]
    public void Json_RoundTrips_AndIsDeterministic()
    {
        var document = GenerateRules(BuildUnderstanding());
        var json1 = DocumentSerializer.ToJson(document);
        var json2 = DocumentSerializer.ToJson(document);
        var roundTripped = DocumentSerializer.FromJson(json1);

        Assert.Equal(json1, json2);
        Assert.NotNull(roundTripped);
        Assert.Equal(10, roundTripped.Sections.Count);
    }

    [Fact]
    public void EvidenceTraceability_AndWarnings_AreConveyed()
    {
        var document = GenerateRules(BuildUnderstanding());
        Assert.Contains("Evidence", document.Sections.Single(s => s.Id == "evidence-traceability").Summary);
    }

    // ---- R. DocumentValidator reuse ----

    [Fact]
    public void ValidEvidence_PassesValidation()
    {
        var understanding = BuildUnderstanding();
        var result = DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.BusinessRule), new BusinessRuleDocumentGenerator());
        Assert.NotEqual(ValidationStatus.Rejected, result.Document.ValidationStatus);
    }

    [Fact]
    public void MissingEvidence_IsRejected()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding());
        var claim = new DocumentClaim("t#1", new Conclusion("x", ConclusionStatus.Confirmed, Confidence.High, [], null, ValidationStatus.Validated, []));
        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.Equal(ConclusionStatus.Unknown, validated.Conclusion.Status);
        Assert.Equal(ValidationStatus.Rejected, validated.Conclusion.ValidationStatus);
    }

    [Fact]
    public void UnresolvedEdgeEvidence_DowngradesAConfirmedClaim()
    {
        var graph = SampleGraph();
        var understanding = BuildUnderstanding(graph: graph);
        var context = DocumentValidationContext.From(understanding);

        // An unresolved edge (real fact, null target) cited as Confirmed must downgrade.
        var claim = new DocumentClaim("t#1", new Conclusion(
            "x", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge(RepositoryId, null, KnowledgeEdgeKind.Writes)], null, ValidationStatus.Validated, []));

        // First seed a genuinely unresolved Writes edge into a fresh graph/context.
        var unresolvedGraph = Graph(
            [Node(RepositoryId, KnowledgeNodeKind.Method), Node(ControllerId, KnowledgeNodeKind.Method), Node(ServiceId, KnowledgeNodeKind.Method), Node(OrdersTableId, KnowledgeNodeKind.Table), Node(CustomersTableId, KnowledgeNodeKind.Table)],
            [Edge(ControllerId, ServiceId, KnowledgeEdgeKind.Calls), Edge(ServiceId, RepositoryId, KnowledgeEdgeKind.Calls), new KnowledgeEdge(RepositoryId, null, KnowledgeEdgeKind.Writes, Confidence.Low, ResolutionStatus.Unresolved, null)]);
        var unresolvedUnderstanding = BuildUnderstanding(graph: unresolvedGraph);
        var unresolvedContext = DocumentValidationContext.From(unresolvedUnderstanding);

        var validated = DocumentValidator.ValidateClaim(claim, unresolvedContext);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
        _ = context;
    }

    // ---- S. Immutability ----

    [Fact]
    public void Generate_NeverMutatesTheKnowledgeGraphOrBusinessProcessResult()
    {
        var graph = SampleGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null);
        var pathCountBefore = businessProcesses.Processes[0].ExecutionPaths.Count;

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses);

        GenerateRules(understanding);
        GenerateRules(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(pathCountBefore, businessProcesses.Processes[0].ExecutionPaths.Count);
    }

    // ---- T. Determinism ----

    [Fact]
    public void RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = BuildUnderstanding();
        var document1 = GenerateRules(understanding);
        var document2 = GenerateRules(understanding);
        Assert.Equal(DocumentSerializer.ToJson(document1), DocumentSerializer.ToJson(document2));
    }

    // ---- U. Truncation ----

    [Fact]
    public void RulesCap_TruncatesAndReportsReason()
    {
        var second = CreateOrderProcess("process:" + ServiceId) with { ExecutionPaths = [new EvidenceContextPath([ServiceId, RepositoryId, OrdersTableId])] };
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(), second], [], ValidationStatus.Validated, false, null);

        var document = GenerateRules(BuildUnderstanding(businessProcesses), new DocumentGenerationRequest(Type: DocumentType.BusinessRule, MaximumClaims: 1));

        Assert.True(document.IsTruncated);
        Assert.NotNull(document.TruncationReason);
    }

    [Fact]
    public void ArtifactsCap_LimitsMermaidDiagramCount()
    {
        var second = CreateOrderProcess("process:" + ServiceId) with { ExecutionPaths = [new EvidenceContextPath([ServiceId, RepositoryId, OrdersTableId])] };
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(), second], [], ValidationStatus.Validated, false, null);

        var document = GenerateRules(BuildUnderstanding(businessProcesses), new DocumentGenerationRequest(Type: DocumentType.BusinessRule, MaximumArtifacts: 1, MaximumClaims: 200));

        Assert.Single(document.Sections.Single(s => s.Id == "business-rules").Artifacts);
        Assert.True(document.IsTruncated);
    }

    [Fact]
    public void ConditionsAndActionsCaps_AreIndependentlyEnforced()
    {
        var document = GenerateRules(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.BusinessRule, MaximumClaims: 1));
        Assert.True(document.Sections.Single(s => s.Id == "rule-conditions").Claims.Count <= 1);
        Assert.True(document.Sections.Single(s => s.Id == "rule-actions").Claims.Count <= 1);
    }

    // ---- Reflection guards (Business Rule leakage into earlier phases) ----

    [Fact]
    public void BusinessRuleTypeExists_OnlyUnderBusinessAnalysisNamespace()
    {
        var assembly = typeof(BusinessRuleDocumentGenerator).Assembly;
        var businessRuleTypes = assembly.GetTypes().Where(t => t.Name is "BusinessRule" or "BusinessRuleCondition" or "BusinessRuleAction" or "BusinessRuleDocumentGenerator");
        Assert.All(businessRuleTypes, t => Assert.Equal("Pia.AI.Documentation.BusinessAnalysis", t.Namespace));
    }
}
