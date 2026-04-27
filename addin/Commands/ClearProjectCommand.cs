using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Borra TODO el contenido de modelo y anotación del proyecto activo en una
/// sola transacción. Garantiza un proyecto en blanco para empezar de cero.
/// Estrategia segura por whitelist: solo se borran elementos cuya categoría
/// pertenece a la lista de categorías de modelo/anotación.
///
/// Por defecto SOLO conserva: niveles, vistas (no-template), fases,
/// materiales, familias cargadas y revisiones. Borra: muros, puertas,
/// ventanas, suelos, techos, escaleras, mobiliario, rooms, líneas, cotas,
/// anotaciones, grids/ejes, láminas/sheets y todo elemento de modelo.
/// </summary>
public sealed class ClearProjectCommand : IRevitCommand
{
    public string Name => "clear_project";

    /// <summary>
    /// Whitelist de categorías que SÍ se borran. Cualquier elemento fuera de
    /// esta lista se preserva — más seguro que blacklist contra crashes.
    /// </summary>
    private static readonly HashSet<long> DeletableCategoryIds = new()
    {
        // Estructura del proyecto que SÍ se borra (solo niveles y vistas se conservan)
        (long)BuiltInCategory.OST_Grids,
        (long)BuiltInCategory.OST_Sheets,

        // Elementos de modelo arquitectónico
        (long)BuiltInCategory.OST_Walls,
        (long)BuiltInCategory.OST_Doors,
        (long)BuiltInCategory.OST_Windows,
        (long)BuiltInCategory.OST_Floors,
        (long)BuiltInCategory.OST_Roofs,
        (long)BuiltInCategory.OST_Ceilings,
        (long)BuiltInCategory.OST_Stairs,
        (long)BuiltInCategory.OST_StairsRailing,
        (long)BuiltInCategory.OST_StairsLandings,
        (long)BuiltInCategory.OST_StairsRuns,
        (long)BuiltInCategory.OST_StairsTrisers,
        (long)BuiltInCategory.OST_StairsSupports,
        (long)BuiltInCategory.OST_Railings,
        (long)BuiltInCategory.OST_RailingTermination,
        (long)BuiltInCategory.OST_Ramps,
        (long)BuiltInCategory.OST_Furniture,
        (long)BuiltInCategory.OST_FurnitureSystems,
        (long)BuiltInCategory.OST_GenericModel,
        (long)BuiltInCategory.OST_Casework,
        (long)BuiltInCategory.OST_Planting,
        (long)BuiltInCategory.OST_PlumbingFixtures,
        (long)BuiltInCategory.OST_LightingFixtures,
        (long)BuiltInCategory.OST_LightingDevices,
        (long)BuiltInCategory.OST_ElectricalFixtures,
        (long)BuiltInCategory.OST_ElectricalEquipment,
        (long)BuiltInCategory.OST_MechanicalEquipment,
        (long)BuiltInCategory.OST_SpecialityEquipment,
        (long)BuiltInCategory.OST_Parking,
        (long)BuiltInCategory.OST_Site,
        (long)BuiltInCategory.OST_Topography,
        (long)BuiltInCategory.OST_Mass,
        (long)BuiltInCategory.OST_CurtainWallPanels,
        (long)BuiltInCategory.OST_CurtainWallMullions,
        (long)BuiltInCategory.OST_Curtain_Systems,

        // Estructural
        (long)BuiltInCategory.OST_StructuralColumns,
        (long)BuiltInCategory.OST_Columns,
        (long)BuiltInCategory.OST_StructuralFraming,
        (long)BuiltInCategory.OST_StructuralFoundation,
        (long)BuiltInCategory.OST_StructuralTruss,
        (long)BuiltInCategory.OST_StructuralStiffener,

        // Habitaciones / áreas
        (long)BuiltInCategory.OST_Rooms,
        (long)BuiltInCategory.OST_Areas,
        (long)BuiltInCategory.OST_MEPSpaces,
        (long)BuiltInCategory.OST_RoomSeparationLines,

        // Líneas de modelo y detalle
        (long)BuiltInCategory.OST_Lines,
        (long)BuiltInCategory.OST_DetailComponents,

        // Anotaciones (cotas, textos, tags, regiones)
        (long)BuiltInCategory.OST_Dimensions,
        (long)BuiltInCategory.OST_TextNotes,
        (long)BuiltInCategory.OST_GenericAnnotation,
        (long)BuiltInCategory.OST_RoomTags,
        (long)BuiltInCategory.OST_AreaTags,
        (long)BuiltInCategory.OST_DoorTags,
        (long)BuiltInCategory.OST_WindowTags,
        (long)BuiltInCategory.OST_WallTags,
        (long)BuiltInCategory.OST_FloorTags,
        (long)BuiltInCategory.OST_CeilingTags,
        (long)BuiltInCategory.OST_RoofTags,
        (long)BuiltInCategory.OST_FurnitureTags,
        (long)BuiltInCategory.OST_StairsTags,
        (long)BuiltInCategory.OST_StructuralColumnTags,
        (long)BuiltInCategory.OST_StructuralFramingTags,
        (long)BuiltInCategory.OST_StructuralFoundationTags,
        (long)BuiltInCategory.OST_FilledRegion,
        (long)BuiltInCategory.OST_MaskingRegion,
        (long)BuiltInCategory.OST_RasterImages,

        // Grupos
        (long)BuiltInCategory.OST_IOSModelGroups,
        (long)BuiltInCategory.OST_IOSDetailGroups,
        (long)BuiltInCategory.OST_IOSAttachedDetailGroups,

        // MEP
        (long)BuiltInCategory.OST_DuctCurves,
        (long)BuiltInCategory.OST_DuctFitting,
        (long)BuiltInCategory.OST_DuctAccessory,
        (long)BuiltInCategory.OST_DuctTerminal,
        (long)BuiltInCategory.OST_PipeCurves,
        (long)BuiltInCategory.OST_PipeFitting,
        (long)BuiltInCategory.OST_PipeAccessory,
        (long)BuiltInCategory.OST_FlexDuctCurves,
        (long)BuiltInCategory.OST_FlexPipeCurves,
        (long)BuiltInCategory.OST_Wire,
        (long)BuiltInCategory.OST_Conduit,
        (long)BuiltInCategory.OST_CableTray,
    };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        // Recolectar elementos no-tipo cuya categoría está en la whitelist.
        var allElements = new FilteredElementCollector(doc)
            .WhereElementIsNotElementType()
            .ToList();

        var idsToDelete = new List<ElementId>();
        var byCategory = new Dictionary<string, int>();

        foreach (var element in allElements)
        {
            if (element is null || !element.IsValidObject) continue;

            // Filtros por tipo concreto — siempre conservar niveles y vistas no-sheet.
            // Los grids (rejillas) y sheets (láminas) se borran vía whitelist por categoría.
            if (element is Level
                || (element is View && element is not ViewSheet)
                || element is Phase || element is Material
                || element is FamilySymbol || element is ElementType
                || element is SketchPlane || element is Sketch
                || element is Revision || element is RevisionCloud)
            {
                continue;
            }

            var cat = element.Category;
            if (cat is null) continue;

            long catId = cat.Id.Value;
            if (!DeletableCategoryIds.Contains(catId)) continue;

            // Despinear antes de borrar
            if (element.Pinned)
            {
                try { element.Pinned = false; } catch { /* best effort */ }
            }

            idsToDelete.Add(element.Id);
            byCategory[cat.Name] = byCategory.TryGetValue(cat.Name, out var n) ? n + 1 : 1;
        }

        var deletedIds = new HashSet<long>();
        var failedSamples = new List<string>();

        if (idsToDelete.Count > 0)
        {
            using var tx = new Transaction(doc, "MCP — Clear Project");
            var fo = tx.GetFailureHandlingOptions();
            fo.SetFailuresPreprocessor(new SuppressAllFailuresPreprocessor());
            fo.SetClearAfterRollback(true);
            tx.SetFailureHandlingOptions(fo);
            tx.Start();

            // Estrategia 1: borrar el lote completo (rápido, atómico).
            try
            {
                var batchDeleted = doc.Delete(idsToDelete);
                foreach (var id in batchDeleted) deletedIds.Add(id.Value);
            }
            catch
            {
                // Estrategia 2: uno por uno con try/catch individual.
                foreach (var id in idsToDelete)
                {
                    if (deletedIds.Contains(id.Value)) continue;
                    if (doc.GetElement(id) is null) continue;
                    try
                    {
                        var del = doc.Delete(id);
                        foreach (var d in del) deletedIds.Add(d.Value);
                    }
                    catch (Exception e2)
                    {
                        if (failedSamples.Count < 10)
                            failedSamples.Add($"{id.Value}: {e2.Message}");
                    }
                }
            }

            tx.Commit();
        }

        // Verificar que no queda nada de la whitelist en el modelo.
        var remaining = new FilteredElementCollector(doc)
            .WhereElementIsNotElementType()
            .Where(e => e.Category is not null
                && DeletableCategoryIds.Contains(e.Category.Id.Value))
            .ToList();

        var remainingByCategory = remaining
            .GroupBy(e => e.Category!.Name)
            .ToDictionary(g => g.Key, g => g.Count());

        return new
        {
            status = remaining.Count == 0 ? "cleared" : "partial",
            requested_count = idsToDelete.Count,
            deleted_count = deletedIds.Count,
            failed_count = failedSamples.Count,
            failed_samples = failedSamples.ToArray(),
            remaining_count = remaining.Count,
            remaining_by_category = remainingByCategory,
            deleted_by_category = byCategory,
        };
    }

    /// <summary>Resuelve advertencias y errores no críticos durante el borrado en cascada.</summary>
    private sealed class SuppressAllFailuresPreprocessor : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor a)
        {
            foreach (var f in a.GetFailureMessages())
            {
                var severity = f.GetSeverity();
                if (severity == FailureSeverity.Warning)
                    a.DeleteWarning(f);
                else
                    a.ResolveFailure(f);
            }
            return FailureProcessingResult.Continue;
        }
    }
}
