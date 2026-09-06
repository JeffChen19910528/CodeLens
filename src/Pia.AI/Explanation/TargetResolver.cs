using Pia.Analysis.Knowledge;
using Pia.Core.Models;

namespace Pia.AI.Explanation;

/// <summary>
/// Resolves a user-supplied target string to exactly one <see cref="KnowledgeNode"/> (Phase 6-4
/// §5-§7), using only <see cref="KnowledgeGraphQuery"/>'s existing lookups — never a new node,
/// never an arbitrary pick among several matches. Resolution is tried in order from most to least
/// specific, and stops at the first stage that yields any match at all:
///
/// 1. Exact stable <see cref="KnowledgeNode.Id"/> match (the id is authoritative and unambiguous
///    by construction — this is what a caller re-supplying a previous result's id hits).
/// 2. Exact <see cref="KnowledgeNode.Label"/> match (e.g. two different methods can both be named
///    "CreateOrder" — this stage is exactly where that becomes <see cref="TargetResolutionKind.Ambiguous"/>).
/// 3. A broader substring match via <see cref="KnowledgeGraphQuery.FindNodes"/>, for a partial name.
/// </summary>
public static class TargetResolver
{
    public static TargetResolution Resolve(KnowledgeGraph graph, string target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return new TargetResolution(TargetResolutionKind.NotFound, null, []);
        }

        var query = new KnowledgeGraphQuery(graph);

        if (query.GetNode(target) is { } byId)
        {
            return new TargetResolution(TargetResolutionKind.Resolved, byId, [byId]);
        }

        var byExactLabel = graph.Nodes.Where(n => n.Label == target).ToList();
        if (byExactLabel.Count > 0)
        {
            return byExactLabel.Count == 1
                ? new TargetResolution(TargetResolutionKind.Resolved, byExactLabel[0], byExactLabel)
                : new TargetResolution(TargetResolutionKind.Ambiguous, null, byExactLabel);
        }

        var byPartialMatch = query.FindNodes(target);
        return byPartialMatch.Count switch
        {
            0 => new TargetResolution(TargetResolutionKind.NotFound, null, []),
            1 => new TargetResolution(TargetResolutionKind.Resolved, byPartialMatch[0], byPartialMatch),
            _ => new TargetResolution(TargetResolutionKind.Ambiguous, null, byPartialMatch),
        };
    }
}
