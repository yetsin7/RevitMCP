using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca una instancia de un grupo en el modelo en las coordenadas indicadas.
///
/// Parámetros:
///   group_type_id (int) — ID del GroupType (obtenido con list_groups o create_group).
///   x_mm, y_mm    (number) — posición de inserción en mm.
///   rotation_deg  (number, default 0) — rotación en grados.
/// </summary>
public sealed class PlaceGroupCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "place_group";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var gtId      = new ElementId(arguments.GetProperty("group_type_id").GetInt64());
        var groupType = doc.GetElement(gtId) as GroupType
            ?? throw new InvalidOperationException("group_type_id is not a GroupType.");

        double x = arguments.GetProperty("x_mm").GetDouble() * MmToFt;
        double y = arguments.GetProperty("y_mm").GetDouble() * MmToFt;
        double rotDeg = arguments.TryGetProperty("rotation_deg", out var rp) ? rp.GetDouble() : 0;

        var pt = new XYZ(x, y, 0);

        Group instance;
        using var tx = new Transaction(doc, "MCP — Place Group");
        tx.Start();
        instance = doc.Create.PlaceGroup(pt, groupType);
        if (rotDeg != 0)
        {
            var axis  = Line.CreateBound(pt, pt + XYZ.BasisZ);
            double rad = rotDeg * Math.PI / 180.0;
            ElementTransformUtils.RotateElement(doc, instance.Id, axis, rad);
        }
        tx.Commit();

        return new
        {
            status     = "placed",
            instance_id = instance.Id.Value,
            group_name  = groupType.Name,
            x_mm        = arguments.GetProperty("x_mm").GetDouble(),
            y_mm        = arguments.GetProperty("y_mm").GetDouble()
        };
    }
}
