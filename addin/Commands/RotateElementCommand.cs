using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Rota un elemento alrededor de un eje vertical (Z) que pasa por el
/// centro indicado, por una cantidad de grados. Para rotaciones más
/// complejas (alrededor de otros ejes) habrá que extender el comando.
/// </summary>
public sealed class RotateElementCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "rotate_element";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var cx = arguments.GetProperty("center_x_mm").GetDouble() / MillimetersPerFoot;
        var cy = arguments.GetProperty("center_y_mm").GetDouble() / MillimetersPerFoot;
        var angleDeg = arguments.GetProperty("angle_degrees").GetDouble();
        var angleRad = angleDeg * Math.PI / 180.0;

        var axis = Line.CreateBound(new XYZ(cx, cy, 0), new XYZ(cx, cy, 1));

        using (var tx = new Transaction(doc, "MCP — Rotate Element"))
        {
            tx.Start();
            ElementTransformUtils.RotateElement(doc, elementId, axis, angleRad);
            tx.Commit();
        }

        return new { status = "rotated", element_id = elementId.Value, angle_degrees = angleDeg };
    }
}
