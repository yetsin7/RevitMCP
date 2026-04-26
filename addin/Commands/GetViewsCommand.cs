using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista las vistas del proyecto con filtros por tipo, nombre y si están
/// en lámina. Versión mejorada de list_views con más información.
///
/// Parámetros:
///   view_type  (string, opcional) — filtrar por tipo: "FloorPlan","CeilingPlan","Elevation","Section","ThreeD","Detail","DraftingView","Schedule","Legend"
///   on_sheet   (bool, opcional)   — true = solo las que están en lámina, false = solo las que NO están
///   name_filter (string, opcional) — filtro parcial por nombre (contiene)
/// </summary>
public sealed class GetViewsCommand : IRevitCommand
{
    public string Name => "get_views";

    private static readonly Dictionary<string, ViewType> ViewTypeMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["FloorPlan"]    = ViewType.FloorPlan,
            ["CeilingPlan"]  = ViewType.CeilingPlan,
            ["Elevation"]    = ViewType.Elevation,
            ["Section"]      = ViewType.Section,
            ["ThreeD"]       = ViewType.ThreeD,
            ["3D"]           = ViewType.ThreeD,
            ["Detail"]       = ViewType.Detail,
            ["DraftingView"] = ViewType.DraftingView,
            ["Schedule"]     = ViewType.Schedule,
            ["Legend"]       = ViewType.Legend,
        };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        ViewType? typeFilter = null;
        if (arguments.TryGetProperty("view_type", out var vtp) && vtp.GetString() is string vtStr)
            ViewTypeMap.TryGetValue(vtStr, out var vt2);

        if (arguments.TryGetProperty("view_type", out var vtp2) && vtp2.GetString() is string vtStr2)
            if (ViewTypeMap.TryGetValue(vtStr2, out var vt3)) typeFilter = vt3;

        string? nameFilter = arguments.TryGetProperty("name_filter", out var nfp) ? nfp.GetString() : null;
        bool?   onSheet    = arguments.TryGetProperty("on_sheet",    out var osp) ? osp.GetBoolean() : null;

        // Recopilar IDs de vistas ya en lámina
        var viewsOnSheet = new HashSet<ElementId>(new FilteredElementCollector(doc)
            .OfClass(typeof(Viewport))
            .Cast<Viewport>()
            .Select(vp => vp.ViewId));

        var views = new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .Where(v => !v.IsTemplate)
            .Where(v => typeFilter == null || v.ViewType == typeFilter)
            .Where(v => nameFilter == null || v.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase))
            .Where(v =>
            {
                bool inSheet = viewsOnSheet.Contains(v.Id);
                return onSheet == null || onSheet == inSheet;
            })
            .OrderBy(v => v.ViewType.ToString())
            .ThenBy(v => v.Name)
            .Select(v =>
            {
                var level = doc.GetElement(v.GenLevel?.Id ?? ElementId.InvalidElementId) as Level;
                return new
                {
                    view_id    = v.Id.Value,
                    name       = v.Name,
                    view_type  = v.ViewType.ToString(),
                    scale      = v.Scale,
                    level_name = level?.Name ?? "",
                    on_sheet   = viewsOnSheet.Contains(v.Id),
                    detail_number = v.get_Parameter(BuiltInParameter.VIEWER_DETAIL_NUMBER)?.AsString() ?? ""
                };
            })
            .ToList();

        return new { status = "ok", count = views.Count, views };
    }
}
