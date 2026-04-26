using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Duplica un tipo de muro existente y modifica el grosor total de la
/// capa de estructura (la primera capa de tipo Structure). Esto permite
/// crear rápidamente un tipo de muro exterior más grueso a partir del
/// tipo genérico sin necesidad de manejar el CompoundStructure completo.
///
/// Parámetros:
///   source_type_id  (int)    — ID del WallType fuente (obtener con list_system_types).
///   new_name        (string) — Nombre para el nuevo tipo.
///   thickness_mm    (number) — Grosor total deseado en mm (sólo afecta la capa Structure).
///   material_id     (int?)   — ID de material a asignar a la capa Structure (opcional).
/// </summary>
public sealed class DuplicateAndModifyWallTypeCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;

    public string Name => "duplicate_wall_type";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var sourceTypeId = new ElementId(arguments.GetProperty("source_type_id").GetInt64());
        var newName = arguments.GetProperty("new_name").GetString()
            ?? throw new ArgumentException("'new_name' es requerido.");
        var thicknessMm = arguments.TryGetProperty("thickness_mm", out var tp) ? tp.GetDouble() : 0;
        var materialId = arguments.TryGetProperty("material_id", out var mp)
            ? new ElementId(mp.GetInt64())
            : (ElementId?)null;

        var sourceType = doc.GetElement(sourceTypeId) as WallType
            ?? throw new InvalidOperationException($"Element {sourceTypeId.Value} no es WallType.");

        WallType newType;
        using (var tx = new Transaction(doc, "MCP — Duplicate Wall Type"))
        {
            tx.Start();
            newType = (WallType)sourceType.Duplicate(newName);

            if (thicknessMm > 0 || materialId is not null)
            {
                var cs = newType.GetCompoundStructure();
                if (cs is not null)
                {
                    var layers = cs.GetLayers();
                    // Buscar primera capa de estructura
                    var structIdx = layers
                        .Select((l, i) => (l, i))
                        .FirstOrDefault(x => x.l.Function == MaterialFunctionAssignment.Structure);

                    int idx = structIdx.i;
                    if (idx >= 0 || layers.Count > 0)
                    {
                        if (idx < 0) idx = 0;

                        if (thicknessMm > 0)
                        {
                            var thicknessFt = thicknessMm / MmPerFoot;
                            // Ajustar grosor de la capa encontrada
                            cs.SetLayerWidth(idx, thicknessFt);
                        }

                        if (materialId is not null)
                        {
                            cs.SetMaterialId(idx, materialId);
                        }

                        newType.SetCompoundStructure(cs);
                    }
                }
            }
            tx.Commit();
        }

        return new
        {
            status = "created",
            new_type_id = newType.Id.Value,
            new_type_name = newType.Name,
            source_type = sourceType.Name
        };
    }
}
