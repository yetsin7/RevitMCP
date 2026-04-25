using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una etiqueta (tag) sobre un elemento en la vista activa. La
/// etiqueta usa el primer TagType disponible para la categoría del
/// elemento. La posición es opcional; si se omite se usa el centro del
/// bounding box del elemento.
/// </summary>
public sealed class CreateTagCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_tag";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;
        var view = uiDoc.ActiveView;

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var element = doc.GetElement(elementId)
            ?? throw new InvalidOperationException($"Element {elementId.Value} not found.");

        XYZ tagLocation;
        if (arguments.TryGetProperty("x_mm", out var xEl) && arguments.TryGetProperty("y_mm", out var yEl))
        {
            tagLocation = new XYZ(xEl.GetDouble() / MillimetersPerFoot, yEl.GetDouble() / MillimetersPerFoot, 0);
        }
        else
        {
            var bb = element.get_BoundingBox(view) ?? element.get_BoundingBox(null)
                ?? throw new InvalidOperationException("Element has no bounding box.");
            tagLocation = (bb.Min + bb.Max) * 0.5;
        }

        IndependentTag tag;
        using (var tx = new Transaction(doc, "MCP — Create Tag"))
        {
            tx.Start();
            tag = IndependentTag.Create(doc, view.Id, new Reference(element), false, TagMode.TM_ADDBY_CATEGORY, TagOrientation.Horizontal, tagLocation);
            tx.Commit();
        }

        return new { status = "created", tag_id = tag.Id.Value, tagged_element_id = elementId.Value };
    }
}
