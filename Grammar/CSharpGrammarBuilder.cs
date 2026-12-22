using AioMcp.Plugins.CodeIntelligence.Sdk.Grammar;
using AioMcp.Plugins.CodeIntelligence.Sdk.Tokenisation;
using static AioMcp.Plugins.CodeIntelligence.Sdk.Grammar.Grammar;

namespace AioMcp.Plugins.CodeIntelligence.CSharp
{
    /// <summary>
    /// Builds the declarative C# document grammar in named stages so each rule can be read
    /// independently. Shared rules are initialized once and reused by the member, declaration and
    /// namespace stages.
    /// </summary>
    internal sealed partial class CSharpGrammarBuilder
    {
        private readonly IGrammarEngine _engine;

        private GrammarRule _identifier = null!;
        private GrammarRule _qualifiedName = null!;
        private GrammarRule _attributes = null!;
        private GrammarRule _modifiers = null!;
        private GrammarRule _genericArguments = null!;
        private GrammarRule _type = null!;
        private GrammarRule _genericParameterList = null!;
        private GrammarRule _parameter = null!;
        private GrammarRule _parameterList = null!;
        private GrammarRule _bracketBlock = null!;
        private GrammarRule _braceBlock = null!;
        private GrammarRule _angleBlock = null!;
        private GrammarRule _whereClauses = null!;
        private GrammarRule _baseList = null!;
        private GrammarRule _methodBody = null!;
        private GrammarRule _memberReference = null!;
        private GrammarRule _memberDeclaration = null!;
        private MemberRules _memberRules = null!;
        private GrammarRule _typeDeclarations = null!;
        private GrammarRule _topLevelReference = null!;
        private GrammarRule _topLevel = null!;

        internal CSharpGrammarBuilder(IGrammarEngine engine)
        {
            _engine = engine;
        }

        internal void RegisterDocument()
        {
            BuildSharedRules();
            BuildMemberRules();
            BuildTypeDeclarationRules();
            BuildTopLevelRules();

            var document = ZeroOrMore(_topLevel)
                .Node(AstNodeType.Document, "Document", (context, fields) => new AstNode(
                    "Document",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Document));

            _engine.Register(document);
        }

        private void BuildSharedRules()
        {
            _identifier = Token.Exact(TokenKind.Identifier);
            _attributes = ZeroOrMore(RecursiveBracket());

            _modifiers = ZeroOrMore(CreateModifier());
            BuildTypeRule();
            BuildBlockRules();

            _qualifiedName = Sequence(_identifier, ZeroOrMore(Sequence(Token.Character('.'), _identifier)));
            BuildParameterRules();
            BuildMethodSignatureRules();
        }

        private static GrammarRule CreateModifier() => Choice(
            Token.Exact(TokenKind.KeywordPublic),
            Token.Exact(TokenKind.KeywordPrivate),
            Token.Exact(TokenKind.KeywordProtected),
            Token.Exact(TokenKind.KeywordInternal),
            Token.Exact(TokenKind.KeywordStatic),
            Token.Exact(TokenKind.KeywordAbstract),
            Token.Exact(TokenKind.KeywordVirtual),
            Token.Exact(TokenKind.KeywordOverride),
            Token.Exact(TokenKind.KeywordSealed),
            Token.Exact(TokenKind.KeywordReadonly),
            Token.Exact(TokenKind.KeywordConst),
            Token.Exact(TokenKind.KeywordExtern),
            Token.Exact(TokenKind.KeywordPartial),
            Token.Exact(TokenKind.KeywordAsync),
            Token.Exact(TokenKind.KeywordUnsafe),
            Token.Exact(TokenKind.KeywordVolatile),
            Token.Exact(TokenKind.KeywordImplicit),
            Token.Exact(TokenKind.KeywordExplicit),
            Token.Exact(TokenKind.KeywordNew),
            Token.Exact(TokenKind.KeywordRef),
            Token.Exact(TokenKind.Keyword));

        private void BuildTypeRule()
        {
            var typeAtom = Choice(
                Token.Exact(TokenKind.KeywordType),
                Token.Exact(TokenKind.KeywordVoid),
                _identifier);

            _type = Recursive(() => Sequence(
                typeAtom,
                ZeroOrMore(Choice(
                    Sequence(Token.Character('.'), typeAtom),
                    _genericArguments,
                    Sequence(Token.Character('['), ZeroOrMore(Token.Character(',')), Token.Character(']')),
                    Token.Character('?'),
                    Token.Character('*')))));

            _genericArguments = Between(
                Token.Character('<'),
                SeparatedList(_type, Token.Character(','), requireOne: true),
                Token.Character('>'));
        }

        private void BuildBlockRules()
        {
            _bracketBlock = RecursiveBracket();
            _braceBlock = RecursiveBrace();
            _angleBlock = RecursiveAngle();
            _genericParameterList = _angleBlock;
        }

        private void BuildParameterRules()
        {
            var parameterModifier = Choice(
                Token.Exact(TokenKind.KeywordRef),
                Token.Exact(TokenKind.KeywordIn),
                Token.Exact(TokenKind.KeywordOut),
                Token.Exact(TokenKind.KeywordThis),
                Token.Exact(TokenKind.Keyword));

            var defaultParameterValue = Sequence(
                Token.Character('='),
                ZeroOrMore(Sequence(
                    Not(Choice(Token.Character(','), Token.Character(')'))),
                    Token.AnyToken())));

            _parameter = Sequence(
                    ZeroOrMore(_bracketBlock),
                    ZeroOrMore(parameterModifier),
                    _type,
                    _identifier.As("name"),
                    Optional(defaultParameterValue))
                .Node(AstNodeType.Parameter, "Parameter", (context, fields) => new AstNode(
                    "Parameter",
                    context.Start,
                    context.End,
                    fields: fields,
                    nodeType: AstNodeType.Parameter));

            _parameterList = Between(
                Token.Character('('),
                SeparatedList(_parameter, Token.Character(',')),
                Token.Character(')'));
        }

        private void BuildMethodSignatureRules()
        {
            var expressionBody = Sequence(
                Token.Character('='),
                Token.Character('>'),
                ZeroOrMore(Sequence(Not(Token.Character(';')), Token.AnyToken())),
                Token.Character(';'));

            var whereClause = Sequence(
                Token.Exact(TokenKind.KeywordWhere),
                ZeroOrMore(Sequence(
                    Not(Choice(Token.Character('{'), Token.Character('='), Token.Character(';'))),
                    Token.AnyToken())));
            _whereClauses = ZeroOrMore(whereClause);

            _baseList = Sequence(
                Token.Character(':'),
                OneOrMore(Sequence(
                    Not(Choice(Token.Character('{'), Token.Character(';'), Token.Exact(TokenKind.KeywordWhere))),
                    Token.AnyToken())));

            _methodBody = Choice(_braceBlock, expressionBody, Token.Character(';'));
        }

        private static GrammarRule RecursiveBracket()
        {
            GrammarRule block = null!;
            block = Recursive(() => Between(
                Token.Character('['),
                ZeroOrMore(Choice(
                    block,
                    Sequence(Not(Token.Character(']')), Token.AnyToken()))),
                Token.Character(']')));
            return block;
        }

        private static GrammarRule RecursiveBrace()
        {
            GrammarRule block = null!;
            block = Recursive(() => Between(
                Token.Character('{'),
                ZeroOrMore(Choice(
                    block,
                    Sequence(Not(Token.Character('}')), Token.AnyToken()))),
                Token.Character('}')));
            return block;
        }

        private static GrammarRule RecursiveAngle()
        {
            GrammarRule block = null!;
            block = Recursive(() => Between(
                Token.Character('<'),
                ZeroOrMore(Choice(
                    block,
                    Sequence(Not(Token.Character('>')), Token.AnyToken()))),
                Token.Character('>')));
            return block;
        }

        private static GrammarRule WithChildren(GrammarRule rule, AstNodeType nodeType, string kind) =>
            rule.Node(nodeType, kind, (context, fields) => new AstNode(
                kind,
                context.Start,
                context.End,
                children: context.Children,
                fields: fields,
                nodeType: nodeType));
    }
}
