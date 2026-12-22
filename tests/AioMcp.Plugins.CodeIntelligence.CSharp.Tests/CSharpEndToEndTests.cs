using System.Diagnostics;
using System.Text.Json;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using AIO.Sdk.Execution;
using AioMcp.Plugins.CodeIntelligence.Capabilities;
using Xunit;
using Xunit.Abstractions;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Tests
{
    /// <summary>
    /// End-to-end integration test that creates a multi-file C# application, exercises symbol search,
    /// full symbol reads, precision renames and edits through the Code Intelligence capabilities, and
    /// then compiles and runs the edited C# project to prove the result is valid executable C#.
    /// </summary>
    public sealed class CSharpEndToEndTests
    {
        private readonly ITestOutputHelper _output;

        public CSharpEndToEndTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private const string CalculatorSource = """
            using System;
            using System.Collections.Generic;

            namespace ComplexSample.Core;

            /// <summary>
            /// Precision calculator used for integration testing.
            /// </summary>
            public class Calculator
            {
                private int _seed;

                public Calculator(int seed)
                {
                    _seed = seed;
                }

                /// <summary>
                /// Computes the result of adding two values and a scale.
                /// </summary>
                public int Compute(int left, int right, int scale = 1)
                {
                    return (left + right) * scale + _seed;
                }

                public int Square(int value) => value * value;

                public int Seed { get; }
            }

            public interface IFormatter
            {
                string Format(int value);
            }

            public record Operation(string Name, int Value);

            public enum Mode
            {
                Fast,
                Precise
            }

            public readonly struct Pair
            {
                public int Left { get; }
                public int Right { get; }
            }
            """;

        private const string ProgramSource = """
            using ComplexSample.Core;

            namespace ComplexSample.App;

            public static class Program
            {
                public static int Main()
                {
                    var calculator = new Calculator(7);
                    var value = calculator.Compute(2, 3, 4);
                    var squared = calculator.Square(value);
                    System.Console.WriteLine($"Result={squared}");
                    return squared;
                }
            }
            """;

        private const string ProjectFile = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
            </Project>
            """;

        /// <summary>
        /// Runs the complete complex-script scenario and verifies the edited project executes with
        /// the expected output. Logs each step to the test output.
        /// </summary>
        [Fact]
        public async Task Complex_csharp_project_can_be_search_read_edited_and_executed()
        {
            using var fixture = new ComplexFixture();
            var search = new SearchSymbolsCapability();
            var read = new ReadSymbolCapability();
            var edit = new EditCodeCapability();

            _output.WriteLine("Fixture project: " + fixture.RootPath);
            _output.WriteLine("--- initial Program.cs ---");
            _output.WriteLine(fixture.Read("Program.cs"));

            // 1. Search symbols with filters/wildcards and inspect the result.
            var classes = await fixture.InvokeAsync(search, """{"kind":"class"}""");
            Assert.True(classes.Success, classes.Error);
            var classNames = classes.Output!["symbols"]!.AsArray()
                .Select(node => node!["qualifiedName"]!.GetValue<string>())
                .ToList();
            _output.WriteLine("Classes found: " + string.Join(", ", classNames));
            Assert.Contains("ComplexSample.Core.Calculator", classNames);
            Assert.Contains("ComplexSample.App.Program", classNames);

            var declarations = await fixture.InvokeAsync(search, """{"kind":["interface","record","enum","struct","property","field"]}""");
            Assert.True(declarations.Success, declarations.Error);
            var declarationNames = declarations.Output!["symbols"]!.AsArray()
                .Select(node => node!["qualifiedName"]!.GetValue<string>())
                .ToList();
            _output.WriteLine("Other declarations: " + string.Join(", ", declarationNames));
            Assert.Contains("ComplexSample.Core.IFormatter", declarationNames);
            Assert.Contains("ComplexSample.Core.Operation", declarationNames);
            Assert.Contains("ComplexSample.Core.Mode", declarationNames);
            Assert.Contains("ComplexSample.Core.Pair", declarationNames);
            Assert.Contains("ComplexSample.Core.Calculator.Seed", declarationNames);

            // 2. Read a method and verify its preceding XML documentation comment is included.
            var readCompute = await fixture.InvokeAsync(
                read,
                """{"path":"Calculator.cs","name":"ComplexSample.Core.Calculator.Compute"}""");
            Assert.True(readCompute.Success, readCompute.Error);
            var readText = readCompute.Output!["text"]!.GetValue<string>();
            _output.WriteLine("--- read Compute (with comment context) ---");
            _output.WriteLine(readText);
            Assert.True(readCompute.Output["hasComment"]!.GetValue<bool>());
            Assert.Contains("/// <summary>", readText);
            Assert.Contains("public int Compute(int left, int right, int scale = 1)", readText);

            // 3. Precision rename method with dependency lookup across files.
            var renameMethod = await fixture.InvokeAsync(
                edit,
                """{"operation":"rename_symbol","path":"Calculator.cs","name":"Compute","new_name":"ComputePrecision"}""");
            Assert.True(renameMethod.Success, renameMethod.Error);
            _output.WriteLine($"Rename Compute -> ComputePrecision: occurrences={renameMethod.Output!["occurrences"]}, files={renameMethod.Output["filesChanged"]!.ToJsonString()}");
            Assert.Equal(2, renameMethod.Output["occurrences"]!.GetValue<int>());
            Assert.Contains("public int ComputePrecision(int left, int right, int scale = 1)", fixture.Read("Calculator.cs"));
            Assert.Contains("calculator.ComputePrecision(2, 3, 4)", fixture.Read("Program.cs"));

            // 4. Precision rename class across declaration, constructor, and usage.
            var renameClass = await fixture.InvokeAsync(
                edit,
                """{"operation":"rename_symbol","path":"Calculator.cs","name":"Calculator","new_name":"PrecisionCalculator"}""");
            Assert.True(renameClass.Success, renameClass.Error);
            _output.WriteLine($"Rename Calculator -> PrecisionCalculator: occurrences={renameClass.Output!["occurrences"]}, files={renameClass.Output["filesChanged"]!.ToJsonString()}");
            Assert.Equal(3, renameClass.Output["occurrences"]!.GetValue<int>());
            Assert.Contains("public class PrecisionCalculator", fixture.Read("Calculator.cs"));
            Assert.Contains("public PrecisionCalculator(int seed)", fixture.Read("Calculator.cs"));
            Assert.Contains("new PrecisionCalculator(7)", fixture.Read("Program.cs"));

            // 5. Add a method to the renamed class.
            var addMethod = await fixture.InvokeAsync(
                edit,
                """
                {
                  "operation": "add_method",
                  "path": "Calculator.cs",
                  "class_name": "PrecisionCalculator",
                  "source": "public int Subtract(int left, int right) { return left - right; }"
                }
                """);
            Assert.True(addMethod.Success, addMethod.Error);
            _output.WriteLine($"Added Subtract method at offset {addMethod.Output!["insertedAt"]}");

            // 6. Parameter operations: get, add, rename, edit, delete.
            var parameters = await fixture.InvokeAsync(
                edit,
                """{"operation":"get_parameters","path":"Calculator.cs","name":"ComputePrecision"}""");
            Assert.True(parameters.Success, parameters.Error);
            _output.WriteLine("Parameters before edits: " + parameters.Output!["parameters"]!.ToJsonString());

            var addParameter = await fixture.InvokeAsync(
                edit,
                """{"operation":"add_parameter","path":"Calculator.cs","name":"ComputePrecision","parameter":"int bonus = 0"}""");
            Assert.True(addParameter.Success, addParameter.Error);
            Assert.Contains("public int ComputePrecision(int left, int right, int scale = 1, int bonus = 0)", fixture.Read("Calculator.cs"));

            var renameParameter = await fixture.InvokeAsync(
                edit,
                """{"operation":"rename_parameter","path":"Calculator.cs","name":"ComputePrecision","parameter":"left","new_name":"lhs"}""");
            Assert.True(renameParameter.Success, renameParameter.Error);
            var afterRenameParameter = fixture.Read("Calculator.cs");
            Assert.Contains("public int ComputePrecision(int lhs, int right, int scale = 1, int bonus = 0)", afterRenameParameter);
            Assert.Contains("return (lhs + right) * scale + _seed;", afterRenameParameter);

            var editParameter = await fixture.InvokeAsync(
                edit,
                """{"operation":"edit_parameter","path":"Calculator.cs","name":"ComputePrecision","parameter":"scale","replacement":"int factor = 2"}""");
            Assert.True(editParameter.Success, editParameter.Error);
            Assert.Contains("int factor = 2", fixture.Read("Calculator.cs"));

            var deleteParameter = await fixture.InvokeAsync(
                edit,
                """{"operation":"delete_parameter","path":"Calculator.cs","name":"ComputePrecision","parameter":"right"}""");
            Assert.True(deleteParameter.Success, deleteParameter.Error);
            _output.WriteLine("Calculator.cs after parameter edits:");
            _output.WriteLine(fixture.Read("Calculator.cs"));
            Assert.Contains("public int ComputePrecision(int lhs, int factor = 2, int bonus = 0)", fixture.Read("Calculator.cs"));

            // 7. Replace the full method block including its preceding documentation comment.
            var replaceMethod = await fixture.InvokeAsync(
                edit,
                """
                {
                  "operation": "replace_function",
                  "path": "Calculator.cs",
                  "name": "ComputePrecision",
                  "include_comment": true,
                  "source": "/// <summary>\n/// Computes the precision result.\n/// </summary>\npublic int ComputePrecision(int lhs, int factor = 2, int bonus = 0)\n{\n    return (lhs + 10) * factor + _seed + bonus;\n}"
                }
                """);
            Assert.True(replaceMethod.Success, replaceMethod.Error);
            Assert.Contains("return (lhs + 10) * factor + _seed + bonus;", fixture.Read("Calculator.cs"));
            _output.WriteLine("Calculator.cs after replacing ComputePrecision:");
            _output.WriteLine(fixture.Read("Calculator.cs"));

            // 8. Replace Main so the edited project calls the new method and produces a known result.
            var replaceMain = await fixture.InvokeAsync(
                edit,
                """
                {
                  "operation": "replace_function",
                  "path": "Program.cs",
                  "name": "ComplexSample.App.Program.Main",
                  "source": "public static int Main()\n{\n    var calculator = new PrecisionCalculator(7);\n    var value = calculator.ComputePrecision(2, 3, 4);\n    var difference = calculator.Subtract(value, 5);\n    var squared = difference * difference;\n    System.Console.WriteLine($\"Result={squared}\");\n    return squared == 1764 ? 0 : 1;\n}"
                }
                """);
            Assert.True(replaceMain.Success, replaceMain.Error);

            // 9. Verify read-back still includes comment context after replacing the method.
            var readReplaced = await fixture.InvokeAsync(
                read,
                """{"path":"Calculator.cs","name":"PrecisionCalculator.ComputePrecision"}""");
            Assert.True(readReplaced.Success, readReplaced.Error);
            Assert.Contains("/// Computes the precision result.", readReplaced.Output!["text"]!.GetValue<string>());

            _output.WriteLine("--- edited Program.cs ---");
            _output.WriteLine(fixture.Read("Program.cs"));
            _output.WriteLine("--- edited Calculator.cs ---");
            _output.WriteLine(fixture.Read("Calculator.cs"));

            // 10. Compile and run the edited temporary C# project.
            var run = await fixture.RunProjectAsync();
            _output.WriteLine("--- dotnet run stdout ---");
            _output.WriteLine(run.StandardOutput);
            if (!string.IsNullOrWhiteSpace(run.StandardError))
            {
                _output.WriteLine("--- dotnet run stderr ---");
                _output.WriteLine(run.StandardError);
            }

            Assert.Equal(0, run.ExitCode);
            Assert.Contains("Result=1764", run.StandardOutput);
        }

        private sealed class ComplexFixture : IDisposable
        {
            public ComplexFixture()
            {
                _ = typeof(CSharpSyntaxContributor).Assembly;
                RootPath = Path.Combine(Path.GetTempPath(), "aio-csharp-e2e-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(RootPath);
                Write("ComplexApp.csproj", ProjectFile);
                Write("Calculator.cs", CalculatorSource);
                Write("Program.cs", ProgramSource);
            }

            public string RootPath { get; }

            public string Read(string relativePath) => File.ReadAllText(Path.Combine(RootPath, relativePath));

            public void Write(string relativePath, string content) =>
                File.WriteAllText(Path.Combine(RootPath, relativePath), content);

            public async Task<CapabilityResult> InvokeAsync(ICapability capability, string json)
            {
                using var document = JsonDocument.Parse(json);
                var invocation = new CapabilityInvocation
                {
                    ExecutionId = "exec_e2e",
                    CapabilityId = capability.Describe().Id,
                    Arguments = document.RootElement.Clone(),
                    Services = new TestPluginContext(RootPath),
                    Execution = null!
                };
                return await capability.ExecuteAsync(invocation, CancellationToken.None);
            }

            public async Task<ProcessResult> RunProjectAsync()
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    WorkingDirectory = RootPath,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                };
                startInfo.ArgumentList.Add("run");
                startInfo.ArgumentList.Add("--project");
                startInfo.ArgumentList.Add(Path.Combine(RootPath, "ComplexApp.csproj"));
                startInfo.ArgumentList.Add("--nologo");
                startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
                startInfo.Environment["DOTNET_NOLOGO"] = "1";

                using var process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException("Failed to start dotnet run.");
                var stdoutTask = process.StandardOutput.ReadToEndAsync();
                var stderrTask = process.StandardError.ReadToEndAsync();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    process.Kill(entireProcessTree: true);
                    throw new TimeoutException("The edited C# project did not finish executing within 90 seconds.");
                }

                return new ProcessResult(process.ExitCode, await stdoutTask, await stderrTask);
            }

            public void Dispose()
            {
                try
                {
                    Directory.Delete(RootPath, recursive: true);
                }
                catch (IOException)
                {
                }
            }
        }

        private sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

        private sealed class TestPluginContext : IPluginContext
        {
            public TestPluginContext(string root)
            {
                Project = new TestProject(root);
            }

            public string PluginId => "aio.code-intelligence";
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
                Name = "csharp-e2e";
            }

            public string RootPath { get; }
            public string Name { get; }
            public string? ConfigPath => null;

            public string ResolvePath(string path)
            {
                var full = Path.GetFullPath(Path.Combine(RootPath, path));
                if (!full.StartsWith(RootPath, StringComparison.Ordinal))
                {
                    throw new UnauthorizedAccessException($"Path '{path}' resolves outside the project root.");
                }

                return full;
            }

            public bool IsPathWithinProject(string path) =>
                Path.GetFullPath(path).StartsWith(RootPath, StringComparison.Ordinal);
        }
    }
}
