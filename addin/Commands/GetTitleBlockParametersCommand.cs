using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista todos los parámetros disponibles en el cajetín de una lámina,
/// indicando nombre, tipo de almacenamiento y si son de solo lectura.
/// Útil para descubrir los nombres exactos antes de llamar a
/// set_title_block_parameters.
///
/// Parámetros:
///   sheet_id (int, opcional) — lámina específica; usa la primera si se omite.
/// </summary>
public sealed class GetTitleBlockParametersCommand : IRevitCommand
{
    public string Name => "get_title_block_parameters";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        // Obtener la lámina indicada o la primera disponible
        ViewSheet sheet;
        if (arguments.TryGetProperty("sheet_id", out var sidProp))
        {
            sheet = doc.GetElement(new ElementId(sidProp.GetInt64())) as ViewSheet
                ?? throw new InvalidOperationException("sheet_id is not a ViewSheet.");
        }
        else
        {
            sheet = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .FirstOrDefault(s => !s.IsTemplate)
                ?? throw new InvalidOperationException("No sheets found in document.");
        }

        // Parámetros de la ViewSheet
        var sheetParams = CollectParams(sheet);

        // Parámetros del FamilyInstance del cajetín
        var titleBlockInst = new FilteredElementCollector(doc, sheet.Id)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .OfClass(typeof(FamilyInstance))
            .Cast<FamilyInstance>()
            .FirstOrDefault();

        var tbParams = titleBlockInst != null ? CollectParams(titleBlockInst) : new List<object>();

        // Parámetros de ProjectInformation
        var projInfo = doc.ProjectInformation;
        var projParams = CollectParams(projInfo);

        return new
        {
            status            = "ok",
            sheet_id          = sheet.Id.Value,
            sheet_number      = sheet.SheetNumber,
            sheet_params      = sheetParams,
            title_block_params = tbParams,
            project_info_params = projParams
        };
    }

    private static List<object> CollectParams(Element element)
    {
        var list = new List<object>();
        foreach (Parameter p in element.Parameters)
        {
            var def = p.Definition;
            string currentValue = p.StorageType switch
            {
                StorageType.String  => p.AsString() ?? "",
                StorageType.Integer => p.AsInteger().ToString(),
                StorageType.Double  => p.AsDouble().ToString("F4"),
                StorageType.ElementId => p.AsElementId()?.Value.ToString() ?? "-1",
                _ => ""
            };
            list.Add(new
            {
                name         = def.Name,
                storage_type = p.StorageType.ToString(),
                read_only    = p.IsReadOnly,
                current_value = currentValue
            });
        }
        return list.OrderBy(p => ((dynamic)p).name).Cast<object>().ToList();
    }
}
