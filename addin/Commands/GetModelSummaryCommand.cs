using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve un resumen completo del modelo: niveles, conteo de elementos
/// por categoría, lista de vistas, lista de láminas y datos del proyecto.
/// Útil para que la IA comprenda el estado actual del proyecto de una sola vez.
/// </summary>
public sealed class GetModelSummaryCommand : IRevitCommand
{
    public string Name => "get_model_summary";

    private static readonly BuiltInCategory[] CountCategories =
    {
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Rooms,
        BuiltInCategory.OST_Columns,
        BuiltInCategory.OST_Stairs,
        BuiltInCategory.OST_Furniture,
        BuiltInCategory.OST_Roofs,
        BuiltInCategory.OST_Ceilings,
        BuiltInCategory.OST_StructuralFraming,
        BuiltInCategory.OST_Grids,
    };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        // Niveles
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level))
            .Cast<Level>().OrderBy(l => l.Elevation)
            .Select(l => new { name = l.Name, elevation_mm = Math.Round(l.Elevation * 304.8, 0) })
            .ToList();

        // Conteo por categoría
        var counts = new Dictionary<string, int>();
        foreach (var bic in CountCategories)
        {
            int c = new FilteredElementCollector(doc).OfCategory(bic)
                .WhereElementIsNotElementType().GetElementCount();
            counts[bic.ToString().Replace("OST_", "")] = c;
        }

        // Vistas (resumidas)
        var views = new FilteredElementCollector(doc).OfClass(typeof(View))
            .Cast<View>().Where(v => !v.IsTemplate)
            .GroupBy(v => v.ViewType.ToString())
            .Select(g => new { type = g.Key, count = g.Count() })
            .ToList();

        // Láminas
        var sheets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet))
            .Cast<ViewSheet>().OrderBy(s => s.SheetNumber)
            .Select(s => new { number = s.SheetNumber, name = s.Name, id = s.Id.Value })
            .ToList();

        // Info del proyecto
        var pi = doc.ProjectInformation;
        var projectInfo = new
        {
            name             = pi.Name,
            number           = pi.Number,
            client_name      = pi.ClientName,
            address          = pi.Address,
            status           = pi.Status,
            issue_date       = pi.IssueDate,
            author           = pi.Author,
            organization     = pi.OrganizationName,
        };

        // Vista activa
        var activeView = application.ActiveUIDocument?.ActiveView;

        return new
        {
            status        = "ok",
            document_path = doc.PathName,
            project       = projectInfo,
            active_view   = activeView != null ? new { id = activeView.Id.Value, name = activeView.Name, type = activeView.ViewType.ToString() } : null,
            levels,
            element_counts = counts,
            view_summary   = views,
            sheets,
            sheet_count    = sheets.Count,
            level_count    = levels.Count
        };
    }
}
