namespace Pia.Analysis.Knowledge;

/// <summary>Predecessor links of a breadth-first search from one source node.</summary>
public sealed class ShortestPathTree
{
    private readonly string _sourceId;
    private readonly IReadOnlyDictionary<string, string> _previous;

    internal ShortestPathTree(string sourceId, IReadOnlyDictionary<string, string> previous)
    {
        _sourceId = sourceId;
        _previous = previous;
    }

    /// <summary>Node ids from the source to <paramref name="targetId"/> inclusive, or null if the search did not reach it.</summary>
    public IReadOnlyList<string>? PathTo(string targetId)
    {
        if (targetId != _sourceId && !_previous.ContainsKey(targetId))
        {
            return null;
        }

        var path = new List<string> { targetId };
        for (var current = targetId; current != _sourceId;)
        {
            current = _previous[current];
            path.Add(current);
        }

        path.Reverse();
        return path;
    }
}
