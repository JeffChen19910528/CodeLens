using Pia.Core.Models;

namespace Pia.Analysis.Graph.Tests;

/// <summary>Small factories for hand-built Core-model fixtures, so graph-builder tests don't need a real Roslyn/ScriptDom pass.</summary>
internal static class GraphTestHelpers
{
    public static SourceEvidence Ev(string file = "Test.cs", int line = 1) => new(file, line, line, 1, 1);

    public static TypeDeclaration TypeDecl(
        string id, TypeKind kind = TypeKind.Class, string? baseType = null, IReadOnlyList<string>? interfaces = null,
        string file = "Test.cs", int line = 1) =>
        new(id, ShortName(id), null, kind, baseType, interfaces ?? [], [], Ev(file, line));

    public static MethodDeclaration MethodDecl(
        string id, string containingTypeId, IReadOnlyList<ParameterInfo>? parameters = null, bool isConstructor = false,
        IReadOnlyList<string>? modifiers = null, string file = "Test.cs", int line = 1) =>
        new(id, ShortMethodName(id), containingTypeId, isConstructor ? null : "void", parameters ?? [],
            modifiers ?? ["public"], false, isConstructor, Ev(file, line));

    public static FieldDeclaration FieldDecl(string id, string containingTypeId, string type, string file = "Test.cs", int line = 1) =>
        new(id, ShortName(id), containingTypeId, type, ["private"], Ev(file, line));

    public static PropertyDeclaration PropertyDecl(string id, string containingTypeId, string type, string file = "Test.cs", int line = 1) =>
        new(id, ShortName(id), containingTypeId, type, true, true, ["public"], Ev(file, line));

    public static MethodInvocation Invocation(
        string? caller, string? target, string displayName, InvocationKind kind, string file = "Test.cs", int line = 1) =>
        new(caller, target, displayName, kind, Ev(file, line));

    public static CodeAnalysisResult CodeResult(
        IReadOnlyList<TypeDeclaration>? types = null,
        IReadOnlyList<MethodDeclaration>? methods = null,
        IReadOnlyList<FieldDeclaration>? fields = null,
        IReadOnlyList<PropertyDeclaration>? properties = null,
        IReadOnlyList<MethodInvocation>? invocations = null) =>
        new("C#", [], types ?? [], methods ?? [], properties ?? [], fields ?? [], invocations ?? [], [], []);

    public static SqlStatement Sql(
        string id, SqlOperationKind operation, IReadOnlyList<TableAccess>? tables = null, string? callerMethodId = null,
        bool isDynamic = false, Confidence confidence = Confidence.High, string file = "Test.sql", int line = 1) =>
        new(id, operation, tables ?? [], [], [], [], [], [], [], [], [], callerMethodId, isDynamic, confidence, "SQL", Ev(file, line));

    public static SqlAnalysisResult SqlResult(IReadOnlyList<SqlStatement>? statements = null) =>
        new("T-SQL", [], statements ?? [], [], []);

    private static string ShortName(string id) => id.Contains('.') ? id[(id.LastIndexOf('.') + 1)..] : id;

    private static string ShortMethodName(string id)
    {
        var paren = id.IndexOf('(');
        var head = paren >= 0 ? id[..paren] : id;
        return ShortName(head);
    }
}
