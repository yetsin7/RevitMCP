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
        var xMm = arguments.GetProperty("x_mm").GetDouble();
        var yMm = arguments.GetProperty("y_mm").GetDouble();
        var sillHeightMm = arguments.TryGetProperty("sill_height_mm", out var sh) ? sh.GetDouble() : 900.0;

        if (doc.GetElement(typeId) is not FamilySymbol symbol)
        {
            throw new InvalidOperationException($"Element {typeId.Value} is not a FamilySymbol.");
        }
        if (doc.GetElement(hostWallId) is not Wall wall)
        {
            throw new InvalidOperationException($"Element {hostWallId.Value} is not a Wall.");
        }

        FamilyInstance window;
        using (var tx = new Transaction(doc, "MCP — Place Window"))
        {
            tx.Start();
            // Activar dentro de la transacción principal, igual que auto_place_windows
            if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }

            // Re-fetch wall post-activate/regenerate para evitar referencia obsoleta
            wall = doc.GetElement(hostWallId) as Wall
                ?? throw new InvalidOperationException($"Wall {hostWallId.Value} not found.");
            var level = doc.GetElement(wall.LevelId) as Level
                ?? throw new InvalidOperationException("Wall has no associated level.");

            var insertionPoint = HostedPlacementUtils.ProjectPointToWall(wall, xMm, yMm, sillHeightMm);
            // Usar overload con Level — mismo que auto_place_windows, evita "referenced object not valid"
            window = doc.Create.NewFamilyInstance(insertionPoint, symbol, wall, level, StructuralType.NonStructural);
            SetSillHeight(window, sillHeightMm);
            tx.Commit();
        }

        return new
        {
            status = "placed",
            window_id = window.Id.Value,
            host_wall_id = hostWallId.Value,
            sill_height_mm = sillHeightMm,
            label = ElementSummaryBuilder.BuildLabel(doc, window)
        };
    }

    /// <summary>Intenta empujar la altura de antepecho al parámetro estándar.</summary>
    private static void SetSillHeight(FamilyInstance window, double sillHeightMm)
    {
        var parameter = window.get_Parameter(BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM);
        if (parameter is null || parameter.IsReadOnly) return;
        parameter.Set(sillHeightMm / MillimetersPerFoot);
    }
}
