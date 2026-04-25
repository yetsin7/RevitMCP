using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Copia un elemento por un vector (dx, dy, dz) en milímetros y devuelve
/// los IDs de los elementos resultantes.
/// </summary>
public sealed class CopyElementCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "copy_element";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var dx = arguments.GetProperty("dx_mm").GetDouble() / MillimetersPerFoot;
        var dy = arguments.GetProperty("dy_mm").GetDouble() / MillimetersPerFoot;
        var dz = arguments.TryGetProperty("dz_mm", out var dzEl) ? dzEl.GetDouble() / MillimetersPerFoot : 0.0;

        ICollection<ElementId> copied;
        using (var tx = new Transaction(doc, "MCP — Copy Element"))
        {
            tx.Start();
            copied = ElementTransformUtils.CopyElement(doc, elementId, new XYZ(dx, dy, dz));
            tx.Commit();
        }

        return new { status = "copied", source_id = elementId.Value, copied_ids = copied.Select(id => id.Value).ToArray() };
    }
}
