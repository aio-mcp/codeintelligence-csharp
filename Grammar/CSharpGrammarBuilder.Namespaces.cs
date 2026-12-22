using AioMcp.Plugins.CodeIntelligence.Sdk.Grammar;
using AioMcp.Plugins.CodeIntelligence.Sdk.Tokenisation;
using static AioMcp.Plugins.CodeIntelligence.Sdk.Grammar.Grammar;

namespace AioMcp.Plugins.CodeIntelligence.CSharp
{
    internal sealed partial class CSharpGrammarBuilder
    {
        private void BuildTopLevelRules()
        {
            _topLevelReference = Recursive(() => _topLevel);
            var namespaceBody = Between(
                Token.Character('{'),
                ZeroOrMore(_topLevelReference),
                Token.Character('}'));

            var usingDirective = Sequence(
                Optional(Token.Exact(TokenKind.Keyword)),
                Token.Exact(TokenKind.KeywordUsing),
                ZeroOrMore(Sequence(Not(Token.Character(';')), Token.AnyToken())),
                Token.Character(';'));

            var namespaceRule = WithChildren(
                Sequence(
                    Token.Exact(TokenKind.KeywordNamespace),
                    _qualifiedName.As("name"),
                    Choice(
                        namespaceBody,
                        Sequence(Token.Character(';'), ZeroOrMore(_topLevelReference)))),
                AstNodeType.Namespace,
                "Namespace");

            _topLevel = Choice(
                usingDirective,
                namespaceRule,
                _typeDeclarations,
                Token.AnyToken());
        }
    }
}
