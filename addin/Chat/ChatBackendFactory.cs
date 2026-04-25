using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Construye el backend activo según la configuración elegida en la UI.
/// Centraliza la creación para que el ViewModel pueda cambiar de modelo
/// sin conocer detalles de API, CLI o dispatcher de Revit.
/// </summary>
public sealed class ChatBackendFactory
{
    private readonly CommandDispatcher _dispatcher;

    public ChatBackendFactory(CommandDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    /// <summary>Crea el backend correspondiente al proveedor configurado.</summary>
    public IChatBackend? Create(ChatConfig config)
    {
        if (!config.IsValid) return null;

        return config.Provider switch
        {
            ChatProvider.ClaudeCli => new ClaudeCliClient(config.ClaudeExePath, SystemPrompts.Cli, config.Model),
            ChatProvider.OpenAiCodex => new CodexCliClient(config.CodexExePath, SystemPrompts.Cli, config.Model),
            ChatProvider.Anthropic => BuildAnthropic(config),
            ChatProvider.OpenAiApi => BuildOpenAi(config),
            _ => null
        };
    }

    /// <summary>Construye el flujo API de Anthropic con tools de Revit.</summary>
    private IChatBackend BuildAnthropic(ChatConfig config)
    {
        var catalog = ToolCatalog.Load();
        var client = new AnthropicClient(config);
        return new ChatOrchestrator(client, _dispatcher, catalog);
    }

    /// <summary>Construye el flujo API de OpenAI con function calling.</summary>
    private IChatBackend BuildOpenAi(ChatConfig config)
    {
        var catalog = ToolCatalog.Load();
        var client = new OpenAiClient(config);
        return new OpenAiChatOrchestrator(client, _dispatcher, catalog);
    }
}
