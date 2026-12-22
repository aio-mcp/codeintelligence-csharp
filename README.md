# AIO Code Intelligence — C# Language Module

C# language support for the [AIO Code Intelligence](https://aio-mcp.github.io/code-intelligence/) plugin. It implements the public `AioMcp.Plugins.CodeIntelligence.Sdk` contracts:

- `ISyntaxContributor` — registers C# keywords, built-in type keywords, strings and comments.
- `IGrammarContributor` — registers a declarative C# grammar producing AST nodes with semantic `AstNodeType` values.
- `IFileExtensionHandler` — advertises `.cs` and `.csx` support.

With Code Intelligence loaded, the existing capabilities work against C# files:

- **`codeintelligence.symbol.search`** — wildcard/kind/path searches for classes, interfaces, structs, records, enums, delegates, methods, constructors, properties, fields, events and parameters.
- **`codeintelligence.symbol.read`** — returns complete C# declarations and XML documentation comment blocks directly preceding them.
- **`codeintelligence.code.edit`** — rename symbols with project dependency lookup, add methods, get/add/rename/edit/delete parameters, and replace full declarations.

## Build and test

```bash
dotnet build CodeIntelligence.CSharp.slnx
dotnet test CodeIntelligence.CSharp.slnx
```

The project references the published NuGet package `AioMcp.Plugins.CodeIntelligence.Sdk` `1.0.0` by default.

To test against the local SDK project in `../codeintelligence` without publishing NuGet:

```bash
dotnet test CodeIntelligence.CSharp.slnx -p:UseLocalCodeIntelligenceSdk=true
```

## Load locally in Code Intelligence

Code Intelligence can load local language plugins by assembly DLL, build-output directory, `.csproj`, or project directory without installing or publishing anything to NuGet.

From a project using Code Intelligence, point either:

- environment variable `CODE_INTELLIGENCE_LOCAL_PLUGINS` at `../codeintelligence-csharp` (or its build output), or
- plugin settings `languagePlugins` / `localPlugins` in `aio.config`:

```json
{
  "plugins": {
    "aio.code-intelligence": {
      "settings": {
        "languagePlugins": ["../codeintelligence-csharp"]
      }
    }
  }
}
```

Then run the host normally (for example `aio-mcp --plugin ../codeintelligence/modules/AioPlugin/Source --project .`). The Code Intelligence plugin finds the latest built assembly under the local project's `bin` folder and registers all contributor types it implements.

## Complex end-to-end test

`CSharpEndToEndTests` creates a temporary multi-file C# project, runs symbol searches and full symbol reads through the Code Intelligence capabilities, performs renames, adds a method, runs parameter get/add/rename/edit/delete operations, replaces method bodies (including XML documentation comments), and finally runs `dotnet run` on the edited project and asserts the program prints `Result=1764` and exits successfully.

Run it with verbose console logs to watch every step:

```bash
dotnet test CodeIntelligence.CSharp.slnx \
  --filter "FullyQualifiedName~CSharpEndToEndTests" \
  --logger "console;verbosity=detailed"
```

The output prints the initial and edited source files, symbol search results, rename occurrence counts, parameter snapshots, and the compiled program's output.

## Grammar coverage

The C# grammar covers:

- file-scoped and block namespaces
- using directives
- classes, interfaces, structs, records, enums and delegates
- modifiers and attributes
- constructors, destructors, methods and expression-bodied members
- properties and accessors
- fields and events
- generic type/type-argument syntax and nullable/array/pointer types
- parameter lists with modifiers, attributes, types and default values
- nested balanced braces/brackets/angles and skipped trivia

## Sample usage

```csharp
using AioMcp.Plugins.CodeIntelligence.CSharp;
using AioMcp.Plugins.CodeIntelligence.Sdk.Grammar;
using AioMcp.Plugins.CodeIntelligence.Sdk.Syntax;

// Contributions are normally discovered automatically by the host.
var syntax = new CSharpSyntaxContributor();
var grammar = new CSharpGrammarContributor();
var files = new CSharpFileExtensionHandler();
```
