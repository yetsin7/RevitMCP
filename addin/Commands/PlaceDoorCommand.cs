using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca una puerta en un muro existente. Requiere el id del muro
/// anfitrión y el id del tipo de puerta. La posición se da en milímetros.
/// El parámetro z_offset_mm (por defecto 100 mm) coloca el punto de inserción
/// ligeramente sobre la base del muro; sin este offset Revit rechaza la
/// inserción en muros de plantas superiores.
/// </summary>
public sealed class PlaceDoorCommand : IRevitCommand
{
    public string Name => "place_door";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var doorTypeId = new ElementId(arguments.GetProperty("door_type_id").GetInt64());
        var hostWallId = new ElementId(arguments.GetProperty("host_wall_id").GetInt64());
        var xMm = arguments.GetProperty("x_mm").GetDouble();
        var yMm = arguments.GetProperty("y_mm").GetDouble();
        // Pequeño offset sobre la base del muro — necesario en plantas superiores
        var zOffsetMm = arguments.TryGetProperty("z_offset_mm", out var zo) ? zo.GetDouble() : 100.0;

        if (doc.GetElement(doorTypeId) is not FamilySymbol symbol)
            throw new InvalidOperationException($"Element {doorTypeId.Value} is not a FamilySymbol.");

        if (doc.GetElement(hostWallId) is not Wall)
            throw new InvalidOperationException($"Element {hostWallId.Value} is not a Wall.");

        FamilyInstance door;
        using (var tx = new Transaction(doc, "MCP — Place Door"))
        {
            tx.Start();
            // Activar dentro de la transacción principal, igual que auto_place_windows
            if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }

            // Re-fetch muro post-activate/regenerate para evitar referencia obsoleta
            var wall = doc.GetElement(hostWallId) as Wall
                ?? throw new InvalidOperationException($"Wall {hostWallId.Value} not found.");
            var level = doc.GetElement(wall.LevelId) as Level
                ?? throw new InvalidOperationException("Wall has no associated level.");

            var insertionPoint = HostedPlacementUtils.ProjectPointToWall(wall, xMm, yMm, zOffsetMm);
            // Usar overload con Level — mismo que auto_place_windows, evita "referenced object not valid"
            door = doc.Create.NewFamilyInstance(insertionPoint, symbol, wall, level, StructuralType.NonStructural);
            tx.Commit();
        }

        return new
        {
            status = "placed",
            door_id = door.Id.Value,
            host_wall_id = hostWallId.Value,
            label = ElementSummaryBuilder.BuildLabel(doc, door)
        };
    }
}
