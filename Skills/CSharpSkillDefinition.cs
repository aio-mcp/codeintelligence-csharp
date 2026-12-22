using System.Collections.Generic;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Skills
{
    /// <summary>Static metadata and embedded-content location for one C# engineering skill.</summary>
    internal sealed record CSharpSkillDefinition(
        string Id,
        string Name,
        string Description,
        IReadOnlyList<string> Categories,
        IReadOnlyList<string> Examples,
        IReadOnlyList<string> WorkflowGuidance,
        IReadOnlyList<string> Prerequisites,
        IReadOnlyList<string> RequiredCapabilities,
        IReadOnlyList<string> RecommendedCapabilities,
        IReadOnlyList<string> Dependencies);
}
