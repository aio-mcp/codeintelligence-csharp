using AioMcp.Plugins.CodeIntelligence.Sdk.Grammar;
using AioMcp.Plugins.CodeIntelligence.Sdk.Tokenisation;
using static AioMcp.Plugins.CodeIntelligence.Sdk.Grammar.Grammar;

namespace AioMcp.Plugins.CodeIntelligence.CSharp
{
    internal sealed partial class CSharpGrammarBuilder
    {
        private sealed record MemberRules(
            GrammarRule Method,
            GrammarRule Constructor,
            GrammarRule Destructor,
            GrammarRule Property,
            GrammarRule Field,
            GrammarRule Event,
            GrammarRule Delegate);

        private void BuildMemberRules()
        {
            _memberRules = new MemberRules(
                BuildMethodRule(),
                BuildConstructorRule(),
                BuildDestructorRule(),
                BuildPropertyRule(),
                BuildFieldRule(),
                BuildEventRule(),
                BuildDelegateRule());
        }

        private GrammarRule BuildMethodRule() => WithChildren(
            Sequence(
                _attributes,
                _modifiers,
                _type,
                _identifier.As("name"),
                Optional(_genericParameterList),
                _parameterList,
                _whereClauses,
                _methodBody),
            AstNodeType.Method,
            "Method");

        private GrammarRule BuildConstructorRule()
        {
            var constructorInitializer = Optional(Sequence(
                Token.Character(':'),
                Choice(Token.Exact(TokenKind.KeywordBase), Token.Exact(TokenKind.KeywordThis)),
                _parameterList));

            return WithChildren(
                Sequence(
                    _attributes,
                    _modifiers,
                    _identifier.As("name"),
                    _parameterList,
                    constructorInitializer,
                    Choice(_braceBlock, CreateExpressionBody(), Token.Character(';'))),
                AstNodeType.Constructor,
                "Constructor");
        }

        private GrammarRule BuildDestructorRule() => WithChildren(
            Sequence(
                _attributes,
                _modifiers,
                Token.Character('~'),
                _identifier.As("name"),
                _parameterList,
                _braceBlock),
            AstNodeType.Destructor,
            "Destructor");

        private GrammarRule BuildPropertyRule()
        {
            var accessor = Sequence(
                ZeroOrMore(_bracketBlock),
                _modifiers,
                Choice(
                    Token.Exact(TokenKind.KeywordGet),
                    Token.Exact(TokenKind.KeywordSet),
                    Token.Exact(TokenKind.KeywordInit)),
                Choice(_braceBlock, CreateExpressionBody(), Token.Character(';')));

            var accessorList = Between(
                Token.Character('{'),
                ZeroOrMore(Choice(
                    accessor,
                    Sequence(Not(Token.Character('}')), Token.AnyToken()))),
                Token.Character('}'));

            var propertyInitializer = Optional(Sequence(
                Token.Character('='),
                ZeroOrMore(Sequence(Not(Token.Character(';')), Token.AnyToken())),
                Token.Character(';')));

            return WithChildren(
                Sequence(
                    _attributes,
                    _modifiers,
                    _type,
                    _identifier.As("name"),
                    Choice(
                        Sequence(accessorList, propertyInitializer),
                        CreateExpressionBody())),
                AstNodeType.Property,
                "Property");
        }

        private GrammarRule BuildFieldRule()
        {
            var fieldDeclarator = Sequence(
                _identifier.As("name"),
                Optional(Sequence(
                    Token.Character('='),
                    ZeroOrMore(Sequence(
                        Not(Choice(Token.Character(','), Token.Character(';'))),
                        Token.AnyToken())))));

            return WithChildren(
                Sequence(
                    _attributes,
                    _modifiers,
                    _type,
                    SeparatedList(fieldDeclarator, Token.Character(',')),
                    Token.Character(';')),
                AstNodeType.Field,
                "Field");
        }

        private GrammarRule BuildEventRule() => WithChildren(
            Sequence(
                _attributes,
                _modifiers,
                Token.Exact(TokenKind.KeywordEvent),
                _type,
                _identifier.As("name"),
                Choice(Token.Character(';'), _braceBlock)),
            AstNodeType.Event,
            "Event");

        private GrammarRule BuildDelegateRule() => WithChildren(
            Sequence(
                _attributes,
                _modifiers,
                Token.Exact(TokenKind.KeywordDelegate),
                _type,
                _identifier.As("name"),
                Optional(_genericParameterList),
                _parameterList,
                _whereClauses,
                Token.Character(';')),
            AstNodeType.Delegate,
            "Delegate");

        private static GrammarRule CreateExpressionBody() => Sequence(
            Token.Character('='),
            Token.Character('>'),
            ZeroOrMore(Sequence(Not(Token.Character(';')), Token.AnyToken())),
            Token.Character(';'));
    }
}
