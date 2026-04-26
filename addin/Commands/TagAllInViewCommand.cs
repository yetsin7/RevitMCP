using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Etiqueta automáticamente todos los elementos de una categoría en la vista
/// que aún no tienen etiqueta. Busca el tipo de etiqueta disponible para
/// la categoría indicada.
///
/// Parámetros:
///   view_id       (int, opcional) — vista destino; usa la activa si se omite.
///   category_name (string) — "Doors","Windows","Rooms","Walls","Floors".
///   leader        (bool, default false) — incluir línea de referencia.
/// </summary>
public sealed class TagAllInViewCommand : IRevitCommand
{
    public string Name => "tag_all_in_view";

    private static readonly Dictionary<string, BuiltInCategory> CategoryMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Doors"]    = BuiltInCategory.OST_Doors,
            ["Windows"]  = BuiltInCategory.OST_Windows,
            ["Rooms"]    = BuiltInCategory.OST_Rooms,
            ["Walls"]    = BuiltInCategory.OST_Walls,
            ["Floors"]   = BuiltInCategory.OST_Floors,
            ["Stairs"]   = BuiltInCategory.OST_Stairs,
            ["Columns"]  = BuiltInCategory.OST_Columns,
            ["Furniture"]= BuiltInCategory.OST_Furniture,
        };

    // Categorías de anotación de etiqueta para cada categoría de modelo
    private static readonly Dictionary<BuiltInCategory, BuiltInCategory> TagCategoryMap = new()
    {
        [BuiltInCategory.OST_Doors]    = BuiltInCategory.OST_DoorTags,
        [BuiltInCategory.OST_Windows]  = BuiltInCategory.OST_WindowTags,
        [BuiltInCategory.OST_Rooms]    = BuiltInCategory.OST_RoomTags,
        [BuiltInCategory.OST_Walls]    = BuiltInCategory.OST_WallTags,
        [BuiltInCategory.OST_Floors]   = BuiltInCategory.OST_FloorTags,
        [BuiltInCategory.OST_Columns]  = BuiltInCategory.OST_ColumnTags,
        [BuiltInCategory.OST_Furniture]= BuiltInCategory.OST_FurnitureTags,
    };

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc   = uiDoc.Document;

        View view;
        if (arguments.TryGetProperty("view_id", out var vidProp))
        {
            view = doc.GetElement(new ElementId(vidProp.GetInt64())) as View
                ?? throw new InvalidOperationException("view_id is not a View.");
        }
        else
        {
            view = uiDoc.ActiveView;
        }

        var catName = arguments.GetProperty("category_name").GetString()
            ?? throw new ArgumentException("category_name is required.");

        if (!CategoryMap.TryGetValue(catName, out var bic))
            throw new ArgumentException($"Unknown category '{catName}'. Valid: {string.Join(", ", CategoryMap.Keys)}");

        bool leader = arguments.TryGetProperty("leader", out var lp) && lp.GetBoolean();

        // Buscar tipo de etiqueta para la categoría
        var tagCat = TagCategoryMap.TryGetValue(bic, out var tc) ? tc : bic;
        var tagType = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .OfCategory(tagCat)
            .Cast<FamilySymbol>()
            .FirstOrDefault();

        if (tagType is null)
            throw new InvalidOperationException($"No tag type found for category '{catName}'. Load a tag family first.");
        if (!tagType.IsActive) { tagType.Activate(); doc.Regenerate(); }

        // Elementos ya etiquetados en esta vista
        // GetTaggedElementIds devuelve IDs de elementos ya etiquetados
        var alreadyTagged = new FilteredElementCollector(doc, view.Id)
            .OfClass(typeof(IndependentTag))
            .Cast<IndependentTag>()
            .SelectMany(t => t.GetTaggedElementIds()
                .Select(link => link.HostElementId))
            .ToHashSet();

        var toTag = new FilteredElementCollector(doc, view.Id)
            .OfCategory(bic)
            .WhereElementIsNotElementType()
            .ToElements()
            .Where(e => !alreadyTagged.Contains(e.Id))
            .ToList();

        var tagged   = new List<long>();
        var warnings = new List<string>();

        using var tx = new Transaction(doc, "MCP — Tag All In View");
        tx.Start();

        foreach (var elem in toTag)
        {
            try
            {
                var bb  = elem.get_BoundingBox(view);
                var pt  = bb != null
                    ? new XYZ((bb.Min.X + bb.Max.X) / 2, (bb.Min.Y + bb.Max.Y) / 2, 0)
                    : XYZ.Zero;

                var tag = IndependentTag.Create(
                    doc, tagType.Id, view.Id,
                    new Reference(elem),
                    leader,
                    TagOrientation.Horizontal,
                    pt);

                tagged.Add(tag.Id.Value);
            }
            catch (Exception ex) { warnings.Add($"{elem.Id.Value}: {ex.Message}"); }
        }

        tx.Commit();

        return new
        {
            status   = "done",
            view_id  = view.Id.Value,
            category = catName,
            tagged   = tagged.Count,
            tag_ids  = tagged,
            skipped  = toTag.Count - tagged.Count,
            warnings = warnings.Count > 0 ? warnings : null
        };
    }
}
