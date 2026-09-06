using Pia.Core.Models;

namespace Pia.Analysis.Graph;

/// <summary>
/// Builds the method-level <see cref="CallGraph"/> (Phase 4 §2, §3) from
/// <see cref="CodeAnalysisResult.Invocations"/> — the semantic resolution Roslyn already did in
/// Phase 2 stays authoritative; this only classifies and, for one specific safe case, extends it.
/// </summary>
internal static class CallGraphBuilder
{
    public static CallGraph Build(CodeAnalysisResult csharp)
    {
        var methodsById = csharp.Methods.ToDictionary(m => m.Id);
        var singleImplementationTargets = SingleImplementationMap(csharp);

        var edges = new List<CallGraphEdge>();

        foreach (var invocation in csharp.Invocations)
        {
            if (invocation.CallerMethodId is null)
            {
                // Never fabricate a caller (Phase 4 §5/§9 principle applied here too).
                continue;
            }

            var (targetId, callType, confidence, status) = Classify(invocation, methodsById, singleImplementationTargets);

            edges.Add(new CallGraphEdge(
                SourceMethodId: invocation.CallerMethodId,
                TargetMethodId: targetId,
                CallType: callType,
                ResolutionStatus: status,
                Confidence: confidence,
                Evidence: invocation.Evidence));
        }

        var nodeIds = edges
            .SelectMany(e => new[] { e.SourceMethodId, e.TargetMethodId })
            .OfType<string>()
            .Distinct();

        var nodes = nodeIds
            .Select(id => new CallGraphNode(id, methodsById.TryGetValue(id, out var m) ? m.ContainingTypeId : null))
            .ToList();

        return new CallGraph(nodes, edges);
    }

    private static (string? TargetId, CallType CallType, Confidence Confidence, ResolutionStatus Status) Classify(
        MethodInvocation invocation,
        IReadOnlyDictionary<string, MethodDeclaration> methodsById,
        IReadOnlyDictionary<string, string> singleImplementationTargets)
    {
        if (invocation.TargetMethodId is null)
        {
            return (null, CallType.Unknown, Confidence.Low, ResolutionStatus.Unresolved);
        }

        switch (invocation.Kind)
        {
            case InvocationKind.Constructor:
                return (invocation.TargetMethodId, CallType.Constructor, Confidence.High, ResolutionStatus.Resolved);

            case InvocationKind.StaticMethod:
                return (invocation.TargetMethodId, CallType.Static, Confidence.High, ResolutionStatus.Resolved);

            case InvocationKind.InterfaceMethod:
                // If exactly one analyzed class implements this interface and declares a matching
                // method, bridge to it (an evidence-backed inference — never done when ambiguous).
                if (singleImplementationTargets.TryGetValue(invocation.TargetMethodId, out var concreteId))
                {
                    return (concreteId, CallType.Interface, Confidence.Medium, ResolutionStatus.Resolved);
                }

                return (invocation.TargetMethodId, CallType.Interface, Confidence.Medium, ResolutionStatus.Resolved);

            case InvocationKind.InstanceMethod:
                var isVirtual = methodsById.TryGetValue(invocation.TargetMethodId, out var target) &&
                    (target.Modifiers.Contains("virtual") || target.Modifiers.Contains("override"));
                return isVirtual
                    ? (invocation.TargetMethodId, CallType.Virtual, Confidence.Medium, ResolutionStatus.Resolved)
                    : (invocation.TargetMethodId, CallType.Direct, Confidence.High, ResolutionStatus.Resolved);

            default:
                return (null, CallType.Unknown, Confidence.Low, ResolutionStatus.Unresolved);
        }
    }

    /// <summary>Maps an interface method id to the one concrete implementation's matching method id, only when unambiguous.</summary>
    private static Dictionary<string, string> SingleImplementationMap(CodeAnalysisResult csharp)
    {
        var implementersByInterface = new Dictionary<string, List<TypeDeclaration>>();
        foreach (var type in csharp.Types.Where(t => t.Kind is TypeKind.Class or TypeKind.Struct))
        {
            foreach (var iface in type.Interfaces)
            {
                if (!implementersByInterface.TryGetValue(iface, out var list))
                {
                    implementersByInterface[iface] = list = [];
                }

                list.Add(type);
            }
        }

        var methodsByType = csharp.Methods
            .GroupBy(m => m.ContainingTypeId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var map = new Dictionary<string, string>();
        foreach (var interfaceMethod in csharp.Methods)
        {
            if (!implementersByInterface.TryGetValue(interfaceMethod.ContainingTypeId, out var implementers) || implementers.Count != 1)
            {
                continue;
            }

            if (!methodsByType.TryGetValue(implementers[0].Id, out var implementerMethods))
            {
                continue;
            }

            var matches = implementerMethods
                .Where(m => m.Name == interfaceMethod.Name && m.Parameters.Count == interfaceMethod.Parameters.Count)
                .ToList();

            if (matches.Count == 1)
            {
                map[interfaceMethod.Id] = matches[0].Id;
            }
        }

        return map;
    }
}
