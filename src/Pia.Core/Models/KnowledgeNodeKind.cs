namespace Pia.Core.Models;

/// <summary>
/// Vocabulary of node kinds the Knowledge Graph can represent (Phase 5 §2). Not every kind is
/// necessarily populated by every build — e.g. <see cref="ApiEndpoint"/> and
/// <see cref="ExternalSystem"/> have no producing analyzer yet, so no instances of them exist
/// until a later phase adds one. Business-level kinds (BusinessProcess, BusinessRule, UseCase,
/// Actor) are deliberately absent — those belong to the AI reasoning phase, not this fact graph.
/// <see cref="Module"/> (populated since Phase 8-3) represents one discovered <c>.csproj</c>
/// project within the analyzed scope — distinct from the single synthetic <see cref="Project"/>
/// root node, which represents the whole analyzed scope (a solution, a single project, or just a
/// directory) regardless of how many <see cref="Module"/>s it contains, including zero.
/// </summary>
public enum KnowledgeNodeKind
{
    Project,
    Module,
    SourceFile,
    Namespace,
    Class,
    Interface,
    Struct,
    Enum,
    Method,
    Constructor,
    Property,
    Field,
    Parameter,

    Database,
    Schema,
    Table,
    Column,
    View,
    StoredProcedure,
    Function,
    Trigger,

    SqlStatement,
    ApiEndpoint,
    ExternalSystem,
}
