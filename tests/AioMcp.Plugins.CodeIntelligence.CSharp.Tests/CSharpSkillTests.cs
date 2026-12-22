using AIO.Sdk;
using AioMcp.Plugins.CodeIntelligence.CSharp.Capabilities;
using Xunit;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Tests
{
    /// <summary>Verifies the C# engineering skills are registered, metadata-rich and individually loadable.</summary>
    public sealed class CSharpSkillTests
    {
        private static readonly string[] ExpectedSkillIds =
        [
            "csharp-engineering", "csharp-solid", "csharp-dry", "csharp-kiss", "csharp-yagni",
            "csharp-architecture", "csharp-project-structure", "csharp-api-design",
            "csharp-language-and-types", "csharp-linq-and-collections", "csharp-errors-and-resources",
            "csharp-async", "csharp-concurrency", "csharp-dependency-injection", "csharp-unit-testing",
            "csharp-performance", "csharp-memory-management", "csharp-static-analysis",
            "csharp-code-quality", "csharp-security", "csharp-build-and-ci", "csharp-technical-debt"
        ];

        /// <summary>Verifies the plugin registers every skill and both language-specific capabilities.</summary>
        [Fact]
        public void Plugin_configure_registers_csharp_skills_category_and_capabilities()
        {
            var builder = new PluginBuilder();
            new CSharpPlugin().Configure(builder);

            Assert.Equal(ExpectedSkillIds.Length, builder.Skills.Count);
            var ids = builder.Skills.Select(item => item.Descriptor.Id).OrderBy(id => id).ToList();
            Assert.Equal(ExpectedSkillIds.OrderBy(id => id).ToList(), ids);

            var category = Assert.Single(builder.Categories).Descriptor;
            Assert.Equal("software.csharp-engineering", category.Id);
            Assert.Contains("csharp", category.Tags);
            foreach (var id in ExpectedSkillIds)
            {
                Assert.Contains(id, category.Skills);
            }

            var capabilityIds = builder.Capabilities.Select(item => item.Descriptor.Id).ToList();
            Assert.Contains(CSharpProjectInspectCapability.CapabilityId, capabilityIds);
            Assert.Contains(CSharpDiagnosticsCapability.CapabilityId, capabilityIds);
        }

        /// <summary>Verifies each skill has practical content, discovery metadata and C# task triggers.</summary>
        [Fact]
        public void Every_skill_has_practical_guidance_and_discovery_metadata()
        {
            var builder = new PluginBuilder();
            new CSharpPlugin().Configure(builder);

            foreach (var registration in builder.Skills)
            {
                var skill = registration.Descriptor;
                Assert.False(string.IsNullOrWhiteSpace(skill.Name), skill.Id);
                Assert.True(skill.Description.Length > 60, $"{skill.Id} description is too short.");
                Assert.True(skill.Instructions.Length > 1000, $"{skill.Id} instructions are too short.");
                Assert.Contains("## ", skill.Instructions);
                Assert.Contains("Validat", skill.Instructions, StringComparison.OrdinalIgnoreCase);
                Assert.NotEmpty(skill.Categories);
                Assert.Contains("csharp", skill.Categories);
                Assert.Contains(".cs", skill.FileTypes);
                Assert.NotEmpty(skill.Examples);
                Assert.NotEmpty(skill.WorkflowGuidance);
            }
        }
    }
}
