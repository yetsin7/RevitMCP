using System.IO;
using System.Reflection;
using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Carga el catálogo único de herramientas (<c>tools_catalog.json</c>
/// embebido en la DLL) y ofrece búsqueda por palabras clave. Es el
/// corazón de la arquitectura search + execute: en vez de exponer las 51
/// tools al modelo, solo le exponemos <c>search_tools</c> y
/// <c>execute_tool</c>; el modelo descubre lo que necesita on-demand.
/// </summary>
public sealed class ToolCatalog
{
    private const string ResourceName = "RevitMcp.AddIn.Resources.tools_catalog.json";
    private const int DefaultMaxResults = 5;

    private readonly List<ToolEntry> _tools;

    private ToolCatalog(List<ToolEntry> tools) => _tools = tools;

    /// <summary>Carga el catálogo desde el recurso embebido.</summary>
    public static ToolCatalog Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource not found: {ResourceName}");
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();

        using var doc = JsonDocument.Parse(json);
        var tools = new List<ToolEntry>();
        foreach (var t in doc.RootElement.GetProperty("tools").EnumerateArray())
        {
            tools.Add(new ToolEntry
            {
                Name = t.GetProperty("name").GetString() ?? string.Empty,
                Description = t.GetProperty("description").GetString() ?? string.Empty,
                Category = t.GetProperty("category").GetString() ?? string.Empty,
                Risk = t.TryGetProperty("risk", out var r) ? r.GetString() ?? "medium" : "medium",
                Tags = t.GetProperty("tags").EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray(),
                InputSchema = t.GetProperty("input_schema").Clone()
            });
        }
        return new ToolCatalog(tools);
    }

    /// <summary>Total de herramientas cargadas.</summary>
    public int Count => _tools.Count;

    /// <summary>Resuelve una herramienta por nombre exacto (case-insensitive).</summary>
    public ToolEntry? GetByName(string name) =>
        _tools.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Busca herramientas que coincidan con la consulta. Tokeniza la query,
    /// puntúa cada tool por matches en (nombre × 3) + (tags × 2) +
    /// (descripción × 1) + (categoría × 1) y devuelve los <c>maxResults</c>
    /// con mayor puntaje.
    /// </summary>
    public IReadOnlyList<ToolEntry> Search(string query, int maxResults = DefaultMaxResults)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return _tools.Take(maxResults).ToList();
        }

        var tokens = query.ToLowerInvariant().Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        var scored = _tools
            .Select(t => new { Tool = t, Score = ScoreTool(t, tokens) })
            .Where(s => s.Score > 0)
            .OrderByDescending(s => s.Score)
            .Take(maxResults)
            .Select(s => s.Tool)
            .ToList();
        return scored;
    }

    /// <summary>Calcula el puntaje agregado de una tool contra los tokens de la query.</summary>
    private static int ScoreTool(ToolEntry tool, string[] tokens)
    {
        var name = tool.Name.ToLowerInvariant();
        var category = tool.Category.ToLowerInvariant();
        var description = tool.Description.ToLowerInvariant();
        var tagsLower = tool.Tags.Select(t => t.ToLowerInvariant()).ToArray();

        var score = 0;
        foreach (var token in tokens)
        {
            if (name.Contains(token)) score += 3;
            if (tagsLower.Any(t => t.Contains(token))) score += 2;
            if (description.Contains(token)) score += 1;
            if (category.Contains(token)) score += 1;
        }
        return score;
    }
}

/// <summary>Entrada del catálogo: una herramienta con su esquema y metadata.</summary>
public sealed class ToolEntry
{
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;

    /// <summary>Nivel de riesgo: "low" (lectura), "medium" (crear), "high" (modificar/borrar).</summary>
    public string Risk { get; init; } = "medium";

    public string[] Tags { get; init; } = Array.Empty<string>();
    public JsonElement InputSchema { get; init; }
}
