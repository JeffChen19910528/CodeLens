using Pia.Core.Models;

namespace Pia.AI.SystemUnderstanding;

/// <summary>
/// A structural guess at a call-graph root (Phase 6-6-2 §10, §11) — deliberately neutral
/// terminology ("CandidateEntryPoint", never "Controller"/"API Endpoint"/"User Entry Point"),
/// since the Knowledge Graph carries no framework-role evidence to justify those labels.
/// <see cref="Confidence"/> is never <see cref="Confidence.High"/>: this is inherently an
/// inference from the *absence* of an incoming CALLS edge, not a positively confirmed fact.
/// </summary>
public sealed record CandidateEntryPoint(string NodeId, Confidence Confidence, string Reason);
