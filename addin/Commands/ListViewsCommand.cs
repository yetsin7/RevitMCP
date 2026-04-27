using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista las vistas del documento activo, excluyendo plantillas.
/// Se puede filtrar por tipo con view_type (FloorPlan, Section, ThreeD, etc.)
/// y por nivel con level_name.
///
/// Parámetros:
///   view_type  (string, opcional) — tipo de vista: FloorPlan, Section, ThreeD, Elevation, Schedule, DrawingSheet.
///   level_name (string, opcional) — filtrar vistas de planta de un nivel concreto.
/// </summary>
public sealed class ListViewsCommand : IRevitCommand
{
    public string Name => "list_views";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var typeFilter  = arguments.TryGetProperty("view_type",  out var vt) ? vt.GetString()  : null;
        var levelFilter = arguments.TryGetProperty("level_name", out var ln) ? ln.GetString()  : null;

        // Recopilar viewports para saber qué vistas están en plano
        var viewportsOnSheet = new HashSet<ElementId>(
            new FilteredElementCollector(doc)
                .OfClass(typeof(Viewport))
                .Cast<Viewport>()
                .Select(vp => vp.ViewId));

        var views = new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .Where(v => !v.IsTemplate)
            .Where(v => string.IsNullOrEmpty(typeFilter)
                || string.Equals(v.ViewType.ToString(), typeFilter, StringComparison.OrdinalIgnoreCase))
            .Where(v =>
            {
                if (string.IsNullOrEmpty(levelFilter)) return true;
                var vp = v as ViewPlan;
                return vp != null && string.Equals(vp.GenLevel?.Name, levelFilter, StringComparison.OrdinalIgnoreCase);
            })
            .Select(v =>
            {
                int?    scale       = null;
                string? detailLevel = null;
                string? levelName  = null;
                long?   levelId    = null;
                bool    onSheet    = viewportsOnSheet.Contains(v.Id);
                string? detailNum  = null;

                try { scale       = v.Scale; }       catch { }
                try { detailLevel = v.DetailLevel.ToString(); } catch { }

                if (v is ViewPlan vplan)
                {
                    levelName = vplan.GenLevel?.Name;
                    levelId   = vplan.GenLevel?.Id.Value;
                }

                // Número de detalle (si está en plano)
                if (onSheet)
                {
                    var vp = new FilteredElementCollector(doc)
                        .OfClass(typeof(Viewport))
                        .Cast<Viewport>()
                        .FirstOrDefault(x => x.ViewId == v.Id);
                    if (vp != null)
                        try { detailNum = vp.get_Parameter(BuiltInParameter.VIEWPORT_DETAIL_NUMBER)?.AsString(); } catch { }
                }

                return new
                {
                    view_id      = v.Id.Value,
                    name         = v.Name,
                    view_type    = v.ViewType.ToString(),
                    scale,
                    level_name   = levelName,
                    level_id     = levelId,
                    on_sheet     = onSheet,
                    detail_number = detailNum,
                    detail_level  = detailLevel
                };
            })
            .OrderBy(v => v.view_type)
            .ThenBy(v => v.name)
            .ToList<object>();

        return new { count = views.Count, views };
    }
}
