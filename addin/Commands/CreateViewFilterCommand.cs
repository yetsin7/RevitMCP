using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un filtro de vista (ParameterFilterElement) que colorea o sobreescribe
/// elementos según el valor de un parámetro. Muy útil para visualizar tipos
/// de muro, fases, materiales, etc. con colores distintivos.
///
/// Parámetros:
///   view_id        (int) — vista donde aplicar el filtro.
///   filter_name    (string) — nombre del filtro.
///   category_name  (string) — categoría: "Walls","Floors","Doors", etc.
///   param_name     (string) — nombre del parámetro a filtrar.
///   param_value    (string) — valor del parámetro (comparación "equals").
///   surface_color  ({r,g,b}) — color de relleno de los elementos que coincidan.
///   line_color     ({r,g,b}, opcional) — color de líneas.
///   transparency   (int 0-100, default 0) — transparencia.
/// </summary>
public sealed class CreateViewFilterCommand : IRevitCommand
{
    public string Name => "create_view_filter";

    private static readonly Dictionary<string, BuiltInCategory> CategoryMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Walls"]    = BuiltInCategory.OST_Walls,
            ["Doors"]    = BuiltInCategory.OST_Doors,
            ["Windows"]  = BuiltInCategory.OST_Windows,
            ["Floors"]   = BuiltInCategory.OST_Floors,
            ["Roofs"]    = BuiltInCategory.OST_Roofs,
            ["Ceilings"] = BuiltInCategory.OST_Ceilings,
            ["Rooms"]    = BuiltInCategory.OST_Rooms,
            ["Columns"]  = BuiltInCategory.OST_Columns,
            ["Stairs"]   = BuiltInCategory.OST_Stairs,
        };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var viewId     = new ElementId(arguments.GetProperty("view_id").GetInt64());
        var view       = doc.GetElement(viewId) as View
            ?? throw new InvalidOperationException("view_id is not a View.");

        var filterName = arguments.GetProperty("filter_name").GetString()
            ?? throw new ArgumentException("filter_name is required.");
        var catName    = arguments.GetProperty("category_name").GetString()
            ?? throw new ArgumentException("category_name is required.");
        var paramName  = arguments.GetProperty("param_name").GetString()
            ?? throw new ArgumentException("param_name is required.");
        var paramValue = arguments.GetProperty("param_value").GetString() ?? "";

        if (!CategoryMap.TryGetValue(catName, out var bic))
            throw new ArgumentException($"Unknown category '{catName}'.");

        var categoryIds = new List<ElementId> { new ElementId(bic) };

        // Buscar el parámetro por nombre en elementos de la categoría
        ElementId? paramId = FindParamId(doc, bic, paramName);
        if (paramId is null)
            throw new InvalidOperationException($"Parameter '{paramName}' not found in category '{catName}'.");

        // Crear regla de filtro: igualdad de string
        var rule      = ParameterFilterRuleFactory.CreateEqualsRule(paramId, paramValue);
        var elemFilter = new ElementParameterFilter(rule);

        // Construir override de gráficos
        var overrideSettings = new OverrideGraphicSettings();

        if (arguments.TryGetProperty("surface_color", out var scp))
        {
            var col = ParseColor(scp);
            overrideSettings.SetSurfaceForegroundPatternColor(col);
            overrideSettings.SetCutForegroundPatternColor(col);
        }
        if (arguments.TryGetProperty("line_color", out var lcp))
        {
            var col = ParseColor(lcp);
            overrideSettings.SetProjectionLineColor(col);
            overrideSettings.SetCutLineColor(col);
        }
        if (arguments.TryGetProperty("transparency", out var tp))
            overrideSettings.SetSurfaceTransparency(Math.Clamp(tp.GetInt32(), 0, 100));

        ParameterFilterElement filter;
        using var tx = new Transaction(doc, "MCP — Create View Filter");
        tx.Start();

        // Eliminar filtro con el mismo nombre si ya existe
        var existing = new FilteredElementCollector(doc)
            .OfClass(typeof(ParameterFilterElement))
            .Cast<ParameterFilterElement>()
            .FirstOrDefault(f => f.Name == filterName);
        existing?.let(f => doc.Delete(f.Id));

        filter = ParameterFilterElement.Create(doc, filterName, categoryIds, elemFilter);
        view.AddFilter(filter.Id);
        view.SetFilterOverrides(filter.Id, overrideSettings);
        view.SetFilterVisibility(filter.Id, true);

        tx.Commit();

        return new
        {
            status      = "created",
            filter_id   = filter.Id.Value,
            filter_name = filter.Name,
            view_id     = viewId.Value,
            category    = catName,
            param       = paramName,
            value       = paramValue
        };
    }

    private static ElementId? FindParamId(Document doc, BuiltInCategory bic, string paramName)
    {
        var elem = new FilteredElementCollector(doc)
            .OfCategory(bic)
            .WhereElementIsNotElementType()
            .FirstElement();

        if (elem is null) return null;

        foreach (Parameter p in elem.Parameters)
        {
            if (string.Equals(p.Definition.Name, paramName, StringComparison.OrdinalIgnoreCase))
                return p.Id;
        }

        // Intentar en el tipo también
        var type = doc.GetElement(elem.GetTypeId());
        if (type != null)
        {
            foreach (Parameter p in type.Parameters)
            {
                if (string.Equals(p.Definition.Name, paramName, StringComparison.OrdinalIgnoreCase))
                    return p.Id;
            }
        }

        return null;
    }

    private static Color ParseColor(JsonElement e) =>
        new Color(
            (byte)e.GetProperty("r").GetInt32(),
            (byte)e.GetProperty("g").GetInt32(),
            (byte)e.GetProperty("b").GetInt32());
}

// Extensión auxiliar para null-check fluido
internal static class NullableExt
{
    internal static void let<T>(this T? obj, Action<T> action) where T : class
    {
        if (obj != null) action(obj);
    }
}
