using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una copia lineal (array) de uno o más elementos.
/// El resultado es un grupo de elementos independientes (no agrupados).
///
/// Parámetros:
///   element_ids   ([int])  — elementos a repetir.
///   count         (int)    — número total de copias (incluyendo el original).
///   dx_mm, dy_mm  (number) — desplazamiento entre copias en mm.
/// </summary>
public sealed class CreateLinearArrayCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_linear_array";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elemIds = arguments.GetProperty("element_ids")
            .EnumerateArray()
            .Select(e => new ElementId(e.GetInt64()))
            .ToList();

        int count = arguments.GetProperty("count").GetInt32();
        if (count < 2) throw new ArgumentException("count must be >= 2.");

        double dx = arguments.GetProperty("dx_mm").GetDouble() * MmToFt;
        double dy = arguments.GetProperty("dy_mm").GetDouble() * MmToFt;

        var allCreated = new List<long>();

        using var tx = new Transaction(doc, "MCP — Linear Array");
        tx.Start();

        for (int i = 1; i < count; i++)
        {
            var delta = new XYZ(dx * i, dy * i, 0);
            var copied = ElementTransformUtils.CopyElements(
                doc, elemIds, delta);
            allCreated.AddRange(copied.Select(id => id.Value));
        }

        tx.Commit();

        return new
        {
            status        = "done",
            original_ids  = elemIds.Select(id => id.Value).ToList(),
            created_ids   = allCreated,
            copies_count  = count - 1,
            dx_mm         = arguments.GetProperty("dx_mm").GetDouble(),
            dy_mm         = arguments.GetProperty("dy_mm").GetDouble()
        };
    }
}
