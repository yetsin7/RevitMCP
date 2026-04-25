using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve los niveles del documento activo, ordenados por elevación.
/// Necesario para que el cliente sepa qué nivel referenciar al crear
/// elementos como muros o pisos.
/// </summary>
public sealed class ListLevelsCommand : IRevitCommand
{
    public string Name => "list_levels";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document. Open a project first.");

        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => l.Elevation)
            .Select(l => new
            {
                id = l.Id.Value,
                name = l.Name,
                elevation_mm = Math.Round(l.Elevation * 304.8, 2)
            })
            .ToList<object>();

        return new { count = levels.Count, levels };
    }
}
