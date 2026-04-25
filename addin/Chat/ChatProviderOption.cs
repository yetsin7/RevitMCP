namespace RevitMcp.AddIn.Chat;

/// <summary>Opción visible en el selector de proveedor/modelo.</summary>
public sealed record ChatProviderOption(ChatProvider Provider, string DisplayName, bool RequiresApiKey)
{
    public static IReadOnlyList<ChatProviderOption> All { get; } =
    [
        new(ChatProvider.ClaudeCli, "Claude suscripción", false),
        new(ChatProvider.Anthropic, "Claude API", true),
        new(ChatProvider.OpenAiCodex, "OpenAI Codex (laptop)", false),
        new(ChatProvider.OpenAiApi, "OpenAI API", true)
    ];

    /// <summary>Devuelve modelos sugeridos por proveedor.</summary>
    public static IReadOnlyList<string> ModelsFor(ChatProvider provider, CodexSessionInfo? codexSession = null) => provider switch
    {
        ChatProvider.OpenAiApi => ["gpt-5", "gpt-4.5", "gpt-4o"],
        ChatProvider.OpenAiCodex => CodexModelCatalog.GetVisibleModels(codexSession),
        _ => ["claude-sonnet-4-6", "claude-opus-4-1", "claude-haiku-4-5"]
    };

    /// <summary>Devuelve el modelo predeterminado de un proveedor.</summary>
    public static string DefaultModel(ChatProvider provider, CodexSessionInfo? codexSession = null) =>
        ModelsFor(provider, codexSession).First();

    /// <summary>Evita que el selector muestre el ToString() crudo del record.</summary>
    public override string ToString() => DisplayName;
}
