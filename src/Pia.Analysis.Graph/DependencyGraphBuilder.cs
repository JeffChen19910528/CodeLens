using Pia.Core.Models;

namespace Pia.Analysis.Graph;

/// <summary>
/// Builds the type-level <see cref="DependencyGraph"/> (Phase 4 §1) purely from a
/// <see cref="CodeAnalysisResult"/> — no new identifiers are invented, every edge endpoint is an
/// existing <see cref="TypeDeclaration.Id"/>.
/// </summary>
internal static class DependencyGraphBuilder
{
    public static DependencyGraph Build(CodeAnalysisResult csharp)
    {
        var knownTypeIds = csharp.Types.Select(t => t.Id).ToHashSet();
        var methodsById = csharp.Methods.ToDictionary(m => m.Id);

        var edges = new List<DependencyEdge>();

        foreach (var type in csharp.Types)
        {
            if (type.BaseType is not null && knownTypeIds.Contains(type.BaseType))
            {
                edges.Add(new DependencyEdge(type.Id, type.BaseType, DependencyKind.Inheritance, type.Evidence));
            }

            foreach (var iface in type.Interfaces.Where(knownTypeIds.Contains))
            {
                edges.Add(new DependencyEdge(type.Id, iface, DependencyKind.InterfaceImplementation, type.Evidence));
            }
        }

        foreach (var method in csharp.Methods)
        {
            var kind = method.IsConstructor ? DependencyKind.ConstructorInjection : DependencyKind.ParameterDependency;
            foreach (var parameter in method.Parameters.Where(p => knownTypeIds.Contains(p.Type)))
            {
                edges.Add(new DependencyEdge(method.ContainingTypeId, parameter.Type, kind, method.Evidence));
            }
        }

        foreach (var field in csharp.Fields.Where(f => knownTypeIds.Contains(f.Type)))
        {
            edges.Add(new DependencyEdge(field.ContainingTypeId, field.Type, DependencyKind.FieldDependency, field.Evidence));
        }

        foreach (var property in csharp.Properties.Where(p => knownTypeIds.Contains(p.Type)))
        {
            edges.Add(new DependencyEdge(property.ContainingTypeId, property.Type, DependencyKind.PropertyDependency, property.Evidence));
        }

        foreach (var invocation in csharp.Invocations)
        {
            if (invocation.TargetMethodId is null || !methodsById.TryGetValue(invocation.TargetMethodId, out var target))
            {
                continue;
            }

            var fromType = invocation.CallerMethodId is not null && methodsById.TryGetValue(invocation.CallerMethodId, out var caller)
                ? caller.ContainingTypeId
                : null;

            if (fromType is null || fromType == target.ContainingTypeId || !knownTypeIds.Contains(target.ContainingTypeId))
            {
                continue;
            }

            var kind = invocation.Kind == InvocationKind.Constructor ? DependencyKind.ObjectCreation : DependencyKind.MethodInvocation;
            edges.Add(new DependencyEdge(fromType, target.ContainingTypeId, kind, invocation.Evidence));
        }

        var nodes = edges.SelectMany(e => new[] { e.FromTypeId, e.ToTypeId }).Distinct().ToList();
        return new DependencyGraph(nodes, edges);
    }
}
