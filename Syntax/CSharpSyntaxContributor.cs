using AioMcp.Plugins.CodeIntelligence.Sdk.Syntax;
using AioMcp.Plugins.CodeIntelligence.Sdk.Tokenisation;

namespace AioMcp.Plugins.CodeIntelligence.CSharp
{
    /// <summary>
    /// Registers C# keywords, strings and comment forms with the AIO Code Intelligence tokeniser.
    /// </summary>
    public sealed class CSharpSyntaxContributor : ISyntaxContributor
    {
        private static readonly (string Keyword, TokenKind Kind)[] Keywords =
        [
            ("abstract", TokenKind.KeywordAbstract),
            ("as", TokenKind.KeywordAs),
            ("base", TokenKind.KeywordBase),
            ("bool", TokenKind.KeywordType),
            ("break", TokenKind.KeywordBreak),
            ("byte", TokenKind.KeywordType),
            ("case", TokenKind.KeywordCase),
            ("catch", TokenKind.KeywordCatch),
            ("char", TokenKind.KeywordType),
            ("checked", TokenKind.Keyword),
            ("class", TokenKind.KeywordClass),
            ("const", TokenKind.KeywordConst),
            ("continue", TokenKind.KeywordContinue),
            ("decimal", TokenKind.KeywordType),
            ("default", TokenKind.KeywordDefault),
            ("delegate", TokenKind.KeywordDelegate),
            ("do", TokenKind.KeywordDo),
            ("double", TokenKind.KeywordType),
            ("dynamic", TokenKind.KeywordType),
            ("else", TokenKind.KeywordElse),
            ("enum", TokenKind.KeywordEnum),
            ("event", TokenKind.KeywordEvent),
            ("explicit", TokenKind.KeywordExplicit),
            ("extern", TokenKind.KeywordExtern),
            ("false", TokenKind.KeywordFalse),
            ("finally", TokenKind.KeywordFinally),
            ("fixed", TokenKind.Keyword),
            ("float", TokenKind.KeywordType),
            ("for", TokenKind.KeywordFor),
            ("foreach", TokenKind.KeywordForeach),
            ("goto", TokenKind.KeywordGoto),
            ("if", TokenKind.KeywordIf),
            ("implicit", TokenKind.KeywordImplicit),
            ("in", TokenKind.KeywordIn),
            ("int", TokenKind.KeywordType),
            ("interface", TokenKind.KeywordInterface),
            ("internal", TokenKind.KeywordInternal),
            ("is", TokenKind.KeywordIs),
            ("lock", TokenKind.Keyword),
            ("long", TokenKind.KeywordType),
            ("namespace", TokenKind.KeywordNamespace),
            ("new", TokenKind.KeywordNew),
            ("nint", TokenKind.KeywordType),
            ("not", TokenKind.Keyword),
            ("null", TokenKind.KeywordNull),
            ("nuint", TokenKind.KeywordType),
            ("object", TokenKind.KeywordType),
            ("operator", TokenKind.KeywordOperator),
            ("or", TokenKind.Keyword),
            ("out", TokenKind.KeywordOut),
            ("override", TokenKind.KeywordOverride),
            ("params", TokenKind.Keyword),
            ("partial", TokenKind.KeywordPartial),
            ("private", TokenKind.KeywordPrivate),
            ("protected", TokenKind.KeywordProtected),
            ("public", TokenKind.KeywordPublic),
            ("readonly", TokenKind.KeywordReadonly),
            ("record", TokenKind.KeywordRecord),
            ("ref", TokenKind.KeywordRef),
            ("required", TokenKind.Keyword),
            ("return", TokenKind.KeywordReturn),
            ("sbyte", TokenKind.KeywordType),
            ("scoped", TokenKind.Keyword),
            ("sealed", TokenKind.KeywordSealed),
            ("short", TokenKind.KeywordType),
            ("sizeof", TokenKind.Keyword),
            ("stackalloc", TokenKind.Keyword),
            ("static", TokenKind.KeywordStatic),
            ("string", TokenKind.KeywordType),
            ("struct", TokenKind.KeywordStruct),
            ("switch", TokenKind.KeywordSwitch),
            ("this", TokenKind.KeywordThis),
            ("throw", TokenKind.KeywordThrow),
            ("true", TokenKind.KeywordTrue),
            ("try", TokenKind.KeywordTry),
            ("typeof", TokenKind.Keyword),
            ("uint", TokenKind.KeywordType),
            ("ulong", TokenKind.KeywordType),
            ("unchecked", TokenKind.Keyword),
            ("unsafe", TokenKind.KeywordUnsafe),
            ("ushort", TokenKind.KeywordType),
            ("using", TokenKind.KeywordUsing),
            ("var", TokenKind.KeywordVar),
            ("virtual", TokenKind.KeywordVirtual),
            ("void", TokenKind.KeywordVoid),
            ("volatile", TokenKind.KeywordVolatile),
            ("when", TokenKind.KeywordWhen),
            ("where", TokenKind.KeywordWhere),
            ("while", TokenKind.KeywordWhile),
            ("with", TokenKind.KeywordWith),
            ("yield", TokenKind.KeywordYield),
            ("async", TokenKind.KeywordAsync),
            ("await", TokenKind.KeywordAwait),
            ("get", TokenKind.KeywordGet),
            ("init", TokenKind.KeywordInit),
            ("set", TokenKind.KeywordSet),
            ("global", TokenKind.Keyword),
            ("file", TokenKind.Keyword),
            ("nameof", TokenKind.Keyword),
            ("managed", TokenKind.Keyword),
            ("unmanaged", TokenKind.Keyword)
        ];

        /// <summary>Registers C# keyword, string and comment rules.</summary>
        /// <param name="registration">The system-provided syntax registration surface.</param>
        public void RegisterTokenKinds(ISyntaxRegistration registration)
        {
            RegisterKeywords(registration);
            RegisterLiteralsAndComments(registration);
        }

        private static void RegisterKeywords(ISyntaxRegistration registration)
        {
            foreach (var (keyword, kind) in Keywords)
            {
                registration.When(keyword, kind);
            }
        }

        private static void RegisterLiteralsAndComments(ISyntaxRegistration registration)
        {
            registration.RegisterStringType('"');
            registration.RegisterStringType('\'');
            registration.RegisterLineComment("//");
            registration.RegisterBlockComment("/*", "*/");
        }
    }
}
