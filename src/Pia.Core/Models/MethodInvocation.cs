namespace Pia.Core.Models;

/// <summary>
/// One call site (Skill.md §11, Call Graph). <see cref="TargetMethodId"/> is populated only when
/// the analyzer could semantically resolve the callee (matching a <see cref="MethodDeclaration.Id"/>
/// or an external symbol's equivalent id) — an unresolved call is not an error, it is recorded with
/// <see cref="Kind"/> = <see cref="InvocationKind.Unknown"/> and <c>TargetMethodId = null</c> rather
/// than being dropped or guessed at (Skill.md §4.2, Confirmed vs. Unknown).
/// </summary>
public sealed record MethodInvocation(
    string? CallerMethodId,
    string? TargetMethodId,
    string TargetDisplayName,
    InvocationKind Kind,
    SourceEvidence Evidence);
