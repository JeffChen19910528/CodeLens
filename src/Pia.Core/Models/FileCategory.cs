namespace Pia.Core.Models;

/// <summary>File classification buckets from Skill.md §8.</summary>
public enum FileCategory
{
    SourceCode,
    Configuration,
    DatabaseScript,
    Test,
    Documentation,
    Resource,
    BuildScript,
    DeploymentScript,
    GeneratedCode,
    ThirdPartyLibrary,
    Unknown,
}
