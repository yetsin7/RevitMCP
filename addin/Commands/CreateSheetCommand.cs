using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una nueva lámina (ViewSheet) en el proyecto. Puede usar un
/// cajetín específico por id o nombre; si no se indica, conserva el
/// comportamiento anterior y usa el primer Title Block disponible.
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
        var titleBlockId = arguments.TryGetProperty("title_block_id", out var titleBlockIdArg)
            && titleBlockIdArg.ValueKind is JsonValueKind.Number
                ? titleBlockIdArg.GetInt64()
                : (long?)null;
        var titleBlockName = arguments.TryGetProperty("title_block_name", out var titleBlockNameArg)
            ? titleBlockNameArg.GetString()
            : null;

        var titleBlocks = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .Cast<FamilySymbol>()
            .ToList();

        var titleBlock = ResolveTitleBlock(titleBlocks, titleBlockId, titleBlockName);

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

        return new
        {
            status = "created",
            sheet_id = sheet.Id.Value,
            number = sheet.SheetNumber,
            name = sheet.Name,
            title_block_id = titleBlock?.Id.Value,
            title_block_family = titleBlock?.Family.Name,
            title_block_type = titleBlock?.Name
        };
    }

    private static FamilySymbol? ResolveTitleBlock(
        IReadOnlyList<FamilySymbol> titleBlocks,
        long? titleBlockId,
        string? titleBlockName)
    {
        if (titleBlocks.Count == 0)
            return null;

        if (titleBlockId is long exactId)
        {
            var byId = titleBlocks.FirstOrDefault(tb => tb.Id.Value == exactId);
            return byId ?? throw new InvalidOperationException(
                $"Title block id '{exactId}' not found. Available: {DescribeTitleBlocks(titleBlocks)}");
        }

        if (!string.IsNullOrWhiteSpace(titleBlockName))
        {
            var query = titleBlockName.Trim();
            var exact = titleBlocks.FirstOrDefault(tb =>
                string.Equals(tb.Name, query, StringComparison.OrdinalIgnoreCase)
                || string.Equals(tb.Family.Name, query, StringComparison.OrdinalIgnoreCase)
                || string.Equals($"{tb.Family.Name} : {tb.Name}", query, StringComparison.OrdinalIgnoreCase));

            if (exact is not null)
                return exact;

            var partial = titleBlocks.FirstOrDefault(tb =>
                tb.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || tb.Family.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || $"{tb.Family.Name} : {tb.Name}".Contains(query, StringComparison.OrdinalIgnoreCase));

            return partial ?? throw new InvalidOperationException(
                $"Title block '{query}' not found. Available: {DescribeTitleBlocks(titleBlocks)}");
        }

        return titleBlocks.FirstOrDefault();
    }

    private static string DescribeTitleBlocks(IEnumerable<FamilySymbol> titleBlocks)
    {
        return string.Join(", ", titleBlocks.Select(tb => $"{tb.Id.Value}={tb.Family.Name} : {tb.Name}"));
    }
}
