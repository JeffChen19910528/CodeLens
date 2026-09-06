namespace Pia.Core.Models;

/// <summary>
/// One control-flow construct instance (Phase 7-4D-3B-1) — a pure evidence model with no dependency
/// on Roslyn/<c>SyntaxNode</c>/<c>SemanticModel</c>/<c>KnowledgeGraph</c>/AI, matching this
/// codebase's other Core evidence records. <paramref name="Id"/> is a stable, deterministic
/// identifier supplied by the producer (never <c>Guid.NewGuid()</c>, a timestamp, or a memory
/// address) — this phase does not decide how that id is generated, only that it must be stable, the
/// same convention already used for every other Core model's <c>Id</c>. <paramref name="Condition"/>
/// is populated when <paramref name="Kind"/> is <see cref="ControlFlowNodeKind.Decision"/>, and
/// (since Phase 8-2) also when <paramref name="Kind"/> is <see cref="ControlFlowNodeKind.LoopStart"/>
/// for a loop whose source has an explicit boolean condition (<c>while</c>/<c>do-while</c>/a
/// bounded <c>for</c>) — a <c>foreach</c> or an unbounded <c>for(;;)</c> has no such expression in
/// source, so its <c>LoopStart</c> still passes <c>null</c> rather than fabricating one. Every other
/// kind passes <c>null</c> — the type does not enforce this itself (that would require validation
/// logic this phase does not add), it is a producer responsibility for whichever phase creates
/// instances.
/// </summary>
public sealed record ControlFlowNode(string Id, ControlFlowNodeKind Kind, SourceEvidence Evidence, BranchCondition? Condition);
