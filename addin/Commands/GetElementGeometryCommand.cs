using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve información geométrica básica de un elemento: bounding box,
/// punto/curva de ubicación y categoría. Suficiente para que la IA razone
/// sobre posición y tamaño sin necesitar la malla completa.
/// </summary>
public sealed class GetElementGeometryCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "get_element_geometry";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var element = doc.GetElement(elementId)
            ?? throw new InvalidOperationException($"Element {elementId.Value} not found.");

        var bb = element.get_BoundingBox(null);
        object? boundingBox = bb is null ? null : new
        {
            min = new { x_mm = bb.Min.X * MillimetersPerFoot, y_mm = bb.Min.Y * MillimetersPerFoot, z_mm = bb.Min.Z * MillimetersPerFoot },
            max = new { x_mm = bb.Max.X * MillimetersPerFoot, y_mm = bb.Max.Y * MillimetersPerFoot, z_mm = bb.Max.Z * MillimetersPerFoot }
        };

        object? location = element.Location switch
        {
            LocationPoint p => new { type = "point", x_mm = p.Point.X * MillimetersPerFoot, y_mm = p.Point.Y * MillimetersPerFoot, z_mm = p.Point.Z * MillimetersPerFoot },
            LocationCurve c => new
            {
                type = "curve",
                start = new { x_mm = c.Curve.GetEndPoint(0).X * MillimetersPerFoot, y_mm = c.Curve.GetEndPoint(0).Y * MillimetersPerFoot, z_mm = c.Curve.GetEndPoint(0).Z * MillimetersPerFoot },
                end = new { x_mm = c.Curve.GetEndPoint(1).X * MillimetersPerFoot, y_mm = c.Curve.GetEndPoint(1).Y * MillimetersPerFoot, z_mm = c.Curve.GetEndPoint(1).Z * MillimetersPerFoot },
                length_mm = c.Curve.Length * MillimetersPerFoot
            },
            _ => null
        };

        return new
        {
            element_id = elementId.Value,
            category = element.Category?.Name,
            bounding_box = boundingBox,
            location
        };
    }
}
