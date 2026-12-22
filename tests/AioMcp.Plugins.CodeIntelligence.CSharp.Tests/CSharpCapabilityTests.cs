using System.Text.Json;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using AIO.Sdk.Execution;
using AioMcp.Plugins.CodeIntelligence.Capabilities;
using Xunit;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Tests
{
    /// <summary>
    /// Full end-to-end tests for C# syntax, grammar AST symbols, symbol reads and targeted edits through
    /// the code intelligence capabilities.
    /// </summary>
    public sealed class CSharpCapabilityTests
    {
        private const string CalculatorSource = """
            using System;

            namespace Sample.Models;

            /// <summary>
            /// Performs calculations.
            /// </summary>
            public class Calculator
            {
                private int _value;

                public Calculator(int initial)
                {
                    _value = initial;
                }

                /// <summary>
                /// Adds two numbers.
                /// </summary>
                public int Add(int left, int right)
                {
                    return left + right;
                }

                public int Multiply(int left, int right) => left * right;

                public int Value { get; set; }
            }
            """;

        private const string ProgramSource = """
            using Sample.Models;

            namespace Sample.App;

            public static class Program
            {
                public static int Run()
                {
                    var calculator = new Calculator(10);
                    return calculator.Add(1, 2);
                }
            }
            """;

        private const string TypesSource = """
            namespace Sample.Types;

            public interface IWorker
            {
                int Work(string input);
            }

            public readonly struct Point
            {
                public int X { get; }
            }

            public record Person(string Name, int Age);

            public enum Color
            {
                Red,
                Green
            }

            public delegate int Handler(int value);

            public class EventSource
            {
                public event Handler? Changed;
            }
            """;

        /// <summary>Verifies symbol search finds C# classes, methods, constructors, properties and parameters.</summary>
        [Fact]
        public async Task Symbol_search_finds_csharp_declarations_and_wildcards()
        {
            using var fixture = new CSharpFixture();
            var capability = new SearchSymbolsCapability();

            var classes = await fixture.InvokeAsync(capability, """{"kind":"class"}""");
            Assert.True(classes.Success, classes.Error);
            var names = classes.Output!["symbols"]!.AsArray().Select(node => node!["qualifiedName"]!.GetValue<string>()).ToList();
            Assert.Contains("Sample.Models.Calculator", names);
            Assert.Contains("Sample.App.Program", names);

            var methods = await fixture.InvokeAsync(capability, """{"query":"Add","kind":"method"}""");
            Assert.True(methods.Success, methods.Error);
            Assert.Equal(1, methods.Output!["total"]!.GetValue<int>());
            var add = methods.Output["symbols"]![0]!;
            Assert.Equal("Add", add["name"]!.GetValue<string>());
            Assert.Equal("Sample.Models.Calculator.Add", add["qualifiedName"]!.GetValue<string>());

            var wildcard = await fixture.InvokeAsync(capability, """{"query":"Multi*"}""");
            Assert.True(wildcard.Success, wildcard.Error);
            Assert.Equal("Multiply", wildcard.Output!["symbols"]![0]!["name"]!.GetValue<string>());

            var parameters = await fixture.InvokeAsync(capability, """{"kind":"parameter","path":"Models"}""");
            Assert.True(parameters.Success, parameters.Error);
            var parameterNames = parameters.Output!["symbols"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()).ToList();
            Assert.Contains("left", parameterNames);
            Assert.Contains("right", parameterNames);

            var properties = await fixture.InvokeAsync(capability, """{"kind":"property"}""");
            Assert.True(properties.Success, properties.Error);
            Assert.Contains("Value", properties.Output!["symbols"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        }

        /// <summary>Verifies reading a C# method returns its full body and preceding XML documentation comments.</summary>
        [Fact]
        public async Task Symbol_read_includes_csharp_xml_documentation_comment()
        {
            using var fixture = new CSharpFixture();
            var capability = new ReadSymbolCapability();

            var result = await fixture.InvokeAsync(
                capability,
                """{"path":"Models/Calculator.cs","name":"Sample.Models.Calculator.Add"}""");
            Assert.True(result.Success, result.Error);
            var output = result.Output!;
            Assert.Equal("method", output["kind"]!.GetValue<string>());
            Assert.True(output["hasComment"]!.GetValue<bool>());
            Assert.Contains("/// <summary>", output["comment"]!["text"]!.GetValue<string>());
            Assert.Contains("public int Add(int left, int right)", output["symbolText"]!.GetValue<string>());
            Assert.Contains("return left + right;", output["text"]!.GetValue<string>());
            Assert.StartsWith("/// <summary>", output["text"]!.GetValue<string>());

            var property = await fixture.InvokeAsync(
                capability,
                """{"path":"Models/Calculator.cs","name":"Value","kind":"property"}""");
            Assert.True(property.Success, property.Error);
            Assert.Contains("public int Value { get; set; }", property.Output!["text"]!.GetValue<string>());
        }

        /// <summary>Verifies targeted edits rename C# symbols with dependency lookup and edit method parameters.</summary>
        [Fact]
        public async Task Edits_support_rename_dependency_lookup_and_parameter_operations()
        {
            using var fixture = new CSharpFixture();
            var capability = new EditCodeCapability();

            var rename = await fixture.InvokeAsync(
                capability,
                """{"operation":"rename_symbol","path":"Models/Calculator.cs","name":"Add","new_name":"Sum"}""");
            Assert.True(rename.Success, rename.Error);
            Assert.Equal(2, rename.Output!["occurrences"]!.GetValue<int>());
            Assert.Contains("public int Sum(int left, int right)", fixture.Read("Models/Calculator.cs"));
            Assert.Contains("calculator.Sum(1, 2)", fixture.Read("Program.cs"));

            var parameters = await fixture.InvokeAsync(
                capability,
                """{"operation":"get_parameters","path":"Models/Calculator.cs","name":"Sum"}""");
            Assert.True(parameters.Success, parameters.Error);
            Assert.Equal(["left", "right"], parameters.Output!["parameters"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));

            var addParameter = await fixture.InvokeAsync(
                capability,
                """{"operation":"add_parameter","path":"Models/Calculator.cs","name":"Sum","parameter":"int scale"}""");
            Assert.True(addParameter.Success, addParameter.Error);
            Assert.Contains("public int Sum(int left, int right, int scale)", fixture.Read("Models/Calculator.cs"));

            var replaceBody = await fixture.InvokeAsync(
                capability,
                """
                {
                  "operation": "replace_body",
                  "path": "Models/Calculator.cs",
                  "name": "Multiply",
                  "source": "public int Multiply(int left, int right) { return left * right * 2; }"
                }
                """);
            Assert.True(replaceBody.Success, replaceBody.Error);
            Assert.Contains("return left * right * 2;", fixture.Read("Models/Calculator.cs"));

            var commentReplace = await fixture.InvokeAsync(
                capability,
                """
                {
                  "operation": "replace_function",
                  "path": "Models/Calculator.cs",
                  "name": "Sum",
                  "source": "public int Sum(int left, int right) { return left + right; }",
                  "include_comment": true
                }
                """);
            Assert.True(commentReplace.Success, commentReplace.Error);
            Assert.DoesNotContain("Adds two numbers", fixture.Read("Models/Calculator.cs"));
        }

        /// <summary>Verifies adding a method inserts it inside the C# class body.</summary>
        [Fact]
        public async Task Edit_add_method_inserts_into_csharp_class()
        {
            using var fixture = new CSharpFixture();
            var capability = new EditCodeCapability();

            var result = await fixture.InvokeAsync(
                capability,
                """
                {
                  "operation": "add_method",
                  "path": "Models/Calculator.cs",
                  "class_name": "Calculator",
                  "source": "public int Subtract(int left, int right) { return left - right; }"
                }
                """);
            Assert.True(result.Success, result.Error);
            var text = fixture.Read("Models/Calculator.cs");
            var subtract = text.IndexOf("Subtract", StringComparison.Ordinal);
            Assert.True(subtract > text.IndexOf("Multiply", StringComparison.Ordinal), text);
            Assert.True(subtract < text.LastIndexOf('}'), text);
        }

        /// <summary>Verifies C# interface, struct, record, enum, delegate and event declarations parse as symbols.</summary>
        [Fact]
        public async Task Symbol_search_handles_broad_csharp_declaration_forms()
        {
            using var fixture = new CSharpFixture();
            var capability = new SearchSymbolsCapability();

            foreach (var (kind, expected) in new[]
                     {
                         ("interface", "Sample.Types.IWorker"),
                         ("struct", "Sample.Types.Point"),
                         ("record", "Sample.Types.Person"),
                         ("enum", "Sample.Types.Color"),
                         ("delegate", "Sample.Types.Handler"),
                         ("event", "Sample.Types.EventSource.Changed")
                     })
            {
                var result = await fixture.InvokeAsync(capability, $$"""{"kind":"{{kind}}"}""");
                Assert.True(result.Success, result.Error);
                var qualified = result.Output!["symbols"]!.AsArray()
                    .Select(node => node!["qualifiedName"]!.GetValue<string>())
                    .ToList();
                Assert.Contains(expected, qualified);
            }

            var interfaceMethod = await fixture.InvokeAsync(capability, """{"kind":"method","path":"Types.cs"}""");
            Assert.True(interfaceMethod.Success, interfaceMethod.Error);
            Assert.Contains("Work", interfaceMethod.Output!["symbols"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        }

        /// <summary>Verifies unsupported file extensions return local module guidance.</summary>
        [Fact]
        public async Task Unsupported_extension_returns_handler_guidance()
        {
            using var fixture = new CSharpFixture();
            fixture.Write("notes.txt", "public class NotCSharp { }");
            var capability = new EditCodeCapability();

            var result = await fixture.InvokeAsync(
                capability,
                """{"operation":"rename_symbol","path":"notes.txt","name":"NotCSharp","new_name":"Other"}""");
            Assert.False(result.Success);
            Assert.Equal("no_file_handler", result.ErrorCode);
            Assert.Contains("IFileExtensionHandler", result.Error);
            Assert.Contains("language-support", result.Error);
        }

        private sealed class CSharpFixture : IDisposable
        {
            private readonly string _root;

            public CSharpFixture()
            {
                _ = typeof(CSharpSyntaxContributor).Assembly;
                _root = Path.Combine(Path.GetTempPath(), "aio-csharp-tests-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(_root, "Models"));
                Write("Models/Calculator.cs", CalculatorSource);
                Write("Program.cs", ProgramSource);
                Write("Types.cs", TypesSource);
            }

            public string Read(string relativePath) => File.ReadAllText(Path.Combine(_root, relativePath));

            public void Write(string relativePath, string content) =>
                File.WriteAllText(Path.Combine(_root, relativePath), content);

            public async Task<CapabilityResult> InvokeAsync(ICapability capability, string json)
            {
                using var document = JsonDocument.Parse(json);
                var invocation = new CapabilityInvocation
                {
                    ExecutionId = "exec_test",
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
                Name = "csharp-tests";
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
