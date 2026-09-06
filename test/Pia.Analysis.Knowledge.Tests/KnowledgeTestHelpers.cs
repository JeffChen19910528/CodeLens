using Pia.Core.Models;

namespace Pia.Analysis.Knowledge.Tests;

/// <summary>Small factories for hand-built Core-model fixtures, mirroring Pia.Analysis.Graph.Tests' helpers.</summary>
internal static class KnowledgeTestHelpers
{
    public static SourceEvidence Ev(string file = "Test.cs", int line = 1) => new(file, line, line, 1, 1);

    public static ProjectOverview Overview(string root = "Sample") =>
        new(root, ["C#"], 0, 0, 0, []);

    public static TypeDeclaration TypeDecl(
        string id, TypeKind kind = TypeKind.Class, string? ns = null, string? baseType = null,
        IReadOnlyList<string>? interfaces = null, string file = "Test.cs", int line = 1) =>
        new(id, ShortName(id), ns, kind, baseType, interfaces ?? [], [], Ev(file, line));

    public static MethodDeclaration MethodDecl(
        string id, string containingTypeId, IReadOnlyList<ParameterInfo>? parameters = null, bool isConstructor = false,
        string file = "Test.cs", int line = 1) =>
        new(id, ShortMethodName(id), containingTypeId, isConstructor ? null : "void", parameters ?? [], ["public"], false, isConstructor, Ev(file, line));

    public static MethodInvocation Invocation(string? caller, string? target, string displayName, InvocationKind kind, string file = "Test.cs", int line = 1) =>
        new(caller, target, displayName, kind, Ev(file, line));

    public static CodeAnalysisResult CodeResult(
        IReadOnlyList<NamespaceInfo>? namespaces = null,
        IReadOnlyList<TypeDeclaration>? types = null,
        IReadOnlyList<MethodDeclaration>? methods = null,
        IReadOnlyList<FieldDeclaration>? fields = null,
        IReadOnlyList<PropertyDeclaration>? properties = null,
        IReadOnlyList<MethodInvocation>? invocations = null,
        IReadOnlyList<ControlFlowNode>? controlFlowNodes = null,
        IReadOnlyList<ControlFlowEdge>? controlFlowEdges = null) =>
        new("C#", namespaces ?? [], types ?? [], methods ?? [], properties ?? [], fields ?? [], invocations ?? [], controlFlowNodes ?? [], controlFlowEdges ?? []);

    public static ControlFlowNode CfNode(string id, ControlFlowNodeKind kind, BranchCondition? condition = null, string file = "Test.cs", int line = 1) =>
        new(id, kind, Ev(file, line), condition);

    public static ControlFlowEdge CfEdge(string sourceId, string targetId, ControlFlowEdgeKind kind, string file = "Test.cs", int line = 1) =>
        new(sourceId, targetId, kind, Ev(file, line));

    public static BranchCondition Condition(string expression, string file = "Test.cs", int line = 1) =>
        new(expression, Ev(file, line));

    public static DatabaseObject DbObject(
        string id, DatabaseObjectKind kind, string? schema = null, IReadOnlyList<string>? columns = null,
        IReadOnlyList<string>? primaryKey = null, IReadOnlyList<string>? parameters = null, string file = "Schema.sql", int line = 1) =>
        new(id, ShortName(id), schema, kind, columns ?? [], primaryKey ?? [], parameters ?? [], Confidence.High, Ev(file, line));

    public static SqlStatement Sql(
        string id, SqlOperationKind operation, IReadOnlyList<TableAccess>? tables = null, string? callerMethodId = null,
        bool isDynamic = false, Confidence confidence = Confidence.High, string file = "Test.sql", int line = 1) =>
        new(id, operation, tables ?? [], [], [], [], [], [], [], [], [], callerMethodId, isDynamic, confidence, "SQL", Ev(file, line));

    public static DatabaseRelationship Fk(string fromTable, string fromColumn, string toTable, string toColumn, string file = "Schema.sql", int line = 1) =>
        new(fromTable, fromColumn, toTable, toColumn, Confidence.High, Ev(file, line));

    public static SqlAnalysisResult SqlResult(
        IReadOnlyList<DatabaseObject>? objects = null,
        IReadOnlyList<SqlStatement>? statements = null,
        IReadOnlyList<DatabaseRelationship>? relationships = null) =>
        new("T-SQL", objects ?? [], statements ?? [], relationships ?? [], []);

    private static string ShortName(string id) => id.Contains('.') ? id[(id.LastIndexOf('.') + 1)..] : id;

    private static string ShortMethodName(string id)
    {
        var paren = id.IndexOf('(');
        var head = paren >= 0 ? id[..paren] : id;
        return ShortName(head);
    }
}
