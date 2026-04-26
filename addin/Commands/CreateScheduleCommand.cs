using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una tabla de planificación (ViewSchedule) para la categoría indicada.
/// Los campos se seleccionan por BuiltInParameter (independiente del idioma).
///
/// Parámetros:
///   category_name  (string) — "Walls", "Doors", "Windows", "Floors", "Roofs", "Ceilings", "Rooms".
///   schedule_name  (string, opcional) — nombre de la tabla.
/// </summary>
public sealed class CreateScheduleCommand : IRevitCommand
{
    public string Name => "create_schedule";

    private static readonly Dictionary<string, BuiltInCategory> CategoryMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Walls"]    = BuiltInCategory.OST_Walls,
            ["Doors"]    = BuiltInCategory.OST_Doors,
            ["Windows"]  = BuiltInCategory.OST_Windows,
            ["Floors"]   = BuiltInCategory.OST_Floors,
            ["Roofs"]    = BuiltInCategory.OST_Roofs,
            ["Ceilings"] = BuiltInCategory.OST_Ceilings,
            ["Rooms"]    = BuiltInCategory.OST_Rooms,
            ["Columns"]  = BuiltInCategory.OST_Columns,
            ["Stairs"]   = BuiltInCategory.OST_Stairs,
            ["Furniture"]= BuiltInCategory.OST_Furniture,
        };

    // Campos por defecto según categoría, usando BuiltInParameter (independiente del idioma)
    private static readonly Dictionary<BuiltInCategory, BuiltInParameter[]> DefaultBips =
        new()
        {
            [BuiltInCategory.OST_Walls] = new[]
            {
                BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM,
                BuiltInParameter.CURVE_ELEM_LENGTH,
                BuiltInParameter.HOST_AREA_COMPUTED,
                BuiltInParameter.HOST_VOLUME_COMPUTED,
                BuiltInParameter.WALL_BASE_CONSTRAINT,
                BuiltInParameter.WALL_HEIGHT_TYPE,
            },
            [BuiltInCategory.OST_Doors] = new[]
            {
                BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM,
                BuiltInParameter.DOOR_WIDTH,
                BuiltInParameter.DOOR_HEIGHT,
                BuiltInParameter.SCHEDULE_LEVEL_PARAM,
            },
            [BuiltInCategory.OST_Windows] = new[]
            {
                BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM,
                BuiltInParameter.WINDOW_WIDTH,
                BuiltInParameter.WINDOW_HEIGHT,
                BuiltInParameter.SCHEDULE_LEVEL_PARAM,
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
            [BuiltInCategory.OST_Rooms] = new[]
            {
                BuiltInParameter.ROOM_NAME,
                BuiltInParameter.ROOM_NUMBER,
                BuiltInParameter.SCHEDULE_LEVEL_PARAM,
                BuiltInParameter.ROOM_AREA,
                BuiltInParameter.ROOM_PERIMETER,
                BuiltInParameter.ROOM_VOLUME,
            },
        };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var catName = arguments.GetProperty("category_name").GetString()
            ?? throw new ArgumentException("category_name is required.");

        if (!CategoryMap.TryGetValue(catName, out var bic))
            throw new ArgumentException($"Unknown category '{catName}'. Valid: {string.Join(", ", CategoryMap.Keys)}");

        var scheduleName = arguments.TryGetProperty("schedule_name", out var snp)
            ? snp.GetString() ?? $"Tabla — {catName}"
            : $"Tabla — {catName}";

        var categoryId = new ElementId(bic);
        ViewSchedule schedule;

        using (var tx = new Transaction(doc, "MCP — Create Schedule"))
        {
            tx.Start();
            schedule = ViewSchedule.CreateSchedule(doc, categoryId);
            schedule.Name = scheduleName;
            tx.Commit();
        }

        var addedFields = new List<string>();
        using (var tx = new Transaction(doc, "MCP — Add Schedule Fields"))
        {
            tx.Start();
            var definition = schedule.Definition;
            var available  = BuildAvailableMap(definition);

            var bips = DefaultBips.TryGetValue(bic, out var arr) ? arr
                     : new[] { BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM };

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
                    catch { /* campo no compatible */ }
                }
            }

            // Añadir campo Count al final si existe (FieldType.Count es especial)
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

    // Construye un diccionario ParameterId → SchedulableField para búsqueda rápida
    private static Dictionary<ElementId, SchedulableField> BuildAvailableMap(ScheduleDefinition definition)
    {
        var map = new Dictionary<ElementId, SchedulableField>();
        foreach (var sf in definition.GetSchedulableFields())
        {
            if (!map.ContainsKey(sf.ParameterId))
                map[sf.ParameterId] = sf;
        }
        return map;
    }
}
