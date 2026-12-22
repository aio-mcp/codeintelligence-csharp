using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using AIO.Sdk;
using AIO.Sdk.Capabilities;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Capabilities
{
    /// <summary>
    /// Exposes C# project and solution metadata needed by engineering skills: target frameworks,
    /// nullable/analyzer settings, packages, project references, test projects and relevant
    /// <c>.editorconfig</c> configuration.
    /// </summary>
    public sealed class CSharpProjectInspectCapability : ICapability
    {
        /// <summary>The stable capability identifier.</summary>
        public const string CapabilityId = "codeintelligence.csharp.project.inspect";

        private static readonly string[] TestPackagePrefixes =
        [
            "Microsoft.NET.Test.Sdk",
            "xunit",
            "NUnit",
            "MSTest.TestFramework",
            "MSTest.TestAdapter",
            "TUnit"
        ];

        private static readonly string[] IgnoredDirectories = [".git", ".idea", ".vs", "bin", "obj", "node_modules", "packages"];

        /// <summary>Describes the C# project inspection capability.</summary>
        public CapabilityDescriptor Describe() => new()
        {
            Id = CapabilityId,
            Name = "Inspect C# Project",
            Description =
                "Reads C# project/solution metadata: target frameworks and language version, nullable/analyzer/warning settings, " +
                "PackageReference and ProjectReference dependencies, test project detection, editorconfig diagnostics, and Directory.Build.props presence.",
            Tags = ["file.read", "csharp", "dotnet", "project", "metadata", "diagnostics"],
            Categories = ["csharp", "software.csharp-engineering", "codeintelligence"],
            Inputs = ["project"],
            Outputs = ["metadata"],
            Permissions = [AioPermission.FileSystemRead],
            InputSchema = JsonNode.Parse(
                """
                {
                  "type": "object",
                  "properties": {
                    "path": {
                      "type": "string",
                      "description": "Optional project, solution, directory or file path relative to the project root. Defaults to the whole project."
                    }
                  },
                  "additionalProperties": false
                }
                """)
        };

        /// <summary>Inspects the requested project or solution metadata.</summary>
        public Task<CapabilityResult> ExecuteAsync(CapabilityInvocation invocation, CancellationToken cancellationToken)
        {
            string? path;
            try
            {
                path = CapabilityArguments.GetOptionalString(invocation.Arguments, "path");
            }
            catch (ArgumentException ex)
            {
                return Task.FromResult(CapabilityResult.Fail(ex.Message, "invalid_arguments"));
            }

            var rootPath = invocation.Services.Project.RootPath;
            string targetPath;
            try
            {
                targetPath = string.IsNullOrWhiteSpace(path)
                    ? Path.GetFullPath(rootPath)
                    : invocation.Services.Project.ResolvePath(path);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Task.FromResult(CapabilityResult.Fail(ex.Message, "path_outside_project"));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return Task.FromResult(CapabilityResult.Fail(ex.Message, "invalid_path"));
            }

            if (!File.Exists(targetPath) && !Directory.Exists(targetPath))
            {
                return Task.FromResult(CapabilityResult.Fail($"Path '{path}' was not found.", "file_not_found"));
            }

            try
            {
                var projectFiles = FindProjectFiles(rootPath, targetPath);
                var projects = new JsonArray();
                var testProjects = new JsonArray();
                foreach (var projectFile in projectFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var project = ReadProject(rootPath, projectFile, out var isTestProject);
                    projects.Add(project);
                    if (isTestProject)
                    {
                        testProjects.Add(RelativePath(rootPath, projectFile));
                    }
                }

                var editorConfigPath = FindUpwards(rootPath, targetPath, ".editorconfig");
                var directoryBuildProps = FindUpwards(rootPath, targetPath, "Directory.Build.props");

                var payload = new JsonObject
                {
                    ["target"] = RelativePath(rootPath, targetPath),
                    ["projectCount"] = projects.Count,
                    ["projects"] = projects,
                    ["testProjects"] = testProjects,
                    ["testProjectCount"] = testProjects.Count,
                    ["analysis"] = new JsonObject
                    {
                        ["editorConfig"] = editorConfigPath is null
                            ? null
                            : BuildEditorConfigSummary(editorConfigPath),
                        ["directoryBuildProps"] = directoryBuildProps is null
                            ? null
                            : RelativePath(rootPath, directoryBuildProps),
                        ["solutionFiles"] = ToJsonArray(
                            FindSolutionFiles(rootPath, targetPath).Select(file => RelativePath(rootPath, file)))
                    }
                };

                return Task.FromResult(CapabilityResult.Ok(payload));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
            {
                return Task.FromResult(CapabilityResult.Fail($"Could not inspect C# project metadata: {ex.Message}", "project_inspection_failed"));
            }
        }

        private static List<string> FindProjectFiles(string rootPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                var extension = Path.GetExtension(targetPath);
                if (extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase))
                {
                    return [Path.GetFullPath(targetPath)];
                }

                if (extension.Equals(".sln", StringComparison.OrdinalIgnoreCase) ||
                    extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase))
                {
                    return ReadSolutionProjects(Path.GetDirectoryName(targetPath)!, targetPath);
                }

                return [];
            }

            var solutionFiles = FindSolutionFiles(rootPath, targetPath);
            if (solutionFiles.Count > 0)
            {
                var fromSolutions = solutionFiles
                    .SelectMany(solution => ReadSolutionProjects(Path.GetDirectoryName(solution)!, solution))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(file => file, StringComparer.Ordinal)
                    .ToList();
                if (fromSolutions.Count > 0)
                {
                    return fromSolutions;
                }
            }

            return Directory.EnumerateFiles(targetPath, "*.csproj", SearchOption.AllDirectories)
                .Where(file => !IsIgnored(rootPath, file))
                .Select(Path.GetFullPath)
                .OrderBy(file => file, StringComparer.Ordinal)
                .ToList();
        }

        private static List<string> ReadSolutionProjects(string baseDirectory, string solutionPath)
        {
            var projectFiles = new List<string>();
            try
            {
                if (solutionPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
                {
                    var document = LoadXml(solutionPath);
                    foreach (var element in document.Descendants().Where(e => e.Name.LocalName == "Project"))
                    {
                        var relative = element.Attribute("Path")?.Value;
                        if (!string.IsNullOrWhiteSpace(relative))
                        {
                            var full = Path.GetFullPath(Path.Combine(baseDirectory, relative));
                            if (File.Exists(full))
                            {
                                projectFiles.Add(full);
                            }
                        }
                    }
                }
                else
                {
                    foreach (var line in File.ReadLines(solutionPath))
                    {
                        var trimmed = line.Trim();
                        if (!trimmed.StartsWith("Project(", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var equals = trimmed.IndexOf('=');
                        if (equals < 0)
                        {
                            continue;
                        }

                        var firstQuote = trimmed.IndexOf('"', equals);
                        var lastQuote = trimmed.LastIndexOf('"');
                        if (firstQuote >= 0 && lastQuote > firstQuote)
                        {
                            var parts = trimmed[(firstQuote + 1)..lastQuote].Split('"');
                            foreach (var part in parts)
                            {
                                if (!part.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                var full = Path.GetFullPath(Path.Combine(baseDirectory, part.Replace('\\', Path.DirectorySeparatorChar)));
                                if (File.Exists(full))
                                {
                                    projectFiles.Add(full);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
            {
                // A malformed solution should not hide project files discoverable by directory scan.
            }

            return projectFiles
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(file => file, StringComparer.Ordinal)
                .ToList();
        }

        private static List<string> FindSolutionFiles(string rootPath, string targetPath)
        {
            var directory = File.Exists(targetPath) ? Path.GetDirectoryName(targetPath)! : targetPath;
            return Directory.EnumerateFiles(directory, "*.sln*", SearchOption.TopDirectoryOnly)
                .Where(file => file.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) ||
                               file.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(file => file, StringComparer.Ordinal)
                .ToList();
        }

        private static JsonObject ReadProject(string rootPath, string projectFile, out bool isTestProject)
        {
            var document = LoadXml(projectFile);
            var properties = document.Descendants()
                .Where(element => element.Parent?.Name.LocalName == "PropertyGroup")
                .GroupBy(element => element.Name.LocalName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Last().Value.Trim(), StringComparer.OrdinalIgnoreCase);

            var packages = new JsonArray();
            var projectReferences = new JsonArray();
            var packageIds = new List<string>();
            foreach (var reference in document.Descendants().Where(element =>
                         element.Parent?.Name.LocalName == "ItemGroup" &&
                         element.Name.LocalName == "PackageReference"))
            {
                var id = reference.Attribute("Include")?.Value ?? reference.Attribute("Update")?.Value;
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                packageIds.Add(id);
                packages.Add(new JsonObject
                {
                    ["id"] = id,
                    ["version"] = reference.Attribute("Version")?.Value ??
                                  reference.Elements().FirstOrDefault(child => child.Name.LocalName == "Version")?.Value,
                    ["includeAssets"] = reference.Attribute("IncludeAssets")?.Value,
                    ["privateAssets"] = reference.Attribute("PrivateAssets")?.Value
                });
            }

            foreach (var reference in document.Descendants().Where(element =>
                         element.Parent?.Name.LocalName == "ItemGroup" &&
                         element.Name.LocalName == "ProjectReference"))
            {
                var include = reference.Attribute("Include")?.Value;
                if (string.IsNullOrWhiteSpace(include))
                {
                    continue;
                }

                var resolved = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(projectFile)!, include.Replace('\\', Path.DirectorySeparatorChar)));
                projectReferences.Add(new JsonObject
                {
                    ["path"] = RelativePath(rootPath, resolved),
                    ["exists"] = File.Exists(resolved)
                });
            }

            isTestProject = IsTestProject(properties, packageIds);
            var targetFramework = Get(properties, "TargetFramework");
            var targetFrameworks = Get(properties, "TargetFrameworks");

            return new JsonObject
            {
                ["path"] = RelativePath(rootPath, projectFile),
                ["name"] = Path.GetFileNameWithoutExtension(projectFile),
                ["sdk"] = document.Root?.Attribute("Sdk")?.Value,
                ["targetFramework"] = targetFramework,
                ["targetFrameworks"] = targetFrameworks,
                ["languageVersion"] = Get(properties, "LangVersion"),
                ["nullable"] = Get(properties, "Nullable"),
                ["implicitUsings"] = Get(properties, "ImplicitUsings"),
                ["outputType"] = Get(properties, "OutputType"),
                ["rootNamespace"] = Get(properties, "RootNamespace"),
                ["assemblyName"] = Get(properties, "AssemblyName"),
                ["isTestProject"] = isTestProject,
                ["isPackable"] = Get(properties, "IsPackable"),
                ["treatWarningsAsErrors"] = Get(properties, "TreatWarningsAsErrors"),
                ["warningsAsErrors"] = Get(properties, "WarningsAsErrors"),
                ["noWarn"] = Get(properties, "NoWarn"),
                ["analysisLevel"] = Get(properties, "AnalysisLevel"),
                ["analysisMode"] = Get(properties, "AnalysisMode"),
                ["enableNetAnalyzers"] = Get(properties, "EnableNETAnalyzers"),
                ["packages"] = packages,
                ["projectReferences"] = projectReferences
            };
        }

        private static bool IsTestProject(Dictionary<string, string> properties, List<string> packageIds)
        {
            if (properties.TryGetValue("IsTestProject", out var isTestProject) &&
                bool.TryParse(isTestProject, out var flag) && flag)
            {
                return true;
            }

            return packageIds.Any(id => TestPackagePrefixes.Any(prefix =>
                string.Equals(id, prefix, StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase)));
        }

        private static string? Get(Dictionary<string, string> properties, string key) =>
            properties.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

        private static JsonObject BuildEditorConfigSummary(string path)
        {
            var keys = new JsonObject();
            var diagnostics = new JsonArray();
            foreach (var rawLine in File.ReadLines(path))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';') || line.StartsWith('['))
                {
                    continue;
                }

                var equals = line.IndexOf('=');
                if (equals <= 0)
                {
                    continue;
                }

                var key = line[..equals].Trim();
                var value = line[(equals + 1)..].Trim();
                if (key.StartsWith("dotnet_diagnostic.", StringComparison.OrdinalIgnoreCase))
                {
                    diagnostics.Add($"{key}={value}");
                }
                else if (key.StartsWith("csharp_style_", StringComparison.OrdinalIgnoreCase) ||
                         key.StartsWith("dotnet_style_", StringComparison.OrdinalIgnoreCase) ||
                         key.StartsWith("dotnet_naming_", StringComparison.OrdinalIgnoreCase) ||
                         key.Equals("root", StringComparison.OrdinalIgnoreCase))
                {
                    keys[key] = value;
                }
            }

            return new JsonObject
            {
                ["path"] = path,
                ["diagnosticRules"] = diagnostics,
                ["styleRules"] = keys
            };
        }

        private static string? FindUpwards(string rootPath, string targetPath, string fileName)
        {
            var directory = File.Exists(targetPath) ? Path.GetDirectoryName(targetPath)! : targetPath;
            var root = Path.GetFullPath(rootPath);
            while (!string.IsNullOrWhiteSpace(directory))
            {
                var candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                var parent = Path.GetDirectoryName(directory);
                if (parent is null || string.Equals(parent, directory, StringComparison.Ordinal) ||
                    !Path.GetFullPath(directory).StartsWith(root, OperatingSystem.IsWindows()
                        ? StringComparison.OrdinalIgnoreCase
                        : StringComparison.Ordinal))
                {
                    break;
                }

                directory = parent;
            }

            return null;
        }

        private static XDocument LoadXml(string path)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };
            using var reader = XmlReader.Create(path, settings);
            return XDocument.Load(reader);
        }

        private static string RelativePath(string rootPath, string fullPath)
        {
            var normalizedRoot = NormalizePath(rootPath);
            var normalizedFull = NormalizePath(fullPath);
            var relative = Path.GetRelativePath(normalizedRoot, normalizedFull).Replace('\\', '/');
            return relative.StartsWith("..", StringComparison.Ordinal) ? normalizedFull : relative;
        }

        private static string NormalizePath(string path)
        {
            var full = Path.GetFullPath(path);
            return !OperatingSystem.IsWindows() &&
                   full.StartsWith("/private/", StringComparison.Ordinal)
                ? full["/private".Length..]
                : full;
        }

        private static bool IsIgnored(string rootPath, string file)
        {
            var relative = Path.GetRelativePath(rootPath, file);
            var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return segments.Any(segment => IgnoredDirectories.Contains(segment, StringComparer.OrdinalIgnoreCase));
        }

        private static JsonArray ToJsonArray(IEnumerable<string> values) =>
            new(values.Select(value => (JsonNode?)value).ToArray());
    }
}
