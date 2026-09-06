namespace Pia.AI.SystemUnderstanding;

/// <summary>
/// A purely structural grouping dimension (Phase 6-6-2 §14) — namespace, source file, type kind,
/// or database schema/object kind. Deliberately not "module" or "business area": those are
/// semantic classifications that belong to Phase 6-6-3's AI interpretation, never to this
/// deterministic layer.
/// </summary>
public enum ComponentGroupingDimension
{
    Namespace,
    SourceFile,
    TypeKind,
    DatabaseSchema,
    DatabaseObjectKind,
}
