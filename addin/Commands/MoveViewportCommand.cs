using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Mueve un viewport (o ScheduleSheetInstance) a una nueva posición en la lámina.
/// Las coordenadas son relativas al origen de la lámina en mm.
///
/// Parámetros:
///   viewport_id (int) — ID del Viewport o ScheduleSheetInstance.
///   x_mm        (number) — posición X en la lámina (mm).
///   y_mm        (number) — posición Y en la lámina (mm).
/// </summary>
public sealed class MoveViewportCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "move_viewport";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var vpId = new ElementId(arguments.GetProperty("viewport_id").GetInt64());
        var x    = arguments.GetProperty("x_mm").GetDouble() / MmPerFoot;
        var y    = arguments.GetProperty("y_mm").GetDouble() / MmPerFoot;
        var dest  = new XYZ(x, y, 0);

        var elem = doc.GetElement(vpId);
        if (elem is null)
            throw new InvalidOperationException($"Element {vpId.Value} not found.");

        using var tx = new Transaction(doc, "MCP — Move Viewport");
        tx.Start();

        if (elem is Viewport vp)
        {
            var delta = dest - vp.GetBoxCenter();
            ElementTransformUtils.MoveElement(doc, vpId, delta);
        }
        else if (elem is ScheduleSheetInstance ssi)
        {
            var delta = dest - ssi.Point;
            ElementTransformUtils.MoveElement(doc, vpId, delta);
        }
        else
        {
            throw new InvalidOperationException($"Element {vpId.Value} is neither a Viewport nor a ScheduleSheetInstance.");
        }

        tx.Commit();

        return new { status = "moved", viewport_id = vpId.Value, x_mm = x * MmPerFoot, y_mm = y * MmPerFoot };
    }
}
