using AioMcp.Plugins.CodeIntelligence.CSharp;
using AioMcp.Plugins.CodeIntelligence.Sdk.Files;
using Xunit;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Tests
{
    /// <summary>
    /// Verifies C# language identity published to the Code Intelligence event bridge.
    /// </summary>
    public sealed class CSharpEventTests
    {
        /// <summary>Verifies the C# handler advertises its language id and extensions.</summary>
        [Fact]
        public void File_extension_handler_exposes_csharp_language_id()
        {
            var handler = new CSharpFileExtensionHandler();

            ILanguageFileExtensionHandler languageHandler = handler;
            Assert.Equal("csharp", languageHandler.LanguageId);
            Assert.Equal([".cs", ".csx"], handler.GetSupportedExtensions());
        }
    }
}
