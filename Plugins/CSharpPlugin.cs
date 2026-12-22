using System.Linq;
using AIO.Sdk;
using AIO.Sdk.Categories;
using AioMcp.Plugins.CodeIntelligence.CSharp.Capabilities;
using AioMcp.Plugins.CodeIntelligence.CSharp.Skills;

namespace AioMcp.Plugins.CodeIntelligence.CSharp
{
    /// <summary>
    /// AIO MCP plugin entry point for the C# language module. Registers the C# engineering skills,
    /// C# project/diagnostic capabilities and leaves syntax/grammar/file contributors for Code
    /// Intelligence to discover from this assembly.
    /// </summary>
    public sealed class CSharpPlugin : IAioPlugin
    {
        /// <summary>
        /// Registers the C# engineering category, skills and language-specific capabilities.
        /// </summary>
        /// <param name="builder">The host plugin builder.</param>
        public void Configure(IPluginBuilder builder)
        {
            var skills = CSharpSkillCatalog.DescribeAll();
            builder
                .AddCategory(new TaskCategoryDescriptor
                {
                    Id = "software.csharp-engineering",
                    Name = "C# Engineering",
                    Description =
                        "Professional C# engineering guidance and language tooling: design principles, architecture, testing, diagnostics, performance, security and build practices.",
                    Tags =
                    [
                        "csharp", "dotnet", "engineering", "solid", "dry", "kiss", "yagni",
                        "architecture", "testing", "performance", "static-analysis", "security", "refactoring"
                    ],
                    Capabilities =
                    [
                        "codeintelligence.file.tokens",
                        "codeintelligence.symbol.search",
                        "codeintelligence.symbol.read",
                        "codeintelligence.symbol.context",
                        "codeintelligence.code.edit",
                        CSharpProjectInspectCapability.CapabilityId,
                        CSharpDiagnosticsCapability.CapabilityId
                    ],
                    Skills = skills.Select(skill => skill.Id).ToList(),
                    Examples =
                    [
                        "Refactor a C# class with multiple responsibilities",
                        "Review compiler and analyzer warnings in a C# project",
                        "Investigate a slow C# method and measure allocations",
                        "Plan unit and integration tests for a C# service",
                        "Prepare a C# release quality gate"
                    ]
                })
                .AddCapability<CSharpProjectInspectCapability>()
                .AddCapability<CSharpDiagnosticsCapability>();

            foreach (var skill in skills)
            {
                builder.AddSkill(skill);
            }
        }
    }
}
