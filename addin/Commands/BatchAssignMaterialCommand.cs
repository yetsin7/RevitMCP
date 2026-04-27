using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Asigna el mismo material a múltiples elementos en una sola transacción.
/// Equivalente a llamar assign_material_to_element N veces pero más eficiente.
///
/// Parámetros:
///   element_ids  (array de number) — IDs de los elementos a pintar.
///   material_id  (number)          — ID del material a asignar.
///   material_name (string, opcional) — nombre de fallback si material_id no se encuentra.
/// </summary>
public sealed class BatchAssignMaterialCommand : IRevitCommand
{
    public string Name => "batch_assign_material";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        if (!arguments.TryGetProperty("element_ids", out var idsEl) ||
            idsEl.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("'element_ids' array is required.");

        var elementIds = idsEl.EnumerateArray().Select(e => e.GetInt64()).ToList();

        Material? material = null;

        if (arguments.TryGetProperty("material_id", out var midEl))
        {
            var mid = midEl.GetInt64();
            material = doc.GetElement(new ElementId((int)mid)) as Material;
        }

        if (material is null && arguments.TryGetProperty("material_name", out var mnEl))
        {
            var name = mnEl.GetString() ?? "";
            material = new FilteredElementCollector(doc)
                .OfClass(typeof(Material))
                .Cast<Material>()
                .FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        if (material is null)
            throw new InvalidOperationException("Material not found. Provide a valid material_id or material_name.");

        var succeeded = new List<long>();
        var failed    = new List<long>();

        using var tx = new Transaction(doc, "MCP — Batch Assign Material");
        tx.Start();

        foreach (var id in elementIds)
        {
            try
            {
                var elem = doc.GetElement(new ElementId((int)id));
                if (elem is null) { failed.Add(id); continue; }

                // Usar OverrideGraphicSettings (paint) para asignar material por elemento
                var cat = elem.Category;
                if (cat is null) { failed.Add(id); continue; }

                // Para elementos de tipo Wall, Floor, Ceiling — usar Material parameter
                var matParam = elem.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM)
                    ?? elem.LookupParameter("Material");

                if (matParam is not null && !matParam.IsReadOnly && matParam.StorageType == StorageType.ElementId)
                {
                    matParam.Set(material.Id);
                    succeeded.Add(id);
                }
                else
                {
                    failed.Add(id);
                }
            }
            catch { failed.Add(id); }
        }

        tx.Commit();

        return new
        {
            status        = "done",
            material_name = material.Name,
            material_id   = material.Id.Value,
            succeeded_count = succeeded.Count,
            failed_count    = failed.Count,
            succeeded_ids   = succeeded,
            failed_ids      = failed
        };
    }
}
