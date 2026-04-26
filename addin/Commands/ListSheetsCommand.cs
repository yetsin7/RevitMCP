using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista todas las láminas del proyecto con su número, nombre,
/// lista de vistas colocadas y parámetros de revisión.
///
/// Parámetros:
///   (ninguno requerido)
/// </summary>
public sealed class ListSheetsCommand : IRevitCommand
{
    public string Name => "list_sheets";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var sheets = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewSheet))
            .Cast<ViewSheet>()
            .OrderBy(s => s.SheetNumber)
            .Select(s =>
            {
                var viewports = s.GetAllViewports()
                    .Select(vpId => doc.GetElement(vpId) as Viewport)
                    .Where(vp => vp != null)
                    .Select(vp =>
                    {
                        var view = doc.GetElement(vp!.ViewId);
                        return new
                        {
                            viewport_id = vp.Id.Value,
                            view_id     = vp.ViewId.Value,
                            view_name   = view?.Name ?? ""
                        };
                    })
                    .ToList();

                var schedules = new FilteredElementCollector(doc)
                    .OfClass(typeof(ScheduleSheetInstance))
                    .Cast<ScheduleSheetInstance>()
                    .Where(ssi => ssi.OwnerViewId == s.Id)
                    .Select(ssi =>
                    {
                        var sched = doc.GetElement(ssi.ScheduleId);
                        return new
                        {
                            schedule_instance_id = ssi.Id.Value,
                            schedule_id          = ssi.ScheduleId.Value,
                            schedule_name        = sched?.Name ?? ""
                        };
                    })
                    .ToList();

                return new
                {
                    sheet_id       = s.Id.Value,
                    sheet_number   = s.SheetNumber,
                    sheet_name     = s.Name,
                    is_placeholder = s.IsPlaceholder,
                    viewports,
                    schedules
                };
            })
            .ToList();

        return new { status = "ok", count = sheets.Count, sheets };
    }
}
