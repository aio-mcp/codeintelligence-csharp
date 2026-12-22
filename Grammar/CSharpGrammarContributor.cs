using AioMcp.Plugins.CodeIntelligence.Sdk.Grammar;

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
            new CSharpGrammarBuilder(engine).RegisterDocument();
        }
    }
}
