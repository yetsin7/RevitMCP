using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una nueva lámina (ViewSheet) en el proyecto. Usa el primer
/// FamilySymbol con categoría Title Blocks disponible. Si no hay título
/// cargado, crea la lámina sin él.
/// </summary>
public sealed class CreateSheetCommand : IRevitCommand
{
    public string Name => "create_sheet";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var number = arguments.GetProperty("number").GetString()
            ?? throw new ArgumentException("Argument 'number' is required.");
        var name = arguments.GetProperty("name").GetString()
            ?? throw new ArgumentException("Argument 'name' is required.");

        var titleBlock = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .Cast<FamilySymbol>()
            .FirstOrDefault();

        ViewSheet sheet;
        using (var tx = new Transaction(doc, "MCP — Create Sheet"))
        {
            tx.Start();
            if (titleBlock is not null)
            {
                if (!titleBlock.IsActive) titleBlock.Activate();
                doc.Regenerate();
                sheet = ViewSheet.Create(doc, titleBlock.Id);
            }
            else
            {
                sheet = ViewSheet.Create(doc, ElementId.InvalidElementId);
            }
            sheet.SheetNumber = number;
            sheet.Name = name;
            tx.Commit();
        }

        return new { status = "created", sheet_id = sheet.Id.Value, number = sheet.SheetNumber, name = sheet.Name };
    }
}
