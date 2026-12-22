using System.Text.Json;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using AIO.Sdk.Execution;
using AioMcp.Plugins.CodeIntelligence.CSharp.Capabilities;
using Xunit;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Tests
{
    /// <summary>Verifies C# project metadata inspection and structured build diagnostics.</summary>
    public sealed class CSharpToolingTests
    {
        /// <summary>Verifies project inspection reports frameworks, packages, references, test projects and editorconfig.</summary>
        [Fact]
        public async Task Project_inspect_reports_csharp_project_metadata_and_test_projects()
        {
            using var fixture = new ToolingFixture();
            fixture.Write("Directory.Build.props", "<Project><PropertyGroup><Nullable>enable</Nullable></PropertyGroup></Project>");
            fixture.Write(".editorconfig", "root = true\n[*.cs]\ndotnet_diagnostic.CA1822.severity = warning\ncsharp_style_namespace_declarations = file_scoped:warning\n");
            fixture.Write("src/App/App.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <LangVersion>latest</LangVersion>
                    <Nullable>enable</Nullable>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="Microsoft.Extensions.Logging" Version="10.0.0" />
                    <ProjectReference Include="..\Core\Core.csproj" />
                  </ItemGroup>
                </Project>
                """);
            fixture.Write("src/Core/Core.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                  </PropertyGroup>
                </Project>
                """);
            fixture.Write("tests/App.Tests/App.Tests.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <IsTestProject>true</IsTestProject>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="xunit" Version="2.9.3" />
                    <ProjectReference Include="..\..\src\App\App.csproj" />
                  </ItemGroup>
                </Project>
                """);
            var capability = new CSharpProjectInspectCapability();
            var result = await fixture.InvokeAsync(capability, "{}");

            Assert.True(result.Success, result.Error);
            Assert.Equal(3, result.Output!["projectCount"]!.GetValue<int>());
            Assert.Equal(1, result.Output["testProjectCount"]!.GetValue<int>());
            Assert.Contains("tests/App.Tests/App.Tests.csproj", result.Output["testProjects"]!.AsArray().Select(node => node!.GetValue<string>()));
            var app = result.Output["projects"]!.AsArray()
                .Select(node => node!.AsObject())
                .First(project => project["path"]!.GetValue<string>() == "src/App/App.csproj");
            Assert.Equal("net10.0", app["targetFramework"]!.GetValue<string>());
            Assert.Equal("latest", app["languageVersion"]!.GetValue<string>());
            Assert.Equal("enable", app["nullable"]!.GetValue<string>());
            Assert.False(app["isTestProject"]!.GetValue<bool>());
            var package = app["packages"]!.AsArray().Single()!.AsObject();
            Assert.Equal("Microsoft.Extensions.Logging", package["id"]!.GetValue<string>());
            Assert.Equal("10.0.0", package["version"]!.GetValue<string>());
            var projectReference = app["projectReferences"]!.AsArray().Single()!.AsObject();
            Assert.Equal("src/Core/Core.csproj", projectReference["path"]!.GetValue<string>());
            Assert.True(projectReference["exists"]!.GetValue<bool>());

            var analysis = result.Output["analysis"]!.AsObject();
            Assert.Equal("Directory.Build.props", analysis["directoryBuildProps"]!.GetValue<string>());
            var editorConfig = analysis["editorConfig"]!.AsObject();
            Assert.Contains("dotnet_diagnostic.CA1822.severity=warning", editorConfig["diagnosticRules"]!.AsArray().Select(node => node!.GetValue<string>()));
        }

        /// <summary>Verifies dotnet build diagnostics are returned as structured compiler objects.</summary>
        [Fact]
        public async Task Diagnostics_returns_structured_compiler_warnings()
        {
            using var fixture = new ToolingFixture();
            fixture.Write("DiagDemo.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <Nullable>enable</Nullable>
                    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
                  </PropertyGroup>
                </Project>
                """);
            fixture.Write("Demo.cs", """
                namespace DiagDemo;

                public class Demo
                {
                    public void Run()
                    {
                        int unused = 1;
                    }
                }
                """);
            var capability = new CSharpDiagnosticsCapability();
            var result = await fixture.InvokeAsync(capability, """{"path":"DiagDemo.csproj","severity":"warning","no_restore":false}""");

            Assert.True(result.Success, result.Error);
            var diagnostics = result.Output!["diagnostics"]!.AsArray();
            var unused = diagnostics.Select(node => node!.AsObject())
                .FirstOrDefault(item => item["id"]!.GetValue<string>() == "CS0219");
            Assert.NotNull(unused);
            Assert.Equal("warning", unused!["severity"]!.GetValue<string>());
            Assert.Equal("compiler", unused["origin"]!.GetValue<string>());
            Assert.Equal("Demo.cs", unused["file"]!.GetValue<string>());
            Assert.True(unused["line"]!.GetValue<int>() >= 1);
            Assert.False(string.IsNullOrWhiteSpace(unused["message"]!.GetValue<string>()));
        }

        private sealed class ToolingFixture : IDisposable
        {
            private readonly string _root;

            public ToolingFixture()
            {
                _root = Path.Combine(Path.GetTempPath(), "aio-csharp-tooling-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(_root);
            }

            public void Write(string relativePath, string content)
            {
                var full = Path.Combine(_root, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, content);
            }

            public async Task<CapabilityResult> InvokeAsync(ICapability capability, string json)
            {
                using var document = JsonDocument.Parse(json);
                var invocation = new CapabilityInvocation
                {
                    ExecutionId = "exec_tooling",
                    CapabilityId = capability.Describe().Id,
                    Arguments = document.RootElement.Clone(),
                    Services = new TestPluginContext(_root),
                    Execution = null!
                };
                return await capability.ExecuteAsync(invocation, CancellationToken.None);
            }

            public void Dispose()
            {
                try
                {
                    Directory.Delete(_root, recursive: true);
                }
                catch (IOException)
                {
                }
            }
        }

        private sealed class TestPluginContext : IPluginContext
        {
            public TestPluginContext(string root) => Project = new TestProject(root);
            public string PluginId => "aio.code-intelligence.csharp";
            public IPluginStorage Storage => null!;
            public IPluginLogger Logger => null!;
            public IProjectContext Project { get; }
            public JsonElement Configuration => default;
            public AIO.Sdk.Eventing.IEventBus Events => null!;
            public bool HasPermission(AioPermission permission) => true;
        }

        private sealed class TestProject : IProjectContext
        {
            public TestProject(string root)
            {
                RootPath = Path.GetFullPath(root);
                Name = "csharp-tooling";
            }

            public string RootPath { get; }
            public string Name { get; }
            public string? ConfigPath => null;

            public string ResolvePath(string path) => Path.GetFullPath(Path.Combine(RootPath, path));

            public bool IsPathWithinProject(string path) =>
                Path.GetFullPath(path).StartsWith(RootPath, StringComparison.Ordinal);
        }
    }
}
