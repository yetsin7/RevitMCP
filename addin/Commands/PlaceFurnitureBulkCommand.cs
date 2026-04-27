using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

// Coloca múltiples instancias de familias de mobiliario (o cualquier familia)
// en una sola transacción. Los errores por colocación individual no abortan
// el lote completo; se registran en la lista de resultados.
public sealed class PlaceFurnitureBulkCommand : IRevitCommand
{
    // Factor de conversión: milímetros a pies (unidad interna de Revit)
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "place_furniture_bulk";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        // Leer el array de colocaciones requerido
        if (!arguments.TryGetProperty("placements", out var placementsEl)
            || placementsEl.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException("'placements' array is required.");
        }

        var placements = placementsEl.EnumerateArray().ToList();
        if (placements.Count == 0)
        {
            return new { status = "ok", placed = 0, results = Array.Empty<object>() };
        }

        // Caché de niveles para no consultar el documento en cada iteración
        var levelCache = new Dictionary<string, Level>(StringComparer.OrdinalIgnoreCase);

        var results = new List<object>();

        // Una sola transacción para todo el lote — más eficiente y atómico
        using (var tx = new Transaction(doc, "MCP — Place Furniture Bulk"))
        {
            tx.Start();

            foreach (var entry in placements)
            {
                // Leer parámetros del objeto de colocación individual
                if (!entry.TryGetProperty("family_type_id", out var typeIdEl))
                {
                    results.Add(new { status = "skipped", reason = "missing family_type_id" });
                    continue;
                }

                long rawTypeId;
                try { rawTypeId = typeIdEl.GetInt64(); }
                catch
                {
                    results.Add(new { status = "skipped", family_type_id = (long?)null, reason = "family_type_id is not a valid int64" });
                    continue;
                }

                var typeId = new ElementId(rawTypeId);

                // Verificar que el elemento sea un FamilySymbol
                if (doc.GetElement(typeId) is not FamilySymbol symbol)
                {
                    results.Add(new { status = "skipped", family_type_id = rawTypeId, reason = $"Element {rawTypeId} is not a FamilySymbol" });
                    continue;
                }

                // Coordenadas de colocación en pies
                double xFt, yFt;
                try
                {
                    xFt = entry.GetProperty("x_mm").GetDouble() * MmToFt;
                    yFt = entry.GetProperty("y_mm").GetDouble() * MmToFt;
                }
                catch
                {
                    results.Add(new { status = "skipped", family_type_id = rawTypeId, reason = "x_mm or y_mm missing or invalid" });
                    continue;
                }

                // Nivel de colocación (requerido)
                if (!entry.TryGetProperty("level_name", out var levelNameEl))
                {
                    results.Add(new { status = "skipped", family_type_id = rawTypeId, reason = "missing level_name" });
                    continue;
                }

                var levelName = levelNameEl.GetString() ?? "";
                Level? level;
                try { level = ResolveLevel(doc, levelCache, levelName); }
                catch (Exception ex)
                {
                    results.Add(new { status = "skipped", family_type_id = rawTypeId, reason = ex.Message });
                    continue;
                }

                // Rotación opcional en grados (0 por defecto)
                var rotationDeg = entry.TryGetProperty("rotation_degrees", out var rotEl)
                    ? rotEl.GetDouble()
                    : 0.0;
                var rotationRad = rotationDeg * Math.PI / 180.0;

                // Intentar colocar la instancia; capturar errores individuales
                try
                {
                    if (!symbol.IsActive)
                    {
                        symbol.Activate();
                        doc.Regenerate();
                    }

                    // Punto de inserción: Z = elevación del nivel
                    var insertionPoint = new XYZ(xFt, yFt, level.Elevation);

                    var instance = doc.Create.NewFamilyInstance(
                        insertionPoint, symbol, level, StructuralType.NonStructural);

                    // Aplicar rotación alrededor del eje Z que pasa por el punto de inserción
                    if (Math.Abs(rotationRad) > 1e-9)
                    {
                        var axis = Line.CreateBound(
                            new XYZ(xFt, yFt, level.Elevation),
                            new XYZ(xFt, yFt, level.Elevation + 1.0));
                        ElementTransformUtils.RotateElement(doc, instance.Id, axis, rotationRad);
                    }

                    results.Add(new
                    {
                        status          = "placed",
                        instance_id     = instance.Id.Value,
                        family_type_id  = rawTypeId,
                        family_type     = symbol.Name,
                        level           = level.Name,
                        x_mm            = Math.Round(xFt / MmToFt, 0),
                        y_mm            = Math.Round(yFt / MmToFt, 0),
                        rotation_degrees = rotationDeg
                    });
                }
                catch (Exception ex)
                {
                    // No abortar — registrar el fallo y continuar con el siguiente
                    results.Add(new
                    {
                        status         = "failed",
                        family_type_id = rawTypeId,
                        reason         = ex.Message
                    });
                }
            }

            tx.Commit();
        }

        // Contar cuántos se colocaron con éxito
        int placedCount = results.Count(r =>
        {
            var statusProp = r.GetType().GetProperty("status");
            return statusProp?.GetValue(r) as string == "placed";
        });

        return new
        {
            status  = "ok",
            total   = placements.Count,
            placed  = placedCount,
            skipped = placements.Count - placedCount,
            results
        };
    }

    // Resuelve un nivel por nombre usando una caché local para el lote.
    // Lanza InvalidOperationException si el nivel no existe en el documento.
    private static Level ResolveLevel(
        Document doc,
        Dictionary<string, Level> cache,
        string levelName)
    {
        if (cache.TryGetValue(levelName, out var cached))
            return cached;

        var level = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .FirstOrDefault(l => string.Equals(l.Name, levelName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{levelName}' not found.");

        cache[levelName] = level;
        return level;
    }
}
