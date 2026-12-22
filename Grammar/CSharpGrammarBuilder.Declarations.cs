using AioMcp.Plugins.CodeIntelligence.Sdk.Grammar;
using AioMcp.Plugins.CodeIntelligence.Sdk.Tokenisation;
using static AioMcp.Plugins.CodeIntelligence.Sdk.Grammar.Grammar;

namespace AioMcp.Plugins.CodeIntelligence.CSharp
{
    internal sealed partial class CSharpGrammarBuilder
    {
        private void BuildTypeDeclarationRules()
        {
            _memberReference = Recursive(() => _memberDeclaration);
            var typeBody = Between(
                Token.Character('{'),
                ZeroOrMore(_memberReference),
                Token.Character('}'));

            _typeDeclarations = Choice(
                BuildClassRule(typeBody),
                BuildInterfaceRule(typeBody),
                BuildStructRule(typeBody),
                BuildRecordRule(typeBody),
                BuildEnumRule(),
                _memberRules.Delegate);

            _memberDeclaration = Choice(
                _typeDeclarations,
                _memberRules.Method,
                _memberRules.Constructor,
                _memberRules.Destructor,
                _memberRules.Property,
                _memberRules.Event,
                _memberRules.Field,
                Sequence(Not(Token.Character('}')), Token.AnyToken()));
        }

        private GrammarRule BuildClassRule(GrammarRule typeBody) => WithChildren(
            Sequence(
                _attributes,
                _modifiers,
                Token.Exact(TokenKind.KeywordClass),
                _identifier.As("name"),
                Optional(_genericParameterList),
                Optional(_baseList),
                _whereClauses,
                typeBody),
            AstNodeType.Class,
            "Class");

        private GrammarRule BuildInterfaceRule(GrammarRule typeBody) => WithChildren(
            Sequence(
                _attributes,
                _modifiers,
                Token.Exact(TokenKind.KeywordInterface),
                _identifier.As("name"),
                Optional(_genericParameterList),
                Optional(_baseList),
                _whereClauses,
                typeBody),
            AstNodeType.Interface,
            "Interface");

        private GrammarRule BuildStructRule(GrammarRule typeBody) => WithChildren(
            Sequence(
                _attributes,
                _modifiers,
                Token.Exact(TokenKind.KeywordStruct),
                _identifier.As("name"),
                Optional(_genericParameterList),
                Optional(_baseList),
                _whereClauses,
                typeBody),
            AstNodeType.Struct,
            "Struct");

        private GrammarRule BuildRecordRule(GrammarRule typeBody) => WithChildren(
            Sequence(
                _attributes,
                _modifiers,
                Token.Exact(TokenKind.KeywordRecord),
                Optional(Choice(Token.Exact(TokenKind.KeywordClass), Token.Exact(TokenKind.KeywordStruct))),
                _identifier.As("name"),
                Optional(_genericParameterList),
                Optional(_parameterList),
                Optional(_baseList),
                _whereClauses,
                Choice(typeBody, Token.Character(';'))),
            AstNodeType.Record,
            "Record");

        private GrammarRule BuildEnumRule() => WithChildren(
            Sequence(
                _attributes,
                _modifiers,
                Token.Exact(TokenKind.KeywordEnum),
                _identifier.As("name"),
                Optional(Sequence(Token.Character(':'), _type)),
                _braceBlock),
            AstNodeType.Enum,
            "Enum");

    }
}
