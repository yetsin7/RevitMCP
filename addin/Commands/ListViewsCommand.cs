using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista las vistas del documento activo, excluyendo plantillas (las que
/// no son <c>view.IsTemplate</c>). Se puede filtrar por tipo de vista
/// con <c>view_type</c> (ej. "FloorPlan", "Section", "ThreeD").
/// </summary>
public sealed class ListViewsCommand : IRevitCommand
{
    public string Name => "list_views";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var typeFilter = arguments.TryGetProperty("view_type", out var vt) ? vt.GetString() : null;

        var views = new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .Where(v => !v.IsTemplate)
            .Where(v => string.IsNullOrEmpty(typeFilter)
                || string.Equals(v.ViewType.ToString(), typeFilter, StringComparison.OrdinalIgnoreCase))
            .Select(v => new
            {
                id = v.Id.Value,
                name = v.Name,
                view_type = v.ViewType.ToString(),
                scale = v.Scale,
                detail_level = v.DetailLevel.ToString()
            })
            .OrderBy(v => v.view_type)
            .ThenBy(v => v.name)
            .ToList<object>();

        return new { count = views.Count, views };
    }
}
