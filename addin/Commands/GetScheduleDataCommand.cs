using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lee los datos de una tabla de planificación existente y los devuelve
/// como JSON estructurado (cabeceras + filas). Útil para extraer
/// cantidades y preparar presupuestos fuera de Revit.
///
/// Parámetros:
///   schedule_id (int) — ElementId de la ViewSchedule.
///   max_rows    (int, default 500) — límite de filas a devolver.
/// </summary>
public sealed class GetScheduleDataCommand : IRevitCommand
{
    public string Name => "get_schedule_data";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var scheduleId = new ElementId(arguments.GetProperty("schedule_id").GetInt64());
        var schedule   = doc.GetElement(scheduleId) as ViewSchedule
            ?? throw new InvalidOperationException($"Element {scheduleId.Value} is not a ViewSchedule.");

        var maxRows = arguments.TryGetProperty("max_rows", out var mrp) ? mrp.GetInt32() : 500;

        var tableData   = schedule.GetTableData();
        var bodySection = tableData.GetSectionData(SectionType.Body);

        int rowCount = bodySection.NumberOfRows;
        int colCount = bodySection.NumberOfColumns;

        // Leer encabezados (primera sección de encabezado)
        var headerSection = tableData.GetSectionData(SectionType.Header);
        var headers = new List<string>();
        if (headerSection != null && headerSection.NumberOfRows > 0)
        {
            int hRow = headerSection.NumberOfRows - 1; // última fila del encabezado
            for (int c = 0; c < headerSection.NumberOfColumns; c++)
                headers.Add(schedule.GetCellText(SectionType.Header, hRow, c));
        }

        // Si no hay encabezados separados, leer primera fila del body
        if (headers.Count == 0 && rowCount > 0)
        {
            for (int c = 0; c < colCount; c++)
                headers.Add(schedule.GetCellText(SectionType.Body, 0, c));
        }

        // Leer filas de datos
        var rows = new List<List<string>>();
        int startRow = (headers.Count > 0 && headerSection == null) ? 1 : 0;
        int endRow   = Math.Min(rowCount, startRow + maxRows);

        for (int r = startRow; r < endRow; r++)
        {
            var row = new List<string>();
            for (int c = 0; c < colCount; c++)
                row.Add(schedule.GetCellText(SectionType.Body, r, c));
            // Omitir filas completamente vacías
            if (row.Any(cell => !string.IsNullOrWhiteSpace(cell)))
                rows.Add(row);
        }

        return new
        {
            status        = "ok",
            schedule_id   = scheduleId.Value,
            schedule_name = schedule.Name,
            column_count  = colCount,
            row_count     = rows.Count,
            headers,
            rows
        };
    }
}
