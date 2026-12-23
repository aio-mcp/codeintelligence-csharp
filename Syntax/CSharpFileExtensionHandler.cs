using System.Collections.Generic;
using AioMcp.Plugins.CodeIntelligence.Sdk.Files;

namespace AioMcp.Plugins.CodeIntelligence.CSharp
{
    /// <summary>Advertises C# source file extensions supported by this module.</summary>
    public sealed class CSharpFileExtensionHandler : ILanguageFileExtensionHandler
    {
        /// <summary>Gets the stable language identifier used in C# event names.</summary>
        public string LanguageId => "csharp";

        /// <summary>Returns the C# file extension patterns handled by this module.</summary>
        /// <returns>The extensions <c>.cs</c> and <c>.csx</c>.</returns>
        public IReadOnlyList<string> GetSupportedExtensions() => [".cs", ".csx"];
    }
}
