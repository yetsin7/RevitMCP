using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una tabla de materiales (Material Takeoff) para la categoría indicada.
/// Añade campos por BuiltInParameter (independiente del idioma) para obtener
/// Familia y tipo, Área, Volumen y Nivel de cada elemento.
///
/// Parámetros:
///   category_name  (string) — "Walls", "Floors", "Roofs", "Ceilings", "Columns".
///   schedule_name  (string, opcional) — nombre de la tabla.
/// </summary>
public sealed class CreateMaterialTakeoffCommand : IRevitCommand
{
    public string Name => "create_material_takeoff";

    private static readonly Dictionary<string, BuiltInCategory> CategoryMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Walls"]    = BuiltInCategory.OST_Walls,
            ["Floors"]   = BuiltInCategory.OST_Floors,
            ["Roofs"]    = BuiltInCategory.OST_Roofs,
            ["Ceilings"] = BuiltInCategory.OST_Ceilings,
            ["Columns"]  = BuiltInCategory.OST_Columns,
            ["Stairs"]   = BuiltInCategory.OST_Stairs,
        };

    private static readonly Dictionary<BuiltInCategory, BuiltInParameter[]> FieldBips =
        new()
        {
            [BuiltInCategory.OST_Walls] = new[]
            {
                BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM,
                BuiltInParameter.CURVE_ELEM_LENGTH,
                BuiltInParameter.HOST_AREA_COMPUTED,
                BuiltInParameter.HOST_VOLUME_COMPUTED,
                BuiltInParameter.WALL_BASE_CONSTRAINT,
            },
            [BuiltInCategory.OST_Floors] = new[]
            {
                BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM,
                BuiltInParameter.HOST_AREA_COMPUTED,
                BuiltInParameter.HOST_VOLUME_COMPUTED,
                BuiltInParameter.SCHEDULE_LEVEL_PARAM,
            },
            [BuiltInCategory.OST_Roofs] = new[]
            {
                BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM,
                BuiltInParameter.HOST_AREA_COMPUTED,
                BuiltInParameter.HOST_VOLUME_COMPUTED,
            },
            [BuiltInCategory.OST_Ceilings] = new[]
            {
                BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM,
                BuiltInParameter.HOST_AREA_COMPUTED,
                BuiltInParameter.SCHEDULE_LEVEL_PARAM,
            },
            [BuiltInCategory.OST_Columns] = new[]
            {
                BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM,
                BuiltInParameter.CURVE_ELEM_LENGTH,
                BuiltInParameter.HOST_VOLUME_COMPUTED,
                BuiltInParameter.SCHEDULE_LEVEL_PARAM,
            },
        };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var catName = arguments.GetProperty("category_name").GetString()
            ?? throw new ArgumentException("category_name is required.");

        if (!CategoryMap.TryGetValue(catName, out var bic))
            throw new ArgumentException($"Category '{catName}' not supported. Valid: {string.Join(", ", CategoryMap.Keys)}");

        var scheduleName = arguments.TryGetProperty("schedule_name", out var snp)
            ? snp.GetString() ?? $"Materiales — {catName}"
            : $"Materiales — {catName}";

        var categoryId = new ElementId(bic);
        ViewSchedule schedule;

        using (var tx = new Transaction(doc, "MCP — Create Material Takeoff"))
        {
            tx.Start();
            schedule = ViewSchedule.CreateMaterialTakeoff(doc, categoryId);
            schedule.Name = scheduleName;
            tx.Commit();
        }

        var addedFields = new List<string>();

        using (var tx = new Transaction(doc, "MCP — Add Takeoff Fields"))
        {
            tx.Start();
            var definition = schedule.Definition;

            // Construir mapa ParameterId → SchedulableField
            var available = new Dictionary<ElementId, SchedulableField>();
            foreach (var sf in definition.GetSchedulableFields())
            {
                if (!available.ContainsKey(sf.ParameterId))
                    available[sf.ParameterId] = sf;
            }

            var bips = FieldBips.TryGetValue(bic, out var arr) ? arr
                     : new[] { BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM, BuiltInParameter.HOST_AREA_COMPUTED };

            foreach (var bip in bips)
            {
                var bipId = new ElementId(bip);
                if (available.TryGetValue(bipId, out var sf))
                {
                    try
                    {
                        definition.AddField(sf);
                        addedFields.Add(sf.GetName(doc));
                    }
                    catch { }
                }
            }

            // Añadir Count si existe
            foreach (var sf in definition.GetSchedulableFields())
            {
                if (sf.FieldType == ScheduleFieldType.Count)
                {
                    try { definition.AddField(sf); addedFields.Add(sf.GetName(doc)); }
                    catch { }
                    break;
                }
            }

            tx.Commit();
        }

        return new
        {
            status        = "created",
            schedule_id   = schedule.Id.Value,
            schedule_name = schedule.Name,
            category      = catName,
            fields_added  = addedFields
        };
    }
}
