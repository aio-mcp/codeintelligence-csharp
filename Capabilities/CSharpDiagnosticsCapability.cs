using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AIO.Sdk;
using AIO.Sdk.Capabilities;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Capabilities
{
    /// <summary>
    /// Runs <c>dotnet build</c> for a C# project or solution and returns compiler, analyzer and
    /// MSBuild diagnostics as structured objects instead of raw console output.
    /// </summary>
    public sealed partial class CSharpDiagnosticsCapability : ICapability
    {
        /// <summary>The stable capability identifier.</summary>
        public const string CapabilityId = "codeintelligence.csharp.diagnostics";

        private static readonly Regex LocatedDiagnosticRegex = new(
            @"^(?<file>.+?)\((?<line>\d+),(?<col>\d+)\):\s+(?<severity>error|warning|info|hidden)\s+(?<id>[A-Za-z]+\d+):\s+(?<message>.+?)(?:\s+\[(?<project>[^\]]+)\])?$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex ProjectDiagnosticRegex = new(
            @"^(?<file>[^:]+?)\s*:\s*(?<severity>error|warning)\s+(?<id>[A-Za-z]+\d+):\s+(?<message>.+?)(?:\s+\[(?<project>[^\]]+)\])?$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>Describes the structured diagnostics capability.</summary>
        public CapabilityDescriptor Describe() => new()
        {
            Id = CapabilityId,
            Name = "C# Build Diagnostics",
            Description =
                "Builds a C# project or solution with dotnet build and returns structured compiler, analyzer, NuGet and MSBuild " +
                "diagnostics with id, severity, message, file, line, column, origin, project and suggested remediation.",
            Tags = ["csharp", "dotnet", "diagnostics", "warnings", "errors", "build", "static-analysis", "code.quality"],
            Categories = ["csharp", "software.csharp-engineering", "codeintelligence"],
            Inputs = ["project"],
            Outputs = ["diagnostics"],
            Permissions = [AioPermission.FileSystemRead, AioPermission.ProcessExecution],
            InputSchema = JsonNode.Parse(
                """
                {
                  "type": "object",
                  "properties": {
                    "path": {
                      "type": "string",
                      "description": "Optional project, solution or directory path relative to the project root. Defaults to the project root."
                    },
                    "configuration": {
                      "type": "string",
                      "enum": ["Debug", "Release"],
                      "description": "Build configuration. Defaults to Debug."
                    },
                    "no_restore": {
                      "type": "boolean",
                      "description": "Pass --no-restore to dotnet build. Defaults to false."
                    },
                    "severity": {
                      "oneOf": [{ "type": "string" }, { "type": "array", "items": { "type": "string" } }],
                      "description": "Optional severity filter: error, warning, info or hidden."
                    },
                    "max_diagnostics": {
                      "type": "integer",
                      "minimum": 1,
                      "maximum": 1000,
                      "description": "Maximum diagnostics returned. Defaults to 200."
                    }
                  },
                  "additionalProperties": false
                }
                """)
        };

        /// <summary>Builds the target and parses diagnostics.</summary>
        public async Task<CapabilityResult> ExecuteAsync(CapabilityInvocation invocation, CancellationToken cancellationToken)
        {
            string? path;
            string configuration;
            bool noRestore;
            int maxDiagnostics;
            IReadOnlyList<string> severityFilter;
            try
            {
                path = CapabilityArguments.GetOptionalString(invocation.Arguments, "path");
                configuration = CapabilityArguments.GetOptionalString(invocation.Arguments, "configuration") ?? "Debug";
                if (!configuration.Equals("Debug", StringComparison.OrdinalIgnoreCase) &&
                    !configuration.Equals("Release", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException("Argument 'configuration' must be Debug or Release.");
                }

                noRestore = CapabilityArguments.GetOptionalBool(invocation.Arguments, "no_restore", false);
                maxDiagnostics = Math.Clamp(CapabilityArguments.GetOptionalInt(invocation.Arguments, "max_diagnostics") ?? 200, 1, 1000);
                severityFilter = CapabilityArguments.GetOptionalStringList(invocation.Arguments, "severity");
            }
            catch (ArgumentException ex)
            {
                return CapabilityResult.Fail(ex.Message, "invalid_arguments");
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
                return CapabilityResult.Fail(ex.Message, "path_outside_project");
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return CapabilityResult.Fail(ex.Message, "invalid_path");
            }

            if (!File.Exists(targetPath) && !Directory.Exists(targetPath))
            {
                return CapabilityResult.Fail($"Path '{path}' was not found.", "file_not_found");
            }

            var buildTarget = ResolveBuildTarget(targetPath, out var targetError);
            if (buildTarget is null)
            {
                return CapabilityResult.Fail(targetError ?? "No buildable C# project or solution was found.", "project_not_found");
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                WorkingDirectory = rootPath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            startInfo.ArgumentList.Add("build");
            startInfo.ArgumentList.Add(buildTarget);
            startInfo.ArgumentList.Add("--nologo");
            startInfo.ArgumentList.Add("--configuration");
            startInfo.ArgumentList.Add(configuration);
            startInfo.ArgumentList.Add("--verbosity");
            startInfo.ArgumentList.Add("minimal");
            if (noRestore)
            {
                startInfo.ArgumentList.Add("--no-restore");
            }

            Process? process;
            try
            {
                process = Process.Start(startInfo);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                return CapabilityResult.Fail($"Could not start dotnet: {ex.Message}", "dotnet_not_found");
            }

            if (process is null)
            {
                return CapabilityResult.Fail("Could not start dotnet build.", "dotnet_not_found");
            }

            using (process)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromMinutes(2));
                var stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    TryKill(process);
                    return CapabilityResult.Fail("dotnet build timed out after 2 minutes.", "build_timeout");
                }

                var stdout = await stdoutTask;
                var stderr = await stderrTask;
                var parsed = ParseDiagnostics(rootPath, stdout + "\n" + stderr, maxDiagnostics, severityFilter);
                var errors = parsed.Count(item => string.Equals((string?)item["severity"], "error", StringComparison.OrdinalIgnoreCase));
                var warnings = parsed.Count(item => string.Equals((string?)item["severity"], "warning", StringComparison.OrdinalIgnoreCase));

                return CapabilityResult.Ok(new JsonObject
                {
                    ["target"] = RelativePath(rootPath, buildTarget),
                    ["configuration"] = char.ToUpperInvariant(configuration[0]) + configuration[1..].ToLowerInvariant(),
                    ["success"] = process.ExitCode == 0,
                    ["exitCode"] = process.ExitCode,
                    ["errorCount"] = errors,
                    ["warningCount"] = warnings,
                    ["diagnosticCount"] = parsed.Count,
                    ["truncated"] = parsed.Count >= maxDiagnostics,
                    ["diagnostics"] = new JsonArray(parsed.ToArray<JsonNode?>()),
                    ["outputSummary"] = parsed.Count == 0 && process.ExitCode != 0 ? Truncate(stderr + stdout, 1500) : null
                });
            }
        }

        private static List<JsonObject> ParseDiagnostics(
            string rootPath,
            string output,
            int maxDiagnostics,
            IReadOnlyList<string> severityFilter)
        {
            var results = new List<JsonObject>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                if (line.Length == 0)
                {
                    continue;
                }

                Match? match = null;
                var located = LocateDiagnostic(line);
                if (located.Success)
                {
                    match = located;
                }
                else
                {
                    var projectDiagnostic = ProjectDiagnosticRegex.Match(line);
                    if (projectDiagnostic.Success)
                    {
                        match = projectDiagnostic;
                    }
                }

                if (match is null || !match.Success)
                {
                    continue;
                }

                var severity = match.Groups["severity"].Value.ToLowerInvariant();
                if (severityFilter.Count > 0 &&
                    !severityFilter.Contains(severity, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                var id = match.Groups["id"].Value;
                var rawFile = match.Groups["file"].Value.Trim();
                if (rawFile.StartsWith("-", StringComparison.Ordinal))
                {
                    rawFile = rawFile.TrimStart('-', ' ');
                }

                var message = match.Groups["message"].Value.Trim();
                var project = match.Groups["project"].Value.Trim();
                var filePath = ResolveDiagnosticPath(rootPath, rawFile);
                var key = $"{severity}|{id}|{filePath}|{match.Groups["line"].Value}|{match.Groups["col"].Value}|{message}";
                if (!seen.Add(key))
                {
                    continue;
                }

                results.Add(new JsonObject
                {
                    ["id"] = id,
                    ["severity"] = severity,
                    ["message"] = message,
                    ["origin"] = DiagnosticOrigin(id),
                    ["file"] = string.IsNullOrWhiteSpace(filePath) ? null : filePath,
                    ["line"] = int.TryParse(match.Groups["line"].Value, out var lineNumber) ? lineNumber : null,
                    ["column"] = int.TryParse(match.Groups["col"].Value, out var columnNumber) ? columnNumber : null,
                    ["project"] = string.IsNullOrWhiteSpace(project) ? null : RelativePath(rootPath, project),
                    ["suggestedRemediation"] = SuggestedRemediation(id)
                });

                if (results.Count >= maxDiagnostics)
                {
                    break;
                }
            }

            return results;
        }

        private static Match LocateDiagnostic(string line)
        {
            var match = LocatedDiagnosticRegex.Match(line);
            if (match.Success)
            {
                return match;
            }

            // Some MSBuild messages use "file : warning ..." without line/column.
            return ProjectDiagnosticRegex.Match(line);
        }

        private static string? ResolveBuildTarget(string targetPath, out string? error)
        {
            error = null;
            if (File.Exists(targetPath))
            {
                var extension = Path.GetExtension(targetPath);
                if (extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase) ||
                    extension.Equals(".sln", StringComparison.OrdinalIgnoreCase) ||
                    extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase))
                {
                    return Path.GetFullPath(targetPath);
                }

                error = $"Path '{targetPath}' is not a C# project or solution.";
                return null;
            }

            var directory = Path.GetFullPath(targetPath);
            var solution = Directory.EnumerateFiles(directory, "*.sln*", SearchOption.TopDirectoryOnly)
                .Where(file => file.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) ||
                               file.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(file => file, StringComparer.Ordinal)
                .FirstOrDefault();
            if (solution is not null)
            {
                return solution;
            }

            var project = Directory.EnumerateFiles(directory, "*.csproj", SearchOption.TopDirectoryOnly)
                .OrderBy(file => file, StringComparer.Ordinal)
                .FirstOrDefault();
            if (project is not null)
            {
                return project;
            }

            error = $"No .csproj, .sln or .slnx file was found in '{directory}'.";
            return null;
        }

        private static string DiagnosticOrigin(string id)
        {
            if (id.StartsWith("CS", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("BC", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("FS", StringComparison.OrdinalIgnoreCase))
            {
                return "compiler";
            }

            if (id.StartsWith("CA", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("IDE", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("SA", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("VSTHRD", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("xUnit", StringComparison.OrdinalIgnoreCase))
            {
                return "analyzer";
            }

            if (id.StartsWith("NU", StringComparison.OrdinalIgnoreCase))
            {
                return "nuget";
            }

            return "msbuild";
        }

        private static string? SuggestedRemediation(string id)
        {
            return id.ToUpperInvariant() switch
            {
                "CS8600" or "CS8602" or "CS8603" or "CS8604" or "CS8618" =>
                    "Add an explicit null check, initialize the non-nullable member, or adjust the nullable annotation to match the real contract.",
                "CS0219" or "CS0168" or "CS0169" =>
                    "Remove the unused local/field or use it as intended.",
                "CS0162" =>
                    "Remove unreachable code or correct the condition that makes it unreachable.",
                "CS1998" =>
                    "Remove async or await asynchronous work; avoid async methods that never await.",
                "CS4014" =>
                    "Await the task or explicitly handle fire-and-forget execution with error observation.",
                "CS0618" =>
                    "Migrate to the replacement API and avoid introducing new uses of obsolete members.",
                "CA1822" =>
                    "Make the member static if it does not access instance state.",
                "CA2007" =>
                    "Use ConfigureAwait(false) where the project's library policy requires it.",
                "NU1902" or "NU1903" or "NU1904" =>
                    "Update or replace the vulnerable dependency and verify the transitive graph.",
                _ => null
            };
        }

        private static string RelativePath(string rootPath, string fullPath)
        {
            if (string.IsNullOrWhiteSpace(fullPath))
            {
                return string.Empty;
            }

            try
            {
                var normalizedRoot = NormalizePath(rootPath);
                var normalizedFull = NormalizePath(fullPath);
                var relative = Path.GetRelativePath(normalizedRoot, normalizedFull).Replace('\\', '/');
                return relative.StartsWith("..", StringComparison.Ordinal) ? normalizedFull : relative;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return fullPath;
            }
        }

        private static string NormalizePath(string path)
        {
            var full = Path.GetFullPath(path);
            return !OperatingSystem.IsWindows() &&
                   full.StartsWith("/private/", StringComparison.Ordinal)
                ? full["/private".Length..]
                : full;
        }

        private static string? ResolveDiagnosticPath(string rootPath, string rawFile)
        {
            if (string.IsNullOrWhiteSpace(rawFile))
            {
                return null;
            }

            if (Path.IsPathRooted(rawFile))
            {
                return RelativePath(rootPath, rawFile);
            }

            var combined = Path.Combine(rootPath, rawFile);
            return File.Exists(combined) || Directory.Exists(Path.GetDirectoryName(combined) ?? rootPath)
                ? RelativePath(rootPath, combined)
                : rawFile;
        }

        private static string Truncate(string text, int maxLength) =>
            text.Length <= maxLength ? text.Trim() : text[..maxLength].Trim() + "...";

        private static void TryKill(Process process)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
        }
    }
}
