using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Rellena los parámetros del cajetín (Title Block) de una lámina.
/// Los parámetros se indican como un mapa nombre→valor. Soporta tanto
/// parámetros del cajetín como de la propia ViewSheet (SheetNumber, Name).
/// También puede actualizar todas las láminas del proyecto a la vez con
/// parámetros compartidos (nombre de proyecto, empresa, etc.).
///
/// Parámetros:
///   sheet_id   (int, opcional) — lámina específica. Si se omite aplica a todas.
///   params     (object) — mapa de nombre de parámetro → valor string.
///   all_sheets (bool, default false) — aplicar a todas las láminas.
/// </summary>
public sealed class SetTitleBlockParametersCommand : IRevitCommand
{
    public string Name => "set_title_block_parameters";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        if (!arguments.TryGetProperty("params", out var paramsProp) ||
            paramsProp.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("'params' must be an object map of parameter_name: value.");

        var paramMap = paramsProp.EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString() ?? "");

        // Determinar qué láminas actualizar
        IEnumerable<ViewSheet> sheets;
        bool allSheets = arguments.TryGetProperty("all_sheets", out var asp) && asp.GetBoolean();

        if (allSheets || !arguments.TryGetProperty("sheet_id", out _))
        {
            sheets = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .Where(s => !s.IsTemplate);
        }
        else
        {
            var sheetId = new ElementId(arguments.GetProperty("sheet_id").GetInt64());
            var sheet   = doc.GetElement(sheetId) as ViewSheet
                ?? throw new InvalidOperationException($"Element {sheetId.Value} is not a ViewSheet.");
            sheets = new[] { sheet };
        }

        var updated  = new List<object>();
        var warnings = new List<string>();

        using var tx = new Transaction(doc, "MCP — Set Title Block Parameters");
        tx.Start();

        foreach (var sheet in sheets)
        {
            var setInSheet = new List<string>();

            // Primero buscar en el FamilyInstance del cajetín
            var titleBlockInst = new FilteredElementCollector(doc, sheet.Id)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .OfClass(typeof(FamilyInstance))
                .Cast<FamilyInstance>()
                .FirstOrDefault();

            foreach (var (paramName, value) in paramMap)
            {
                bool found = false;

                // 1) Intentar en la ViewSheet directamente
                found = TrySetParam(sheet, paramName, value, warnings, sheet.SheetNumber);
                if (found) { setInSheet.Add(paramName); continue; }

                // 2) Intentar en el FamilyInstance del cajetín
                if (titleBlockInst != null)
                {
                    found = TrySetParam(titleBlockInst, paramName, value, warnings, sheet.SheetNumber);
                    if (found) { setInSheet.Add(paramName); }
                }
            }

            updated.Add(new { sheet_id = sheet.Id.Value, number = sheet.SheetNumber, name = sheet.Name, set = setInSheet });
        }

        tx.Commit();

        return new
        {
            status   = "done",
            updated,
            warnings = warnings.Count > 0 ? warnings : null
        };
    }

    private static bool TrySetParam(Element element, string paramName, string value,
        List<string> warnings, string sheetLabel)
    {
        // Buscar por nombre exacto primero
        var param = element.LookupParameter(paramName);

        // Buscar case-insensitive si no encontró
        if (param == null)
        {
            foreach (Parameter p in element.Parameters)
            {
                if (string.Equals(p.Definition.Name, paramName, StringComparison.OrdinalIgnoreCase))
                {
                    param = p;
                    break;
                }
            }
        }

        if (param == null) return false;
        if (param.IsReadOnly) return false;

        try
        {
            switch (param.StorageType)
            {
                case StorageType.String:
                    param.Set(value);
                    break;
                case StorageType.Integer:
                    if (int.TryParse(value, out var intVal))
                        param.Set(intVal);
                    break;
                case StorageType.Double:
                    if (double.TryParse(value, System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out var dblVal))
                        param.Set(dblVal);
                    break;
                default:
                    return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            warnings.Add($"Sheet {sheetLabel} / {paramName}: {ex.Message}");
            return false;
        }
    }
}
