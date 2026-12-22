---
layout: doc
title: Features
description: C# tokenisation, grammar, symbol search, full-symbol reads, precision edits and file handling provided by AIO Code Intelligence — C#.
permalink: /features/
---

# Features

AIO Code Intelligence — C# is installed once as a global AIO MCP plugin and implements the public Code Intelligence SDK contracts to make existing Code Intelligence capabilities work on C# source files in every project.

## Syntax and tokenisation

`CSharpSyntaxContributor` registers C# lexical rules with the tokeniser:

- C# keywords mapped to semantic `TokenKind` values, including declarations, modifiers, control flow and values.
- Built-in type keywords such as `int`, `string`, `bool`, `decimal`, `dynamic`, `nint` and `object`.
- Standard string and character literals, verbatim/raw/interpolated string forms supported by the tokeniser, line comments and block/documentation comments.
- Generic `TokenKind.Keyword` classification for C# keywords without a dedicated token kind.

Use `codeintelligence.file.tokens` to inspect tokens with absolute character offsets, ranges and pagination:

```json
{
  "capability_id": "codeintelligence.file.tokens",
  "arguments": { "path": "Models/Calculator.cs", "limit": 50 }
}
```

## Declarative C# grammar

`CSharpGrammarContributor` builds a declarative grammar that produces AST nodes with semantic `AstNodeType` values. Coverage includes:

- File-scoped and block namespaces, and using directives.
- Classes, interfaces, structs, records, enums and delegates.
- Modifiers and attributes.
- Constructors, destructors, methods and expression-bodied members.
- Properties and accessors, fields and events.
- Generic type parameters and arguments, nullable, array and pointer types.
- Parameter lists with modifiers, attributes, types and default values.
- Nested balanced braces, brackets, angle brackets and skipped trivia.

## Symbol search

`codeintelligence.symbol.search` finds C# symbols with wildcard queries, kind filters, path filters, pagination and project-wide scans. Supported symbol kinds include:

`namespace`, `class`, `interface`, `struct`, `record`, `enum`, `delegate`, `constructor`, `method`, `property`, `field`, `event` and `parameter`.

Examples:

```json
{ "kind": "class" }
```

```json
{ "query": "Multi*" }
```

```json
{ "kind": ["interface", "record", "enum", "delegate", "event"] }
```

```json
{ "kind": "parameter", "path": "Models" }
```

Results include fully qualified names such as `Sample.Models.Calculator.Add`, source file path and character/line/column positions.

## Full-symbol reads

`codeintelligence.symbol.read` returns the complete declaration for a symbol and automatically includes the XML documentation comment block immediately preceding it:

```json
{
  "capability_id": "codeintelligence.symbol.read",
  "arguments": {
    "path": "Models/Calculator.cs",
    "name": "Sample.Models.Calculator.Add"
  }
}
```

Reads work with qualified names, member names and case-insensitive fallback matching.

## Precision editing

`codeintelligence.code.edit` supports targeted C# edits without rewriting entire files:

| Operation | Description |
|---|---|
| `rename_symbol` | Renames a declaration and its references, including cross-file dependency lookup. |
| `add_method` | Inserts a new method into a named C# class. |
| `get_parameters` | Lists a method's parameters. |
| `add_parameter` | Appends a parameter to a method declaration. |
| `rename_parameter` | Renames a parameter and its uses inside the method body. |
| `edit_parameter` | Replaces one parameter declaration. |
| `delete_parameter` | Removes a parameter declaration. |
| `replace_function` | Replaces a full method block, optionally including its preceding documentation comment. |

Example rename:

```json
{
  "operation": "rename_symbol",
  "path": "Models/Calculator.cs",
  "name": "Compute",
  "new_name": "ComputePrecision"
}
```

Example replace with comment:

```json
{
  "operation": "replace_function",
  "path": "Models/Calculator.cs",
  "name": "ComputePrecision",
  "include_comment": true,
  "source": "/// <summary>Computes the result.</summary>\npublic int ComputePrecision(int left, int right)\n{\n    return left + right;\n}"
}
```

## File extension handling

`CSharpFileExtensionHandler` advertises `.cs` and `.csx`. Code Intelligence uses extension handlers to decide which module owns a file and returns actionable guidance when no handler matches an unsupported extension.

## End-to-end validated

The repository includes a complex integration test that:

1. Creates a multi-file C# console application.
2. Exercises symbol search, full-symbol reads, cross-file renames, method insertion, all parameter operations and body replacement.
3. Compiles and runs the edited project with `dotnet run`.
4. Asserts the resulting program prints `Result=1764` and exits successfully.

Run it with visible logs:

```bash
dotnet test CodeIntelligence.CSharp.slnx \
  --filter "FullyQualifiedName~CSharpEndToEndTests" \
  --logger "console;verbosity=detailed"
```
