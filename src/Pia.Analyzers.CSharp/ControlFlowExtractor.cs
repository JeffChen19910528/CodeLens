using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pia.Core.Models;

namespace Pia.Analyzers.CSharp;

/// <summary>
/// Phase 7-4D-3B-2A (if/if-else/nested-if/merge/return) extended by Phase 8-2 (loops + throw),
/// Phase 8-7 (try/catch/finally/exception paths), and Phase 8-9 (switch statements/expressions,
/// including patterns and guards). Scope after Phase 8-9: <c>if</c>/<c>if-else</c> decisions and
/// their branches, a provable merge point, <c>return</c>, <c>throw</c>,
/// <c>while</c>/<c>do-while</c>/<c>for</c>/<c>foreach</c> loops, <c>try</c>/<c>catch</c>(including
/// multiple catches, exception-type/filter evidence)/<c>finally</c>, and <c>switch</c> statements/
/// <c>switch</c> expressions (every case section/arm represented independently, exact case/pattern/
/// guard text preserved verbatim, <c>default</c>/discard <c>_</c> included honestly). <c>break</c>/
/// <c>continue</c>/<c>goto case</c>/<c>goto default</c> remain explicitly out of scope and are never
/// specially recognized — a switch section ending in <c>break</c> still converges correctly (it is
/// simply not the last *terminal* statement, exactly like every other non-`return`/`throw`
/// statement this extractor already treats as "falls through"), but a section ending in
/// <c>continue</c>/<c>goto case</c>/<c>goto default</c> is not specially modeled and may be
/// (incorrectly) treated as falling through to the switch's own merge point — a narrow, documented
/// limitation of the same kind as Phase 8-2's unrecognized <c>throw</c> *expression*.
///
/// This is a purely additive, syntax-only pass: it never touches <see cref="MethodInvocation"/>/
/// <see cref="CallGraphEdge"/> extraction (still done exclusively by
/// <see cref="CSharpSemanticWalker.VisitInvocationExpression"/>/<c>VisitObjectCreationExpression</c>),
/// so an existing CALLS relationship for a call made inside a branch or loop body is completely
/// unaffected — it is simply also, independently, now associated with a control-flow construct's
/// source span through this separate evidence list (Phase 7-4D-3A §11, "CALLS vs Control Flow": the
/// two are never combined).
///
/// This is a purely additive, syntax-only pass: it never touches <see cref="MethodInvocation"/>/
/// <see cref="CallGraphEdge"/> extraction (still done exclusively by
/// <see cref="CSharpSemanticWalker.VisitInvocationExpression"/>/<c>VisitObjectCreationExpression</c>),
/// so an existing CALLS relationship for a call made inside a branch or loop body is completely
/// unaffected — it is simply also, independently, now associated with a control-flow construct's
/// source span through this separate evidence list (Phase 7-4D-3A §11, "CALLS vs Control Flow": the
/// two are never combined).
/// </summary>
internal static class ControlFlowExtractor
{
    /// <summary>
    /// Extracts control-flow evidence from one method/constructor body. <paramref name="methodId"/>
    /// is the same stable symbol id <see cref="CSharpSemanticWalker"/> already uses for
    /// <see cref="MethodDeclaration.Id"/> — every node id produced here is
    /// <c>"{methodId}#cf:{sequence}"</c>, where <c>sequence</c> increments over each of the
    /// deterministic <see cref="SyntaxNode.DescendantNodes"/> passes below (all <c>if</c>
    /// statements, then all loop constructs by a fixed type order, then all <c>return</c>
    /// statements, then all <c>throw</c> statements) — the same source always yields the same tree
    /// walked in the same fixed order, so this is fully deterministic without ever generating a
    /// random id, regardless of how the different construct kinds happen to interleave in source.
    /// </summary>
    public static void Extract(BlockSyntax? body, string methodId, List<ControlFlowNode> nodes, List<ControlFlowEdge> edges)
    {
        if (body is null)
        {
            return;
        }

        var sequence = 0;
        string NextId() => $"{methodId}#cf:{sequence++}";

        foreach (var ifStatement in body.DescendantNodes().OfType<IfStatementSyntax>())
        {
            ExtractIfStatement(ifStatement, NextId, nodes, edges);
        }

        foreach (var whileStatement in body.DescendantNodes().OfType<WhileStatementSyntax>())
        {
            var headerEvidence = CSharpSemanticWalker.BuildEvidence(whileStatement);
            var condition = new BranchCondition(whileStatement.Condition.ToString(), CSharpSemanticWalker.BuildEvidence(whileStatement.Condition));
            ExtractConditionFirstLoop(NextId, nodes, edges, headerEvidence, condition, whileStatement.Statement, hasNaturalExit: true);
        }

        foreach (var doStatement in body.DescendantNodes().OfType<DoStatementSyntax>())
        {
            ExtractDoStatement(doStatement, NextId, nodes, edges);
        }

        foreach (var forStatement in body.DescendantNodes().OfType<ForStatementSyntax>())
        {
            var headerEvidence = CSharpSemanticWalker.BuildEvidence(forStatement);
            var condition = forStatement.Condition is { } forCondition
                ? new BranchCondition(forCondition.ToString(), CSharpSemanticWalker.BuildEvidence(forCondition))
                : null;
            // A "for (;;)" with no condition has no source-derived exit test at all — emitting a
            // LoopExit here would invent a termination condition the source never states (Phase 8-2
            // "do not invent loop termination conditions").
            ExtractConditionFirstLoop(NextId, nodes, edges, headerEvidence, condition, forStatement.Statement, hasNaturalExit: condition is not null);
        }

        foreach (var forEachStatement in body.DescendantNodes().OfType<CommonForEachStatementSyntax>())
        {
            var headerEvidence = CSharpSemanticWalker.BuildEvidence(forEachStatement);
            // foreach has no explicit boolean condition in source (the enumerator's "has more items"
            // check is implicit, not a written expression) — Condition stays null rather than
            // fabricating one from the iterated expression. Enumeration completing is still a real,
            // source-derived exit path, so hasNaturalExit is true.
            ExtractConditionFirstLoop(NextId, nodes, edges, headerEvidence, condition: null, forEachStatement.Statement, hasNaturalExit: true);
        }

        foreach (var tryStatement in body.DescendantNodes().OfType<TryStatementSyntax>())
        {
            ExtractTryStatement(tryStatement, NextId, nodes, edges);
        }

        foreach (var switchStatement in body.DescendantNodes().OfType<SwitchStatementSyntax>())
        {
            ExtractSwitchStatement(switchStatement, NextId, nodes, edges);
        }

        foreach (var switchExpression in body.DescendantNodes().OfType<SwitchExpressionSyntax>())
        {
            ExtractSwitchExpression(switchExpression, NextId, nodes, edges);
        }

        foreach (var returnStatement in body.DescendantNodes().OfType<ReturnStatementSyntax>())
        {
            nodes.Add(new ControlFlowNode(NextId(), ControlFlowNodeKind.Return, CSharpSemanticWalker.BuildEvidence(returnStatement), null));
        }

        foreach (var throwStatement in body.DescendantNodes().OfType<ThrowStatementSyntax>())
        {
            nodes.Add(new ControlFlowNode(NextId(), ControlFlowNodeKind.Throw, CSharpSemanticWalker.BuildEvidence(throwStatement), null));
        }
    }

    private static void ExtractIfStatement(IfStatementSyntax ifStatement, Func<string> nextId, List<ControlFlowNode> nodes, List<ControlFlowEdge> edges)
    {
        var decisionId = nextId();
        var trueBranchId = nextId();
        var ifEvidence = CSharpSemanticWalker.BuildEvidence(ifStatement);

        nodes.Add(new ControlFlowNode(
            decisionId, ControlFlowNodeKind.Decision, ifEvidence,
            new BranchCondition(ifStatement.Condition.ToString(), CSharpSemanticWalker.BuildEvidence(ifStatement.Condition))));
        nodes.Add(new ControlFlowNode(trueBranchId, ControlFlowNodeKind.TrueBranch, CSharpSemanticWalker.BuildEvidence(ifStatement.Statement), null));
        edges.Add(new ControlFlowEdge(decisionId, trueBranchId, ControlFlowEdgeKind.Branch, ifEvidence));

        if (ifStatement.Else is not { } elseClause)
        {
            // A bare "if" with no "else" has no second explicit branch to converge with — creating
            // a Merge here would assert convergence for a path (the implicit "skip the if") this
            // extractor never modeled as its own node. No merge is fabricated (Phase 7-4D-3B-2A's
            // own "do not fabricate merge points" requirement).
            return;
        }

        var falseBranchId = nextId();
        nodes.Add(new ControlFlowNode(falseBranchId, ControlFlowNodeKind.FalseBranch, CSharpSemanticWalker.BuildEvidence(elseClause.Statement), null));
        edges.Add(new ControlFlowEdge(decisionId, falseBranchId, ControlFlowEdgeKind.Branch, ifEvidence));

        var trueTerminates = EndsInTerminalStatement(ifStatement.Statement);
        var falseTerminates = EndsInTerminalStatement(elseClause.Statement);

        if (trueTerminates && falseTerminates)
        {
            // Both branches return/throw — nothing after this if/else is reachable through either
            // one, so there is no real convergence point to record (Phase 7-4D-3B-2A "Return"
            // requirement, extended by Phase 8-2 to "throw": a terminal statement must never be
            // represented as falling through into a merge).
            return;
        }

        var mergeId = nextId();
        nodes.Add(new ControlFlowNode(mergeId, ControlFlowNodeKind.Merge, ifEvidence, null));

        if (!trueTerminates)
        {
            edges.Add(new ControlFlowEdge(trueBranchId, mergeId, ControlFlowEdgeKind.Merge, CSharpSemanticWalker.BuildEvidence(ifStatement.Statement)));
        }

        if (!falseTerminates)
        {
            edges.Add(new ControlFlowEdge(falseBranchId, mergeId, ControlFlowEdgeKind.Merge, CSharpSemanticWalker.BuildEvidence(elseClause.Statement)));
        }
    }

    /// <summary>
    /// Shared shape for <c>while</c>/bounded-or-unbounded <c>for</c>/<c>foreach</c> — every loop
    /// whose source structure checks a condition (explicit or implicit) BEFORE ever entering the
    /// body (Phase 8-2 "Loop Semantics": entry, condition, body, continuation, exit, back-edge are
    /// all distinguished). <paramref name="condition"/> is <c>null</c> exactly when the source has
    /// no explicit boolean expression to preserve (foreach) or the loop is unbounded
    /// (<c>for(;;)</c>); <paramref name="hasNaturalExit"/> is <c>false</c> only for the unbounded
    /// <c>for</c> case, where emitting a <see cref="ControlFlowNodeKind.LoopExit"/> would invent a
    /// termination condition the source never states.
    /// </summary>
    private static void ExtractConditionFirstLoop(
        Func<string> nextId, List<ControlFlowNode> nodes, List<ControlFlowEdge> edges,
        SourceEvidence headerEvidence, BranchCondition? condition, StatementSyntax bodyStatement, bool hasNaturalExit)
    {
        var loopStartId = nextId();
        var loopBodyId = nextId();

        nodes.Add(new ControlFlowNode(loopStartId, ControlFlowNodeKind.LoopStart, headerEvidence, condition));
        nodes.Add(new ControlFlowNode(loopBodyId, ControlFlowNodeKind.LoopBody, CSharpSemanticWalker.BuildEvidence(bodyStatement), null));
        edges.Add(new ControlFlowEdge(loopStartId, loopBodyId, ControlFlowEdgeKind.Branch, headerEvidence));

        if (!EndsInTerminalStatement(bodyStatement))
        {
            // The body falls through back to the condition check — the loop's back-edge. Omitted
            // when the body always returns/throws, since that repeat is then provably unreachable
            // (the same "do not fabricate a fall-through past a terminal statement" rule if/else
            // already applies, extended here to a loop body).
            edges.Add(new ControlFlowEdge(loopBodyId, loopStartId, ControlFlowEdgeKind.LoopBack, headerEvidence));
        }

        if (hasNaturalExit)
        {
            var loopExitId = nextId();
            nodes.Add(new ControlFlowNode(loopExitId, ControlFlowNodeKind.LoopExit, headerEvidence, null));
            edges.Add(new ControlFlowEdge(loopStartId, loopExitId, ControlFlowEdgeKind.LoopExit, headerEvidence));
        }
    }

    /// <summary>
    /// <c>do { body } while (condition);</c> — structurally the reverse of every other loop: the
    /// body always runs at least once before the condition is ever checked, so <c>LoopBody</c> (not
    /// <c>LoopStart</c>) is the construct's real entry point.
    /// </summary>
    private static void ExtractDoStatement(DoStatementSyntax doStatement, Func<string> nextId, List<ControlFlowNode> nodes, List<ControlFlowEdge> edges)
    {
        var headerEvidence = CSharpSemanticWalker.BuildEvidence(doStatement);
        var loopBodyId = nextId();
        nodes.Add(new ControlFlowNode(loopBodyId, ControlFlowNodeKind.LoopBody, CSharpSemanticWalker.BuildEvidence(doStatement.Statement), null));

        if (EndsInTerminalStatement(doStatement.Statement))
        {
            // The body always returns/throws before ever reaching the condition — the condition
            // check itself is provably unreachable, so no LoopStart/LoopExit/back-edge is fabricated
            // for it (mirrors if/else's "both branches terminate -> no merge" rule).
            return;
        }

        var loopStartId = nextId();
        var condition = new BranchCondition(doStatement.Condition.ToString(), CSharpSemanticWalker.BuildEvidence(doStatement.Condition));
        nodes.Add(new ControlFlowNode(loopStartId, ControlFlowNodeKind.LoopStart, headerEvidence, condition));

        // Body flows into the condition check the first (and every subsequent) time it completes —
        // ordinary sequential flow into a decision point, represented with Branch like every other
        // "flows into a construct" edge in this extractor.
        edges.Add(new ControlFlowEdge(loopBodyId, loopStartId, ControlFlowEdgeKind.Branch, headerEvidence));

        // Condition true -> repeat the body (the loop's actual back-edge).
        edges.Add(new ControlFlowEdge(loopStartId, loopBodyId, ControlFlowEdgeKind.LoopBack, headerEvidence));

        // Condition false -> a real, source-derived exit.
        var loopExitId = nextId();
        nodes.Add(new ControlFlowNode(loopExitId, ControlFlowNodeKind.LoopExit, headerEvidence, null));
        edges.Add(new ControlFlowEdge(loopStartId, loopExitId, ControlFlowEdgeKind.LoopExit, headerEvidence));
    }

    /// <summary>
    /// <c>try</c>/<c>catch</c>(es)/<c>finally</c> (Phase 8-7). <see cref="ControlFlowNodeKind.TryBlock"/>
    /// gets one <see cref="ControlFlowEdgeKind.ExceptionPath"/> edge to each
    /// <see cref="ControlFlowNodeKind.CatchBlock"/>, in source order — always emitted regardless of
    /// whether the try body's last statement is terminal, since an exception can be raised at any
    /// point inside the try body, not only at its end (Phase 8-7 "do not fabricate runtime exception
    /// behavior that cannot be established statically" is respected the other way: this only
    /// asserts the syntactic *possibility* the source structure proves, never that a specific
    /// exception will actually be thrown or caught).
    ///
    /// <c>finally</c> is real C# semantics, not an inference: it always executes after the try body
    /// or any catch body completes, however that body completes — falling through, returning, or
    /// throwing. So when a <c>finally</c> clause exists, <c>TryBlock</c>/each <c>CatchBlock</c> gets
    /// an unconditional edge into it (Phase 8-7 §9's own "do not incorrectly treat finally as
    /// unreachable merely because the try contains a return") — the one deliberate exception to this
    /// extractor's usual "omit the edge past a terminal statement" rule. Nothing is modeled *after*
    /// <c>Finally</c> itself, exactly like nothing is modeled after an if/else <c>Merge</c> or a
    /// loop's <c>LoopExit</c> — this extractor never claims to know what specific statement follows
    /// a construct in the enclosing method body.
    ///
    /// With no <c>finally</c>, try-normal and every non-terminal catch-normal converge on a single
    /// <see cref="ControlFlowNodeKind.Merge"/> — created only when at least one such real,
    /// non-terminal path exists, mirroring if/else's own "never fabricate a merge point" rule
    /// exactly.
    /// </summary>
    private static void ExtractTryStatement(TryStatementSyntax tryStatement, Func<string> nextId, List<ControlFlowNode> nodes, List<ControlFlowEdge> edges)
    {
        var tryEvidence = CSharpSemanticWalker.BuildEvidence(tryStatement.Block);
        var tryId = nextId();
        nodes.Add(new ControlFlowNode(tryId, ControlFlowNodeKind.TryBlock, tryEvidence, null));

        var catches = new List<(string Id, bool Terminates, SourceEvidence Evidence)>();
        foreach (var catchClause in tryStatement.Catches)
        {
            var catchEvidence = CSharpSemanticWalker.BuildEvidence(catchClause.Block);
            var catchId = nextId();
            nodes.Add(new ControlFlowNode(catchId, ControlFlowNodeKind.CatchBlock, catchEvidence, BuildCatchCondition(catchClause)));
            edges.Add(new ControlFlowEdge(tryId, catchId, ControlFlowEdgeKind.ExceptionPath, CSharpSemanticWalker.BuildEvidence(catchClause)));
            catches.Add((catchId, EndsInTerminalStatement(catchClause.Block), catchEvidence));
        }

        var tryTerminates = EndsInTerminalStatement(tryStatement.Block);

        if (tryStatement.Finally is { } finallyClause)
        {
            var finallyEvidence = CSharpSemanticWalker.BuildEvidence(finallyClause.Block);
            var finallyId = nextId();
            nodes.Add(new ControlFlowNode(finallyId, ControlFlowNodeKind.Finally, finallyEvidence, null));

            edges.Add(new ControlFlowEdge(tryId, finallyId, ControlFlowEdgeKind.Branch, tryEvidence));
            foreach (var (catchId, _, catchEvidence) in catches)
            {
                edges.Add(new ControlFlowEdge(catchId, finallyId, ControlFlowEdgeKind.Branch, catchEvidence));
            }

            return;
        }

        var convergingSources = new List<string>();
        if (!tryTerminates)
        {
            convergingSources.Add(tryId);
        }

        convergingSources.AddRange(catches.Where(c => !c.Terminates).Select(c => c.Id));

        if (convergingSources.Count == 0)
        {
            return;
        }

        var mergeId = nextId();
        nodes.Add(new ControlFlowNode(mergeId, ControlFlowNodeKind.Merge, tryEvidence, null));
        foreach (var sourceId in convergingSources)
        {
            edges.Add(new ControlFlowEdge(sourceId, mergeId, ControlFlowEdgeKind.Merge, tryEvidence));
        }
    }

    /// <summary>
    /// The catch clause's exception type (when explicitly declared) and/or filter expression
    /// (<c>when (...)</c>), preserved verbatim as source evidence — never inferred, never fabricated
    /// for a bare <c>catch { }</c> with neither (Phase 8-7 "do not infer exception types when the
    /// source does not specify one"). A filter is preserved as plain syntax text rather than any
    /// semantic claim about when it evaluates true.
    /// </summary>
    private static BranchCondition? BuildCatchCondition(CatchClauseSyntax catchClause)
    {
        var typeText = catchClause.Declaration?.Type.ToString();
        var filterText = catchClause.Filter?.FilterExpression.ToString();

        string? expression = (typeText, filterText) switch
        {
            (not null, not null) => $"{typeText} when ({filterText})",
            (not null, null) => typeText,
            (null, not null) => $"when ({filterText})",
            (null, null) => null,
        };

        if (expression is null)
        {
            return null;
        }

        var evidenceNode = (SyntaxNode?)catchClause.Declaration ?? catchClause.Filter ?? (SyntaxNode)catchClause;
        return new BranchCondition(expression, CSharpSemanticWalker.BuildEvidence(evidenceNode));
    }

    /// <summary>
    /// <c>switch</c> statement (Phase 8-9). The switch's own selection point reuses
    /// <see cref="ControlFlowNodeKind.Decision"/> (its <see cref="BranchCondition.Expression"/> is
    /// the governing expression, e.g. <c>"status"</c> for <c>switch (status)</c> — not necessarily
    /// boolean, the same non-boolean reuse Phase 8-2's <c>LoopStart</c> already established). Every
    /// section (including <c>default</c>) becomes one <see cref="ControlFlowNodeKind.CaseBranch"/>
    /// — see that kind's own doc comment for why it exists rather than reusing
    /// <c>TrueBranch</c>/<c>FalseBranch</c>. Multiple labels sharing one section (Phase 8-9 "do not
    /// fabricate separate execution bodies") become a single <c>CaseBranch</c> whose own condition
    /// combines every label's real source text, comma-separated — never two invented bodies for one
    /// real section. A missing <c>default</c> is never fabricated: the <see cref="ControlFlowNode"/>
    /// for it simply does not exist, and the implicit "no case matched" fall-through path a
    /// non-exhaustive switch statement genuinely has is not modeled either, since it corresponds to
    /// no real syntax span this extractor could cite as evidence.
    /// </summary>
    private static void ExtractSwitchStatement(SwitchStatementSyntax switchStatement, Func<string> nextId, List<ControlFlowNode> nodes, List<ControlFlowEdge> edges)
    {
        var switchEvidence = CSharpSemanticWalker.BuildEvidence(switchStatement);
        var decisionId = nextId();
        var governingCondition = new BranchCondition(switchStatement.Expression.ToString(), CSharpSemanticWalker.BuildEvidence(switchStatement.Expression));
        nodes.Add(new ControlFlowNode(decisionId, ControlFlowNodeKind.Decision, switchEvidence, governingCondition));

        var convergingBranchIds = new List<string>();

        foreach (var section in switchStatement.Sections)
        {
            var sectionEvidence = CSharpSemanticWalker.BuildEvidence(section);
            var labelText = string.Join(", ", section.Labels.Select(ExtractSwitchLabelText));
            var branchId = nextId();

            nodes.Add(new ControlFlowNode(branchId, ControlFlowNodeKind.CaseBranch, sectionEvidence, new BranchCondition(labelText, sectionEvidence)));
            edges.Add(new ControlFlowEdge(decisionId, branchId, ControlFlowEdgeKind.Branch, sectionEvidence));

            if (!EndsInTerminalStatement(section.Statements))
            {
                convergingBranchIds.Add(branchId);
            }
        }

        if (convergingBranchIds.Count == 0)
        {
            // No section falls through (every one ends in return/throw, or there were no sections
            // at all) — no real convergence point exists, matching if/else's own "both branches
            // terminate -> no merge" rule extended to N-ary switch.
            return;
        }

        var mergeId = nextId();
        nodes.Add(new ControlFlowNode(mergeId, ControlFlowNodeKind.Merge, switchEvidence, null));
        foreach (var branchId in convergingBranchIds)
        {
            edges.Add(new ControlFlowEdge(branchId, mergeId, ControlFlowEdgeKind.Merge, switchEvidence));
        }
    }

    /// <summary>
    /// <c>switch</c> expression (Phase 8-9) — e.g. <c>value switch { 1 =&gt; ..., _ =&gt; ... }</c>.
    /// Structurally simpler than a switch statement: every arm is a single expression, never a
    /// statement block, so there is no "ends in return/throw" question to ask (an arm ending in a
    /// <c>throw</c> *expression*, e.g. <c>_ =&gt; throw new Exception()</c>, is not recognized as
    /// terminal — the same documented <c>throw</c>-expression limitation Phase 8-2 already
    /// established for other constructs). No <see cref="ControlFlowNodeKind.Merge"/> is created:
    /// unlike a switch *statement* (a standalone statement with real code that can follow it), a
    /// switch *expression* is embedded inside a larger expression/statement this extractor does not
    /// model the continuation of — exactly like nothing is modeled after an if/else <c>Merge</c> or
    /// a loop's <c>LoopExit</c>, this extractor never claims to know what encloses a construct.
    /// The discard arm <c>_</c> needs no special handling: <c>DiscardPatternSyntax.ToString()</c>
    /// already renders as the real source text <c>"_"</c>.
    /// </summary>
    private static void ExtractSwitchExpression(SwitchExpressionSyntax switchExpression, Func<string> nextId, List<ControlFlowNode> nodes, List<ControlFlowEdge> edges)
    {
        var switchEvidence = CSharpSemanticWalker.BuildEvidence(switchExpression);
        var decisionId = nextId();
        var governingCondition = new BranchCondition(switchExpression.GoverningExpression.ToString(), CSharpSemanticWalker.BuildEvidence(switchExpression.GoverningExpression));
        nodes.Add(new ControlFlowNode(decisionId, ControlFlowNodeKind.Decision, switchEvidence, governingCondition));

        foreach (var arm in switchExpression.Arms)
        {
            var armEvidence = CSharpSemanticWalker.BuildEvidence(arm);
            var armText = arm.WhenClause is { } whenClause
                ? $"{arm.Pattern} when ({whenClause.Condition})"
                : arm.Pattern.ToString();
            var branchId = nextId();

            nodes.Add(new ControlFlowNode(branchId, ControlFlowNodeKind.CaseBranch, armEvidence, new BranchCondition(armText, armEvidence)));
            edges.Add(new ControlFlowEdge(decisionId, branchId, ControlFlowEdgeKind.Branch, armEvidence));
        }
    }

    /// <summary>
    /// The exact source text of one switch-statement case label (Phase 8-9) — never a semantic
    /// interpretation of it. A guard (<c>when</c> clause, only possible on a pattern label) is
    /// combined verbatim, matching the exact style Phase 8-7's catch-filter evidence already uses.
    /// Every pattern form Roslyn's parser accepts (constant, type, relational, property/recursive,
    /// <c>or</c>/<c>and</c>/<c>not</c> combinators, <c>null</c>, ...) is captured for free by
    /// <see cref="SyntaxNode.ToString"/> — this extractor never attempts to interpret what a pattern
    /// *means* (e.g. whether two patterns overlap, or whether a set of patterns is exhaustive); it
    /// only ever preserves what the source literally says (Phase 8-9 "do not implement a full C#
    /// pattern-flow analyzer").
    /// </summary>
    private static string ExtractSwitchLabelText(SwitchLabelSyntax label) => label switch
    {
        CaseSwitchLabelSyntax caseLabel => caseLabel.Value.ToString(),
        CasePatternSwitchLabelSyntax patternLabel => patternLabel.WhenClause is { } whenClause
            ? $"{patternLabel.Pattern} when ({whenClause.Condition})"
            : patternLabel.Pattern.ToString(),
        DefaultSwitchLabelSyntax => "default",
        _ => label.ToString(),
    };

    /// <summary>
    /// True when a branch/loop-body's own last top-level statement is a <c>return</c> or (since
    /// Phase 8-2) a <c>throw</c> — the minimal, syntax-only check needed to avoid asserting a false
    /// merge/back-edge/fall-through. Only ever inspects the *direct* last statement of a block (or
    /// the single statement itself for a brace-less branch) — no recursive reasoning through nested
    /// branches is attempted, matching this extractor's "smallest useful" scope. A <c>throw</c>
    /// *expression* (e.g. <c>x ?? throw new Exception()</c>, distinct from a <c>throw</c>
    /// *statement*) is not recognized here — that remains a known, narrower limitation than the
    /// statement form this phase adds.
    /// </summary>
    private static bool EndsInTerminalStatement(StatementSyntax branch)
    {
        var lastStatement = branch is BlockSyntax block ? block.Statements.LastOrDefault() : branch;
        return lastStatement is ReturnStatementSyntax or ThrowStatementSyntax;
    }

    /// <summary>
    /// Overload for a <c>switch</c> section (Phase 8-9): its statements are a flat
    /// <see cref="SyntaxList{TNode}"/> directly on the section, never wrapped in a
    /// <see cref="BlockSyntax"/> the way an if-branch/loop-body is — <c>case 1: DoA(); break;</c>
    /// has two direct statements, not one block. A section ending in <c>break</c> is correctly
    /// treated as non-terminal here (the same as every other statement kind this check does not
    /// recognize) — which is exactly right, since <c>break</c> genuinely does fall through to
    /// whatever follows the switch. A section ending in <c>continue</c>/<c>goto case</c>/
    /// <c>goto default</c> is also (incorrectly, but narrowly and per the phase's own "do not
    /// implement break/continue generally" instruction) treated as falling through — a documented
    /// limitation, not a silent fabrication.
    /// </summary>
    private static bool EndsInTerminalStatement(SyntaxList<StatementSyntax> statements)
    {
        var lastStatement = statements.LastOrDefault();
        return lastStatement is ReturnStatementSyntax or ThrowStatementSyntax;
    }
}
