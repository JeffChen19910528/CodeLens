namespace Pia.AI.Documentation;

/// <summary>
/// Non-prose material a future document generator can attach to a <see cref="DocumentSection"/>
/// (Phase 7-1 §5) — deliberately just an extensible tag for this phase, since no generator here
/// actually emits diagrams. Real Mermaid/architecture/sequence/ERD diagram *generation* is Phase
/// 7-2+ work; this enum only establishes the future-compatible shape.
/// </summary>
public enum DocumentArtifactKind
{
    Mermaid,
    Json,
}
