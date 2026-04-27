using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Establece un parámetro en múltiples elementos a la vez en una sola transacción.
/// Útil para renombrar habitaciones, cambiar acabados o asignar valores en lote.
///
/// Parámetros:
///   element_ids     (array de int) — IDs de los elementos a modificar.
///   parameter_name  (string)       — nombre del parámetro a establecer.
///   value           (any)          — valor a aplicar a todos los elementos.
/// </summary>
public sealed class BatchSetElementParameterCommand : IRevitCommand
{
    public string Name => "batch_set_element_parameter";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        if (!arguments.TryGetProperty("element_ids", out var idsProp) ||
            idsProp.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("'element_ids' array is required.");

        var paramName = arguments.TryGetProperty("parameter_name", out var pn) ? pn.GetString() : null;
        if (string.IsNullOrWhiteSpace(paramName))
            throw new ArgumentException("'parameter_name' is required.");

        if (!arguments.TryGetProperty("value", out var valueProp))
            throw new ArgumentException("'value' is required.");

        var ids = idsProp.EnumerateArray()
            .Select(e => new ElementId(e.GetInt64()))
            .ToList();

        var succeeded = new List<long>();
        var failed    = new List<long>();

        using var tx = new Transaction(doc, $"MCP — Batch Set '{paramName}'");
        tx.Start();

        foreach (var id in ids)
        {
            var elem = doc.GetElement(id);
            if (elem is null) { failed.Add(id.Value); continue; }

            var param = elem.LookupParameter(paramName);
            if (param is null || param.IsReadOnly) { failed.Add(id.Value); continue; }

            try
            {
                bool ok = valueProp.ValueKind switch
                {
                    JsonValueKind.String  => param.Set(valueProp.GetString() ?? ""),
                    JsonValueKind.True    => param.Set(1),
                    JsonValueKind.False   => param.Set(0),
                    JsonValueKind.Number when param.StorageType == StorageType.Double
                        => param.Set(valueProp.GetDouble()),
                    JsonValueKind.Number when param.StorageType == StorageType.Integer
                        => param.Set(valueProp.GetInt32()),
                    _  => param.Set(valueProp.ToString())
                };
                if (ok) succeeded.Add(id.Value); else failed.Add(id.Value);
            }
            catch { failed.Add(id.Value); }
        }

        tx.Commit();

        return new
        {
            status         = "done",
            parameter_name = paramName,
            succeeded_count = succeeded.Count,
            failed_count    = failed.Count,
            succeeded_ids  = succeeded,
            failed_ids     = failed
        };
    }
}
