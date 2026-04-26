using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve el contenido de una lámina: viewports (con sus IDs, posiciones,
/// vistas referenciadas) y tablas de planificación colocadas. Útil para
/// reposicionar viewports con move_viewport o para saber qué hay en cada lámina.
///
/// Parámetros:
///   sheet_id (int) — ID de la lámina.
/// </summary>
public sealed class GetSheetContentsCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "get_sheet_contents";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var sheetId = new ElementId(arguments.GetProperty("sheet_id").GetInt64());
        var sheet   = doc.GetElement(sheetId) as ViewSheet
            ?? throw new InvalidOperationException($"Element {sheetId.Value} is not a ViewSheet.");

        // Viewports normales
        var viewports = sheet.GetAllViewports()
            .Select(vpId =>
            {
                var vp     = doc.GetElement(vpId) as Viewport;
                if (vp is null) return null;
                var view   = doc.GetElement(vp.ViewId) as View;
                var center = vp.GetBoxCenter();
                return (object)new
                {
                    viewport_id = vpId.Value,
                    view_id     = vp.ViewId.Value,
                    view_name   = view?.Name ?? "?",
                    view_type   = view?.ViewType.ToString() ?? "?",
                    x_mm        = center.X * MmPerFoot,
                    y_mm        = center.Y * MmPerFoot,
                };
            })
            .Where(v => v != null)
            .ToList();

        // Tablas de planificación colocadas
        var schedules = new FilteredElementCollector(doc, sheetId)
            .OfClass(typeof(ScheduleSheetInstance))
            .Cast<ScheduleSheetInstance>()
            .Select(ssi =>
            {
                var sched = doc.GetElement(ssi.ScheduleId) as ViewSchedule;
                return (object)new
                {
                    instance_id   = ssi.Id.Value,
                    schedule_id   = ssi.ScheduleId.Value,
                    schedule_name = sched?.Name ?? "?",
                    x_mm          = ssi.Point.X * MmPerFoot,
                    y_mm          = ssi.Point.Y * MmPerFoot,
                };
            })
            .ToList();

        // Cajetín (title block)
        var titleBlock = new FilteredElementCollector(doc, sheetId)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .OfClass(typeof(FamilyInstance))
            .Cast<FamilyInstance>()
            .Select(fi => (object)new
            {
                id          = fi.Id.Value,
                family_name = fi.Symbol.Family.Name,
                type_name   = fi.Symbol.Name,
            })
            .FirstOrDefault();

        return new
        {
            status         = "ok",
            sheet_id       = sheetId.Value,
            sheet_number   = sheet.SheetNumber,
            sheet_name     = sheet.Name,
            viewports,
            schedules,
            title_block    = titleBlock
        };
    }
}
