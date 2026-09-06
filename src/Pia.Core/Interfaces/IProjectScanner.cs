using Pia.Core.Configuration;
using Pia.Core.Models;

namespace Pia.Core.Interfaces;

/// <summary>Builds a <see cref="ProjectOverview"/> by walking a project root (Skill.md §7).</summary>
public interface IProjectScanner
{
    ProjectOverview Scan(string projectRoot, ScanOptions options);
}
