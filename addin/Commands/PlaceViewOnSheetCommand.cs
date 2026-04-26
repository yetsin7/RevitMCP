using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca una vista existente sobre una lámina, en un punto opcional
/// (mm desde el origen de la lámina). Si no se indica posición, centra
/// la vista en (0, 0).
/// </summary>
public sealed class PlaceViewOnSheetCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "place_view_on_sheet";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var sheetId = new ElementId(arguments.GetProperty("sheet_id").GetInt64());
        var viewId = new ElementId(arguments.GetProperty("view_id").GetInt64());
        var x = arguments.TryGetProperty("x_mm", out var xEl) ? xEl.GetDouble() / MillimetersPerFoot : 0.0;
        var y = arguments.TryGetProperty("y_mm", out var yEl) ? yEl.GetDouble() / MillimetersPerFoot : 0.0;

        if (doc.GetElement(sheetId) is not ViewSheet)
        {
            throw new InvalidOperationException($"Element {sheetId.Value} is not a ViewSheet.");
        }

        // Las tablas de planificación (ViewSchedule) se colocan con ScheduleSheetInstance,
        // no con Viewport. Detectamos el tipo y usamos la API correcta.
        if (doc.GetElement(viewId) is ViewSchedule schedule)
        {
            ScheduleSheetInstance ssi;
            using (var tx = new Transaction(doc, "MCP — Place Schedule on Sheet"))
            {
                tx.Start();
                ssi = ScheduleSheetInstance.Create(doc, sheetId, viewId, new XYZ(x, y, 0));
                tx.Commit();
            }
            return new { status = "placed", viewport_id = ssi.Id.Value, sheet_id = sheetId.Value, view_id = viewId.Value, type = "schedule" };
        }

        if (!Viewport.CanAddViewToSheet(doc, sheetId, viewId))
        {
            throw new InvalidOperationException($"View {viewId.Value} cannot be added to sheet {sheetId.Value} (already placed or incompatible type).");
        }

        Viewport viewport;
        using (var tx = new Transaction(doc, "MCP — Place View on Sheet"))
        {
            tx.Start();
            viewport = Viewport.Create(doc, sheetId, viewId, new XYZ(x, y, 0));
            tx.Commit();
        }

        return new { status = "placed", viewport_id = viewport.Id.Value, sheet_id = sheetId.Value, view_id = viewId.Value, type = "view" };
    }
}
