using System.Text.Json;

namespace RevitMcp.AddIn.Chat;

/// <summary>
/// Definiciones de las herramientas que el orquestador expone a Claude.
/// Mapean 1:1 con comandos registrados en <c>CommandRegistry</c>.
/// El esquema usa el formato JSON Schema esperado por la API de Anthropic.
///
/// Para esta primera fase exponemos un subconjunto de alto valor (15 tools).
/// La idea: agregar el resto progresivamente o, en una refactorización
/// posterior, derivar el esquema desde cada <c>IRevitCommand</c>.
/// </summary>
public static class ToolDefinitions
{
    /// <summary>Construye la lista completa lista para enviar a la API.</summary>
    public static JsonElement BuildJsonArray()
    {
        var json = JsonSerializer.Serialize(All);
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    public static readonly object[] All =
    {
        Tool("ping", "Verifica que Revit y el add-in están respondiendo. Devuelve la versión y el documento activo.",
            new(), Array.Empty<string>()),

        Tool("list_levels", "Lista los niveles del documento activo, ordenados por elevación.",
            new(), Array.Empty<string>()),

        Tool("list_views", "Lista las vistas del proyecto. Filtro opcional por tipo (FloorPlan, Section, ThreeD, etc.).",
            new() { ["view_type"] = StringProp("Tipo opcional para filtrar.") },
            Array.Empty<string>()),

        Tool("get_element_by_id", "Devuelve metadata básica de un elemento por su ElementId.",
            new() { ["element_id"] = NumberProp("ElementId numérico.") },
            new[] { "element_id" }),

        Tool("get_elements_by_category", "Lista todos los elementos de una categoría (ej. 'Walls', 'Doors').",
            new() { ["category"] = StringProp("Nombre exacto de la categoría en Revit.") },
            new[] { "category" }),

        Tool("list_family_types", "Lista los tipos de familia cargados, opcionalmente por categoría.",
            new() { ["category"] = StringProp("Categoría opcional (ej. 'Doors').") },
            Array.Empty<string>()),

        Tool("delete_element", "Borra un elemento por su ElementId.",
            new() { ["element_id"] = NumberProp("ElementId a borrar.") },
            new[] { "element_id" }),

        Tool("move_element", "Mueve un elemento por un vector (dx, dy, dz) en milímetros.",
            new()
            {
                ["element_id"] = NumberProp("ElementId."),
                ["dx_mm"] = NumberProp("Desplazamiento X en mm."),
                ["dy_mm"] = NumberProp("Desplazamiento Y en mm."),
                ["dz_mm"] = NumberProp("Desplazamiento Z en mm (opcional, default 0).")
            },
            new[] { "element_id", "dx_mm", "dy_mm" }),

        Tool("create_wall", "Crea un muro recto entre dos puntos en milímetros, sobre un nivel.",
            new()
            {
                ["x1"] = NumberProp("X inicial en mm."),
                ["y1"] = NumberProp("Y inicial en mm."),
                ["x2"] = NumberProp("X final en mm."),
                ["y2"] = NumberProp("Y final en mm."),
                ["height_mm"] = NumberProp("Altura del muro en mm (default 3000)."),
                ["level_name"] = StringProp("Nivel; default = más bajo.")
            },
            new[] { "x1", "y1", "x2", "y2" }),

        Tool("create_wall_chain", "Crea una cadena de muros conectados a partir de una lista de puntos.",
            new()
            {
                ["points"] = ArrayProp(new() { ["type"] = "object",
                    ["properties"] = new Dictionary<string, object> {
                        ["x_mm"] = NumberProp("X en mm."), ["y_mm"] = NumberProp("Y en mm.") },
                    ["required"] = new[] { "x_mm", "y_mm" } }, "Lista de puntos."),
                ["height_mm"] = NumberProp("Altura en mm (default 3000)."),
                ["closed"] = BoolProp("Cerrar la cadena."),
                ["level_name"] = StringProp("Nivel.")
            },
            new[] { "points" }),

        Tool("create_rectangular_room_walls", "Crea los 4 muros de una habitación rectangular.",
            new()
            {
                ["x_mm"] = NumberProp("X esquina inferior izquierda."),
                ["y_mm"] = NumberProp("Y esquina inferior izquierda."),
                ["width_mm"] = NumberProp("Ancho."),
                ["depth_mm"] = NumberProp("Profundidad."),
                ["height_mm"] = NumberProp("Altura (default 3000)."),
                ["level_name"] = StringProp("Nivel.")
            },
            new[] { "x_mm", "y_mm", "width_mm", "depth_mm" }),

        Tool("create_room", "Crea una habitación en un punto del nivel.",
            new()
            {
                ["x_mm"] = NumberProp("X."),
                ["y_mm"] = NumberProp("Y."),
                ["level_name"] = StringProp("Nivel."),
                ["name"] = StringProp("Nombre opcional."),
                ["number"] = StringProp("Número opcional.")
            },
            new[] { "x_mm", "y_mm" }),

        Tool("auto_create_rooms_from_walls", "Detecta regiones cerradas por muros y crea habitaciones automáticas.",
            new() { ["level_name"] = StringProp("Nivel.") },
            Array.Empty<string>()),

        Tool("place_door", "Coloca una puerta en un muro existente.",
            new()
            {
                ["door_type_id"] = NumberProp("FamilySymbol id de la puerta."),
                ["host_wall_id"] = NumberProp("Muro anfitrión."),
                ["x_mm"] = NumberProp("X del centro."),
                ["y_mm"] = NumberProp("Y del centro.")
            },
            new[] { "door_type_id", "host_wall_id", "x_mm", "y_mm" }),

        Tool("place_window", "Coloca una ventana en un muro existente.",
            new()
            {
                ["window_type_id"] = NumberProp("FamilySymbol id."),
                ["host_wall_id"] = NumberProp("Muro anfitrión."),
                ["x_mm"] = NumberProp("X."),
                ["y_mm"] = NumberProp("Y."),
                ["sill_height_mm"] = NumberProp("Altura del antepecho (default 900).")
            },
            new[] { "window_type_id", "host_wall_id", "x_mm", "y_mm" }),

        Tool("create_3d_view", "Crea una vista 3D isométrica del modelo.",
            new() { ["view_name"] = StringProp("Nombre opcional.") },
            Array.Empty<string>())
    };

    private static object Tool(string name, string description, Dictionary<string, object> properties, string[] required) => new
    {
        name,
        description,
        input_schema = new
        {
            type = "object",
            properties,
            required
        }
    };

    private static Dictionary<string, object> StringProp(string desc) => new() { ["type"] = "string", ["description"] = desc };
    private static Dictionary<string, object> NumberProp(string desc) => new() { ["type"] = "number", ["description"] = desc };
    private static Dictionary<string, object> BoolProp(string desc) => new() { ["type"] = "boolean", ["description"] = desc };
    private static Dictionary<string, object> ArrayProp(Dictionary<string, object> items, string desc) => new()
    {
        ["type"] = "array",
        ["description"] = desc,
        ["items"] = items
    };
}
