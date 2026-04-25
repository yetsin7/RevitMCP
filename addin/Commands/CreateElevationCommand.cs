using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un marcador de alzado en un punto (mm) y genera la vista de
/// alzado en la dirección indicada (0=Norte, 1=Este, 2=Sur, 3=Oeste).
/// Requiere una vista de planta activa donde colocar el marcador.
/// </summary>
public sealed class CreateElevationCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_elevation";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        if (uiDoc.ActiveView is not ViewPlan planView)
        {
            throw new InvalidOperationException("Active view must be a floor plan to create an elevation marker.");
        }

        var x = arguments.GetProperty("x_mm").GetDouble() / MillimetersPerFoot;
        var y = arguments.GetProperty("y_mm").GetDouble() / MillimetersPerFoot;
        var direction = arguments.TryGetProperty("direction_index", out var di) ? di.GetInt32() : 0;
        if (direction < 0 || direction > 3)
        {
            throw new ArgumentException("direction_index must be 0..3 (N/E/S/W).");
        }

        var elevationType = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
            .FirstOrDefault(t => t.ViewFamily == ViewFamily.Elevation)
            ?? throw new InvalidOperationException("No Elevation ViewFamilyType available.");

        ElevationMarker marker;
        ViewSection elevation;
        using (var tx = new Transaction(doc, "MCP — Create Elevation"))
        {
            tx.Start();
            marker = ElevationMarker.CreateElevationMarker(doc, elevationType.Id, new XYZ(x, y, 0), 100);
            elevation = marker.CreateElevation(doc, planView.Id, direction);
            tx.Commit();
        }

        return new { status = "created", marker_id = marker.Id.Value, view_id = elevation.Id.Value, name = elevation.Name };
    }
}
