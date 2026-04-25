using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca una puerta en un muro existente. Requiere el id del muro
/// anfitrión y el id del tipo de puerta. La posición se da en milímetros
/// y debe estar sobre el muro.
/// </summary>
public sealed class PlaceDoorCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "place_door";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var doorTypeId = new ElementId(arguments.GetProperty("door_type_id").GetInt64());
        var hostWallId = new ElementId(arguments.GetProperty("host_wall_id").GetInt64());
        var x = arguments.GetProperty("x_mm").GetDouble() / MillimetersPerFoot;
        var y = arguments.GetProperty("y_mm").GetDouble() / MillimetersPerFoot;

        if (doc.GetElement(doorTypeId) is not FamilySymbol symbol)
        {
            throw new InvalidOperationException($"Element {doorTypeId.Value} is not a FamilySymbol.");
        }
        if (doc.GetElement(hostWallId) is not Wall wall)
        {
            throw new InvalidOperationException($"Element {hostWallId.Value} is not a Wall.");
        }

        var level = doc.GetElement(wall.LevelId) as Level
            ?? throw new InvalidOperationException("Host wall has no associated level.");

        FamilyInstance door;
        using (var tx = new Transaction(doc, "MCP — Place Door"))
        {
            tx.Start();
            if (!symbol.IsActive) symbol.Activate();
            doc.Regenerate();
            door = doc.Create.NewFamilyInstance(new XYZ(x, y, level.Elevation), symbol, wall, level, StructuralType.NonStructural);
            tx.Commit();
        }

        return new { status = "placed", door_id = door.Id.Value, host_wall_id = hostWallId.Value };
    }
}
