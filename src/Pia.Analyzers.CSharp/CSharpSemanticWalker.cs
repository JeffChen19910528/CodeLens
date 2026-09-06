using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pia.Core.Models;
using CoreTypeKind = Pia.Core.Models.TypeKind;

namespace Pia.Analyzers.CSharp;

/// <summary>
/// Walks one syntax tree, using its <see cref="SemanticModel"/> to turn declarations and call
/// sites into the language-neutral Core model. Roslyn types never escape this project.
/// </summary>
internal sealed class CSharpSemanticWalker(
    SemanticModel model,
    List<NamespaceInfo> namespaces,
    List<TypeDeclaration> types,
    List<MethodDeclaration> methods,
    List<PropertyDeclaration> properties,
    List<FieldDeclaration> fields,
    List<MethodInvocation> invocations,
    List<ControlFlowNode> controlFlowNodes,
    List<ControlFlowEdge> controlFlowEdges) : CSharpSyntaxWalker
{
    public override void VisitNamespaceDeclaration(NamespaceDeclarationSyntax node)
    {
        namespaces.Add(new NamespaceInfo(node.Name.ToString(), BuildEvidence(node)));
        base.VisitNamespaceDeclaration(node);
    }

    public override void VisitFileScopedNamespaceDeclaration(FileScopedNamespaceDeclarationSyntax node)
    {
        namespaces.Add(new NamespaceInfo(node.Name.ToString(), BuildEvidence(node)));
        base.VisitFileScopedNamespaceDeclaration(node);
    }

    public override void VisitClassDeclaration(ClassDeclarationSyntax node)
    {
        AddType(node, CoreTypeKind.Class);
        base.VisitClassDeclaration(node);
    }

    public override void VisitInterfaceDeclaration(InterfaceDeclarationSyntax node)
    {
        AddType(node, CoreTypeKind.Interface);
        base.VisitInterfaceDeclaration(node);
    }

    public override void VisitStructDeclaration(StructDeclarationSyntax node)
    {
        AddType(node, CoreTypeKind.Struct);
        base.VisitStructDeclaration(node);
    }

    public override void VisitEnumDeclaration(EnumDeclarationSyntax node)
    {
        if (model.GetDeclaredSymbol(node) is { } symbol)
        {
            types.Add(new TypeDeclaration(
                Id: SymbolId(symbol),
                Name: symbol.Name,
                Namespace: NamespaceOf(symbol),
                Kind: CoreTypeKind.Enum,
                BaseType: null,
                Interfaces: [],
                Modifiers: GetModifiers(symbol),
                Evidence: BuildEvidence(node)));
        }

        base.VisitEnumDeclaration(node);
    }

    private void AddType(TypeDeclarationSyntax node, CoreTypeKind kind)
    {
        if (model.GetDeclaredSymbol(node) is not INamedTypeSymbol symbol)
        {
            return;
        }

        var baseType = symbol.BaseType is { SpecialType: not SpecialType.System_Object } baseSymbol
            ? SymbolId(baseSymbol)
            : null;

        types.Add(new TypeDeclaration(
            Id: SymbolId(symbol),
            Name: symbol.Name,
            Namespace: NamespaceOf(symbol),
            Kind: kind,
            BaseType: baseType,
            Interfaces: symbol.Interfaces.Select(SymbolId).ToList(),
            Modifiers: GetModifiers(symbol),
            Evidence: BuildEvidence(node)));
    }

    public override void VisitMethodDeclaration(MethodDeclarationSyntax node)
    {
        if (model.GetDeclaredSymbol(node) is { } symbol)
        {
            methods.Add(new MethodDeclaration(
                Id: SymbolId(symbol),
                Name: symbol.Name,
                ContainingTypeId: ContainingTypeIdOf(symbol),
                ReturnType: SymbolId(symbol.ReturnType),
                Parameters: symbol.Parameters.Select(p => new ParameterInfo(p.Name, SymbolId(p.Type))).ToList(),
                Modifiers: GetModifiers(symbol),
                IsAsync: symbol.IsAsync,
                IsConstructor: false,
                Evidence: BuildEvidence(node)));

            ControlFlowExtractor.Extract(node.Body, SymbolId(symbol), controlFlowNodes, controlFlowEdges);
        }

        base.VisitMethodDeclaration(node);
    }

    public override void VisitConstructorDeclaration(ConstructorDeclarationSyntax node)
    {
        if (model.GetDeclaredSymbol(node) is { } symbol)
        {
            methods.Add(new MethodDeclaration(
                Id: SymbolId(symbol),
                Name: symbol.Name,
                ContainingTypeId: ContainingTypeIdOf(symbol),
                ReturnType: null,
                Parameters: symbol.Parameters.Select(p => new ParameterInfo(p.Name, SymbolId(p.Type))).ToList(),
                Modifiers: GetModifiers(symbol),
                IsAsync: false,
                IsConstructor: true,
                Evidence: BuildEvidence(node)));

            ControlFlowExtractor.Extract(node.Body, SymbolId(symbol), controlFlowNodes, controlFlowEdges);
        }

        base.VisitConstructorDeclaration(node);
    }

    public override void VisitPropertyDeclaration(PropertyDeclarationSyntax node)
    {
        if (model.GetDeclaredSymbol(node) is { } symbol)
        {
            properties.Add(new PropertyDeclaration(
                Id: SymbolId(symbol),
                Name: symbol.Name,
                ContainingTypeId: ContainingTypeIdOf(symbol),
                Type: SymbolId(symbol.Type),
                HasGetter: symbol.GetMethod is not null,
                HasSetter: symbol.SetMethod is not null,
                Modifiers: GetModifiers(symbol),
                Evidence: BuildEvidence(node)));
        }

        base.VisitPropertyDeclaration(node);
    }

    public override void VisitFieldDeclaration(FieldDeclarationSyntax node)
    {
        foreach (var variable in node.Declaration.Variables)
        {
            if (model.GetDeclaredSymbol(variable) is IFieldSymbol symbol)
            {
                fields.Add(new FieldDeclaration(
                    Id: SymbolId(symbol),
                    Name: symbol.Name,
                    ContainingTypeId: ContainingTypeIdOf(symbol),
                    Type: SymbolId(symbol.Type),
                    Modifiers: GetModifiers(symbol),
                    Evidence: BuildEvidence(variable)));
            }
        }

        base.VisitFieldDeclaration(node);
    }

    public override void VisitInvocationExpression(InvocationExpressionSyntax node)
    {
        var symbolInfo = model.GetSymbolInfo(node);
        var resolved = symbolInfo.Symbol as IMethodSymbol
            ?? symbolInfo.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();

        var displayName = node.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            _ => node.Expression.ToString(),
        };

        var kind = resolved switch
        {
            null => InvocationKind.Unknown,
            { IsStatic: true } => InvocationKind.StaticMethod,
            { ContainingType.TypeKind: Microsoft.CodeAnalysis.TypeKind.Interface } => InvocationKind.InterfaceMethod,
            _ => InvocationKind.InstanceMethod,
        };

        invocations.Add(new MethodInvocation(
            CallerMethodId: FindEnclosingMethodId(node),
            TargetMethodId: resolved is not null ? SymbolId(resolved) : null,
            TargetDisplayName: displayName,
            Kind: kind,
            Evidence: BuildEvidence(node)));

        base.VisitInvocationExpression(node);
    }

    public override void VisitObjectCreationExpression(ObjectCreationExpressionSyntax node)
    {
        var resolved = model.GetSymbolInfo(node).Symbol as IMethodSymbol;

        invocations.Add(new MethodInvocation(
            CallerMethodId: FindEnclosingMethodId(node),
            TargetMethodId: resolved is not null ? SymbolId(resolved) : null,
            TargetDisplayName: node.Type.ToString(),
            Kind: InvocationKind.Constructor,
            Evidence: BuildEvidence(node)));

        base.VisitObjectCreationExpression(node);
    }

    private string? FindEnclosingMethodId(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case MethodDeclarationSyntax method:
                    return model.GetDeclaredSymbol(method) is { } m ? SymbolId(m) : null;
                case ConstructorDeclarationSyntax ctor:
                    return model.GetDeclaredSymbol(ctor) is { } c ? SymbolId(c) : null;
            }
        }

        return null;
    }

    private static string? NamespaceOf(ISymbol symbol) =>
        symbol.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : null;

    private static string ContainingTypeIdOf(ISymbol symbol) =>
        symbol.ContainingType is { } containingType ? SymbolId(containingType) : string.Empty;

    internal static SourceEvidence BuildEvidence(SyntaxNode node)
    {
        var span = node.GetLocation().GetLineSpan();
        return new SourceEvidence(
            FilePath: span.Path,
            StartLine: span.StartLinePosition.Line + 1,
            EndLine: span.EndLinePosition.Line + 1,
            StartColumn: span.StartLinePosition.Character + 1,
            EndColumn: span.EndLinePosition.Character + 1);
    }

    /// <summary>
    /// A stable, fully-qualified identifier used to cross-reference symbols — including across
    /// files, since it is derived purely from the symbol, not from where it was declared.
    /// <see cref="SymbolDisplayFormat.FullyQualifiedFormat"/> is not enough on its own: its
    /// <c>MemberOptions</c> is <c>None</c>, so a method/property/field symbol displays as just
    /// its bare name with no containing type — which would collide two identically-named
    /// members on different types into the same id. This format adds the containing type
    /// (and, for methods, parameter types so overloads get distinct ids) on top of it.
    /// </summary>
    private static readonly SymbolDisplayFormat IdFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        memberOptions: SymbolDisplayMemberOptions.IncludeContainingType | SymbolDisplayMemberOptions.IncludeParameters,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    private static string SymbolId(ISymbol symbol) => symbol.ToDisplayString(IdFormat);

    private static List<string> GetModifiers(ISymbol symbol)
    {
        var modifiers = new List<string> { AccessibilityToString(symbol.DeclaredAccessibility) };
        if (symbol.IsStatic) modifiers.Add("static");
        if (symbol.IsAbstract) modifiers.Add("abstract");
        if (symbol.IsVirtual) modifiers.Add("virtual");
        if (symbol.IsOverride) modifiers.Add("override");
        if (symbol.IsSealed) modifiers.Add("sealed");
        if (symbol is IMethodSymbol { IsAsync: true }) modifiers.Add("async");
        return modifiers;
    }

    private static string AccessibilityToString(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => "public",
        Accessibility.Private => "private",
        Accessibility.Protected => "protected",
        Accessibility.Internal => "internal",
        Accessibility.ProtectedOrInternal => "protected internal",
        Accessibility.ProtectedAndInternal => "private protected",
        _ => "unknown",
    };
}
