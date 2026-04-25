using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Mueve un elemento por un vector (dx, dy, dz) en milímetros.
/// </summary>
public sealed class MoveElementCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "move_element";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var dx = ReadMm(arguments, "dx_mm");
        var dy = ReadMm(arguments, "dy_mm");
        var dz = ReadMm(arguments, "dz_mm", optional: true);

        using (var tx = new Transaction(doc, "MCP — Move Element"))
        {
            tx.Start();
            ElementTransformUtils.MoveElement(doc, elementId, new XYZ(dx, dy, dz));
            tx.Commit();
        }

        return new { status = "moved", element_id = elementId.Value, dx_mm = dx * MillimetersPerFoot, dy_mm = dy * MillimetersPerFoot, dz_mm = dz * MillimetersPerFoot };
    }

    /// <summary>Lee una distancia en mm y la convierte a pies (interno de Revit).</summary>
    private static double ReadMm(JsonElement args, string field, bool optional = false)
    {
        if (!args.TryGetProperty(field, out var element))
        {
            if (optional) return 0.0;
            throw new ArgumentException($"Argument '{field}' is required.");
        }
        return element.GetDouble() / MillimetersPerFoot;
    }
}
