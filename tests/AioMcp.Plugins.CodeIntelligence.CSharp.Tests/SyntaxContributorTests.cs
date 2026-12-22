using AioMcp.Plugins.CodeIntelligence.CSharp;
using AioMcp.Plugins.CodeIntelligence.Sdk.Syntax;
using AioMcp.Plugins.CodeIntelligence.Sdk.Tokenisation;
using Xunit;

namespace AioMcp.Plugins.CodeIntelligence.CSharp.Tests
{
    /// <summary>Unit tests for the C# syntax and file extension contribution surfaces.</summary>
    public sealed class SyntaxContributorTests
    {
        /// <summary>Verifies C# keywords, types and comment/string registrations.</summary>
        [Fact]
        public void Syntax_contributor_registers_csharp_keywords_and_delimiters()
        {
            var recorder = new RecordingSyntaxRegistration();
            new CSharpSyntaxContributor().RegisterTokenKinds(recorder);

            Assert.Equal(TokenKind.KeywordClass, recorder.Keywords["class"]);
            Assert.Equal(TokenKind.KeywordInterface, recorder.Keywords["interface"]);
            Assert.Equal(TokenKind.KeywordNamespace, recorder.Keywords["namespace"]);
            Assert.Equal(TokenKind.KeywordPublic, recorder.Keywords["public"]);
            Assert.Equal(TokenKind.KeywordAsync, recorder.Keywords["async"]);
            Assert.Equal(TokenKind.KeywordType, recorder.Keywords["int"]);
            Assert.Equal(TokenKind.KeywordType, recorder.Keywords["string"]);
            Assert.Equal(TokenKind.KeywordVoid, recorder.Keywords["void"]);
            Assert.Equal(TokenKind.KeywordVar, recorder.Keywords["var"]);
            Assert.Equal(TokenKind.Keyword, recorder.Keywords["params"]);
            Assert.Contains('"', recorder.StringTypes);
            Assert.Contains('\'', recorder.StringTypes);
            Assert.Contains("//", recorder.LineComments);
            Assert.Contains(("/*", "*/"), recorder.BlockComments);
        }

        /// <summary>Verifies the file extension handler advertises C# sources.</summary>
        [Fact]
        public void File_extension_handler_reports_csharp_extensions()
        {
            var extensions = new CSharpFileExtensionHandler().GetSupportedExtensions();
            Assert.Contains(".cs", extensions);
            Assert.Contains(".csx", extensions);
        }

        private sealed class RecordingSyntaxRegistration : ISyntaxRegistration
        {
            public Dictionary<string, TokenKind> Keywords { get; } = new(StringComparer.Ordinal);
            public List<char> StringTypes { get; } = [];
            public List<string> LineComments { get; } = [];
            public List<(string Open, string Close)> BlockComments { get; } = [];

            public void When(string keyword, TokenKind tokenKind) => Keywords[keyword] = tokenKind;

            public void RegisterStringType(char delimiter) => StringTypes.Add(delimiter);

            public void AddCustomStringReader(string prefix) { }

            public void AddCustomStringReader(string prefix, CustomStringReader reader) { }

            public void RegisterLineComment(string prefix) => LineComments.Add(prefix);

            public void RegisterBlockComment(string open, string close) => BlockComments.Add((open, close));
        }
    }
}
