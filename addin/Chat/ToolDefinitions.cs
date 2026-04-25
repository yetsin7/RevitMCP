using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Define las herramientas que se exponen al modelo. Bajo el patrón
/// search + execute solo hay DOS:
/// <c>search_tools</c> (descubre el catálogo) y <c>execute_tool</c>
/// (corre una herramienta). El modelo no ve las 51 tools — las consulta
/// dinámicamente. Esto evita context overload y hace al sistema escalable
/// a miles de tools sin penalizar tokens.
/// </summary>
public static class ToolDefinitions
{
    /// <summary>Construye la lista de tools (solo 2) lista para enviar a la API.</summary>
    public static JsonElement BuildJsonArray()
    {
        var json = JsonSerializer.Serialize(All);
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    public static readonly object[] All =
    {
        new
        {
            name = "search_tools",
            description =
                "Busca herramientas disponibles que coincidan con una consulta en lenguaje natural. " +
                "Devuelve hasta 5 candidatos con su nombre, descripción y JSON Schema de parámetros. " +
                "Úsala SIEMPRE antes de execute_tool para descubrir qué tool aplica al objetivo del usuario " +
                "y qué argumentos necesita. Ejemplos de query: 'create wall', 'borrar elemento', 'crear puerta'.",
            input_schema = new
            {
                type = "object",
                properties = new Dictionary<string, object>
                {
                    ["query"] = new Dictionary<string, object>
                    {
                        ["type"] = "string",
                        ["description"] = "Consulta en lenguaje natural (es o en). Ej: 'crear muro', 'mover elemento'."
                    },
                    ["max_results"] = new Dictionary<string, object>
                    {
                        ["type"] = "integer",
                        ["description"] = "Cantidad máxima de resultados (default 5)."
                    }
                },
                required = new[] { "query" }
            }
        },
        new
        {
            name = "execute_tool",
            description =
                "Ejecuta una herramienta de Revit por nombre. SOLO usar nombres devueltos por search_tools — " +
                "nunca inventes nombres. Pasa los argumentos siguiendo el JSON Schema que devolvió search_tools. " +
                "Devuelve el resultado de la operación o un objeto con {ok:false, error:'...'} si falló.",
            input_schema = new
            {
                type = "object",
                properties = new Dictionary<string, object>
                {
                    ["name"] = new Dictionary<string, object>
                    {
                        ["type"] = "string",
                        ["description"] = "Nombre exacto de la herramienta (devuelto previamente por search_tools)."
                    },
                    ["args"] = new Dictionary<string, object>
                    {
                        ["type"] = "object",
                        ["description"] = "Argumentos para la herramienta, según su input_schema."
                    }
                },
                required = new[] { "name", "args" }
            }
        }
    };
}
