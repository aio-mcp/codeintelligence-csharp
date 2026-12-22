using AIO.Sdk;

namespace AioMcp.Plugins.CodeIntelligence.CSharp
{
    /// <summary>
    /// AIO MCP plugin entry point for the C# language module. The module's syntax, grammar and
    /// file-extension contributors are discovered by AIO Code Intelligence from this assembly.
    /// </summary>
    public sealed class CSharpPlugin : IAioPlugin
    {
        /// <summary>
        /// Registers any plugin-level contributions. C# language contributions are registered
        /// automatically by AIO Code Intelligence when this assembly is loaded.
        /// </summary>
        /// <param name="builder">The host plugin builder.</param>
        public void Configure(IPluginBuilder builder)
        {
        }
    }
}
