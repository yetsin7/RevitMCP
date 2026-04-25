using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Refleja un elemento respecto a un plano definido por dos puntos en el
/// XY (los dos puntos definen una línea vertical de espejo). Útil para
/// generar layouts simétricos.
/// </summary>
public sealed class MirrorElementCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "mirror_element";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var x1 = arguments.GetProperty("plane_x1_mm").GetDouble() / MillimetersPerFoot;
        var y1 = arguments.GetProperty("plane_y1_mm").GetDouble() / MillimetersPerFoot;
        var x2 = arguments.GetProperty("plane_x2_mm").GetDouble() / MillimetersPerFoot;
        var y2 = arguments.GetProperty("plane_y2_mm").GetDouble() / MillimetersPerFoot;
        var copyOriginal = arguments.TryGetProperty("copy", out var cp) && cp.GetBoolean();

        if (doc.GetElement(elementId) is null)
        {
            throw new InvalidOperationException($"Element {elementId.Value} not found.");
        }

        // Plano de espejo: vertical (paralelo a Z) que pasa por los dos puntos en planta.
        var p1 = new XYZ(x1, y1, 0);
        var p2 = new XYZ(x2, y2, 0);
        var direction = (p2 - p1).Normalize();
        var normal = new XYZ(-direction.Y, direction.X, 0);
        var mirrorPlane = Plane.CreateByNormalAndOrigin(normal, p1);

        ICollection<ElementId> result;
        using (var tx = new Transaction(doc, "MCP — Mirror Element"))
        {
            tx.Start();
            if (copyOriginal)
            {
                result = ElementTransformUtils.MirrorElements(
                    doc, new[] { elementId }, mirrorPlane, mirrorCopies: true);
            }
            else
            {
                ElementTransformUtils.MirrorElement(doc, elementId, mirrorPlane);
                result = Array.Empty<ElementId>();
            }
            tx.Commit();
        }

        return new
        {
            status = "mirrored",
            element_id = elementId.Value,
            copied = copyOriginal,
            new_ids = result.Select(id => id.Value).ToArray()
        };
    }
}
