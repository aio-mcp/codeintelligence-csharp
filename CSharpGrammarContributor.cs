using System.Collections.Generic;
using AioMcp.Plugins.CodeIntelligence.Sdk.Grammar;
using AioMcp.Plugins.CodeIntelligence.Sdk.Tokenisation;
using static AioMcp.Plugins.CodeIntelligence.Sdk.Grammar.Grammar;

namespace AioMcp.Plugins.CodeIntelligence.CSharp
{
    /// <summary>
    /// Declarative C# grammar covering namespaces, using directives, types, methods, constructors,
    /// properties, fields, events, delegates, records, enums, attributes and parameters.
    /// </summary>
    public sealed class CSharpGrammarContributor : IGrammarContributor
    {
        /// <summary>Registers the C# root document grammar with the grammar engine.</summary>
        /// <param name="engine">The system-provided grammar rule engine.</param>
        public void RegisterGrammar(IGrammarEngine engine)
        {
            var identifier = Token.Exact(TokenKind.Identifier);
            var attributes = ZeroOrMore(RecursiveBracket());
            var modifier = Choice(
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
            var modifiers = ZeroOrMore(modifier);

            GrammarRule genericArguments = null!;
            var typeAtom = Choice(
                Token.Exact(TokenKind.KeywordType),
                Token.Exact(TokenKind.KeywordVoid),
                identifier);
            var type = Recursive(() => Sequence(
                typeAtom,
                ZeroOrMore(Choice(
                    Sequence(Token.Character('.'), typeAtom),
                    genericArguments,
                    Sequence(Token.Character('['), ZeroOrMore(Token.Character(',')), Token.Character(']')),
                    Token.Character('?'),
                    Token.Character('*')))));
            genericArguments = Between(
                Token.Character('<'),
                SeparatedList(type, Token.Character(','), requireOne: true),
                Token.Character('>'));

            var qualifiedName = Sequence(identifier, ZeroOrMore(Sequence(Token.Character('.'), identifier)));
            var bracketBlock = RecursiveBracket();
            var braceBlock = RecursiveBrace();
            var angleBlock = RecursiveAngle();
            var genericParameterList = angleBlock;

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
            var parameter = Sequence(
                    ZeroOrMore(bracketBlock),
                    ZeroOrMore(parameterModifier),
                    type,
                    identifier.As("name"),
                    Optional(defaultParameterValue))
                .Node(AstNodeType.Parameter, "Parameter", (context, fields) => new AstNode(
                    "Parameter",
                    context.Start,
                    context.End,
                    fields: fields,
                    nodeType: AstNodeType.Parameter));
            var parameterList = Between(
                Token.Character('('),
                SeparatedList(parameter, Token.Character(',')),
                Token.Character(')'));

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
            var whereClauses = ZeroOrMore(whereClause);
            var baseList = Sequence(
                Token.Character(':'),
                OneOrMore(Sequence(
                    Not(Choice(Token.Character('{'), Token.Character(';'), Token.Exact(TokenKind.KeywordWhere))),
                    Token.AnyToken())));

            var methodBody = Choice(braceBlock, expressionBody, Token.Character(';'));
            var method = Sequence(
                    attributes,
                    modifiers,
                    type,
                    identifier.As("name"),
                    Optional(genericParameterList),
                    parameterList,
                    whereClauses,
                    methodBody)
                .Node(AstNodeType.Method, "Method", (context, fields) => new AstNode(
                    "Method",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Method));

            var constructorInitializer = Optional(Sequence(
                Token.Character(':'),
                Choice(Token.Exact(TokenKind.KeywordBase), Token.Exact(TokenKind.KeywordThis)),
                parameterList));
            var constructor = Sequence(
                    attributes,
                    modifiers,
                    identifier.As("name"),
                    parameterList,
                    constructorInitializer,
                    Choice(braceBlock, expressionBody, Token.Character(';')))
                .Node(AstNodeType.Constructor, "Constructor", (context, fields) => new AstNode(
                    "Constructor",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Constructor));

            var destructor = Sequence(
                    attributes,
                    modifiers,
                    Token.Character('~'),
                    identifier.As("name"),
                    parameterList,
                    braceBlock)
                .Node(AstNodeType.Destructor, "Destructor", (context, fields) => new AstNode(
                    "Destructor",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Destructor));

            var accessor = Sequence(
                ZeroOrMore(bracketBlock),
                modifiers,
                Choice(
                    Token.Exact(TokenKind.KeywordGet),
                    Token.Exact(TokenKind.KeywordSet),
                    Token.Exact(TokenKind.KeywordInit)),
                Choice(braceBlock, expressionBody, Token.Character(';')));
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
            var property = Sequence(
                    attributes,
                    modifiers,
                    type,
                    identifier.As("name"),
                    Choice(
                        Sequence(accessorList, propertyInitializer),
                        expressionBody))
                .Node(AstNodeType.Property, "Property", (context, fields) => new AstNode(
                    "Property",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Property));

            var fieldDeclarator = Sequence(
                identifier.As("name"),
                Optional(Sequence(
                    Token.Character('='),
                    ZeroOrMore(Sequence(
                        Not(Choice(Token.Character(','), Token.Character(';'))),
                        Token.AnyToken())))));
            var field = Sequence(
                    attributes,
                    modifiers,
                    type,
                    SeparatedList(fieldDeclarator, Token.Character(',')),
                    Token.Character(';'))
                .Node(AstNodeType.Field, "Field", (context, fields) => new AstNode(
                    "Field",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Field));

            var eventRule = Sequence(
                    attributes,
                    modifiers,
                    Token.Exact(TokenKind.KeywordEvent),
                    type,
                    identifier.As("name"),
                    Choice(Token.Character(';'), braceBlock))
                .Node(AstNodeType.Event, "Event", (context, fields) => new AstNode(
                    "Event",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Event));

            var delegateRule = Sequence(
                    attributes,
                    modifiers,
                    Token.Exact(TokenKind.KeywordDelegate),
                    type,
                    identifier.As("name"),
                    Optional(genericParameterList),
                    parameterList,
                    whereClauses,
                    Token.Character(';'))
                .Node(AstNodeType.Delegate, "Delegate", (context, fields) => new AstNode(
                    "Delegate",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Delegate));

            GrammarRule memberDeclaration = null!;
            var memberReference = Recursive(() => memberDeclaration);
            var typeBody = Between(
                Token.Character('{'),
                ZeroOrMore(memberReference),
                Token.Character('}'));

            var classRule = Sequence(
                    attributes,
                    modifiers,
                    Token.Exact(TokenKind.KeywordClass),
                    identifier.As("name"),
                    Optional(genericParameterList),
                    Optional(baseList),
                    whereClauses,
                    typeBody)
                .Node(AstNodeType.Class, "Class", (context, fields) => new AstNode(
                    "Class",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Class));

            var interfaceRule = Sequence(
                    attributes,
                    modifiers,
                    Token.Exact(TokenKind.KeywordInterface),
                    identifier.As("name"),
                    Optional(genericParameterList),
                    Optional(baseList),
                    whereClauses,
                    typeBody)
                .Node(AstNodeType.Interface, "Interface", (context, fields) => new AstNode(
                    "Interface",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Interface));

            var structRule = Sequence(
                    attributes,
                    modifiers,
                    Token.Exact(TokenKind.KeywordStruct),
                    identifier.As("name"),
                    Optional(genericParameterList),
                    Optional(baseList),
                    whereClauses,
                    typeBody)
                .Node(AstNodeType.Struct, "Struct", (context, fields) => new AstNode(
                    "Struct",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Struct));

            var recordRule = Sequence(
                    attributes,
                    modifiers,
                    Token.Exact(TokenKind.KeywordRecord),
                    Optional(Choice(Token.Exact(TokenKind.KeywordClass), Token.Exact(TokenKind.KeywordStruct))),
                    identifier.As("name"),
                    Optional(genericParameterList),
                    Optional(parameterList),
                    Optional(baseList),
                    whereClauses,
                    Choice(typeBody, Token.Character(';')))
                .Node(AstNodeType.Record, "Record", (context, fields) => new AstNode(
                    "Record",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Record));

            var enumRule = Sequence(
                    attributes,
                    modifiers,
                    Token.Exact(TokenKind.KeywordEnum),
                    identifier.As("name"),
                    Optional(Sequence(Token.Character(':'), type)),
                    braceBlock)
                .Node(AstNodeType.Enum, "Enum", (context, fields) => new AstNode(
                    "Enum",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Enum));

            GrammarRule topLevel = null!;
            var topLevelReference = Recursive(() => topLevel);
            var namespaceBody = Between(
                Token.Character('{'),
                ZeroOrMore(topLevelReference),
                Token.Character('}'));
            var usingDirective = Sequence(
                Optional(Token.Exact(TokenKind.Keyword)),
                Token.Exact(TokenKind.KeywordUsing),
                ZeroOrMore(Sequence(Not(Token.Character(';')), Token.AnyToken())),
                Token.Character(';'));

            var namespaceRule = Sequence(
                    Token.Exact(TokenKind.KeywordNamespace),
                    qualifiedName.As("name"),
                    Choice(
                        namespaceBody,
                        Sequence(Token.Character(';'), ZeroOrMore(topLevelReference))))
                .Node(AstNodeType.Namespace, "Namespace", (context, fields) => new AstNode(
                    "Namespace",
                    context.Start,
                    context.End,
                    children: context.Children,
                    fields: fields,
                    nodeType: AstNodeType.Namespace));

            var typeDeclaration = Choice(
                classRule,
                interfaceRule,
                structRule,
                recordRule,
                enumRule,
                delegateRule);

            memberDeclaration = Choice(
                typeDeclaration,
                method,
                constructor,
                destructor,
                property,
                eventRule,
                field,
                Sequence(Not(Token.Character('}')), Token.AnyToken()));

            topLevel = Choice(
                usingDirective,
                namespaceRule,
                typeDeclaration,
                Token.AnyToken());

            var document = ZeroOrMore(topLevel)
                .Node(AstNodeType.Document, "Document", (context, fields) => new AstNode(
                    "Document",
                    context.Start,
                    context.End,
                    children: context.Children,
                    nodeType: AstNodeType.Document));

            engine.Register(document);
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

    }
}
