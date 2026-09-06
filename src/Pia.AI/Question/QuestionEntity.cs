using Pia.Core.Models;

namespace Pia.AI.Question;

/// <summary>
/// A candidate reference to something in the analyzed project, extracted from question text
/// (Phase 6-5 §6) — this is a *guess*, not a fact. <see cref="SuggestedKind"/> reuses
/// <see cref="KnowledgeNodeKind"/> rather than a new type (null means no kind guess was made).
/// Nothing here is trusted until it is resolved against the Knowledge Graph via
/// <see cref="Explanation.TargetResolver"/> — a candidate that doesn't resolve is simply dropped,
/// never treated as if it existed.
/// </summary>
public sealed record QuestionEntity(string Text, KnowledgeNodeKind? SuggestedKind, Confidence Confidence);
