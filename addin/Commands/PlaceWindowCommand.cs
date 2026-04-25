using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca una ventana en un muro existente. La altura se toma del
/// parámetro Sill Height del tipo de ventana, que puede ajustarse después.
/// </summary>
public sealed class PlaceWindowCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "place_window";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var typeId = new ElementId(arguments.GetProperty("window_type_id").GetInt64());
        var hostWallId = new ElementId(arguments.GetProperty("host_wall_id").GetInt64());
        var x = arguments.GetProperty("x_mm").GetDouble() / MillimetersPerFoot;
        var y = arguments.GetProperty("y_mm").GetDouble() / MillimetersPerFoot;
        var sillHeightMm = arguments.TryGetProperty("sill_height_mm", out var sh) ? sh.GetDouble() : 900.0;

        if (doc.GetElement(typeId) is not FamilySymbol symbol)
        {
            throw new InvalidOperationException($"Element {typeId.Value} is not a FamilySymbol.");
        }
        if (doc.GetElement(hostWallId) is not Wall wall)
        {
            throw new InvalidOperationException($"Element {hostWallId.Value} is not a Wall.");
        }

        var level = doc.GetElement(wall.LevelId) as Level
            ?? throw new InvalidOperationException("Host wall has no associated level.");

        var z = level.Elevation + sillHeightMm / MillimetersPerFoot;

        FamilyInstance window;
        using (var tx = new Transaction(doc, "MCP — Place Window"))
        {
            tx.Start();
            if (!symbol.IsActive) symbol.Activate();
            doc.Regenerate();
            window = doc.Create.NewFamilyInstance(new XYZ(x, y, z), symbol, wall, level, StructuralType.NonStructural);
            tx.Commit();
        }

        return new { status = "placed", window_id = window.Id.Value, host_wall_id = hostWallId.Value, sill_height_mm = sillHeightMm };
    }
}
