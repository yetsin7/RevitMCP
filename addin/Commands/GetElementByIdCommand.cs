using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve la metadata básica de un elemento por su id: nombre, categoría,
/// tipo y nivel asociado. Es el punto de entrada típico cuando la IA tiene
/// un id y quiere saber con qué está tratando antes de modificarlo.
/// </summary>
public sealed class GetElementByIdCommand : IRevitCommand
{
    public string Name => "get_element_by_id";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var element = doc.GetElement(elementId)
            ?? throw new InvalidOperationException($"Element {elementId.Value} not found.");

        var typeId = element.GetTypeId();
        var typeName = typeId != ElementId.InvalidElementId ? doc.GetElement(typeId)?.Name : null;
        var levelId = element.LevelId;
        var levelName = levelId != ElementId.InvalidElementId ? doc.GetElement(levelId)?.Name : null;

        return new
        {
            element_id = elementId.Value,
            label = ElementSummaryBuilder.BuildLabel(doc, element),
            name = element.Name,
            category = element.Category?.Name,
            class_name = element.GetType().Name,
            type_name = typeName,
            type_id = typeId.Value,
            level_name = levelName,
            level_id = levelId.Value,
            is_pinned = element.Pinned
        };
    }
}
