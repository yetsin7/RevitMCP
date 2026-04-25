using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve los elementos actualmente seleccionados por el usuario en la
/// UI de Revit. Permite frases como "borra esto", "mueve este muro 2m":
/// la IA pide la selección, recibe los IDs y razona sobre ellos sin
/// que el usuario tenga que tipear los IDs.
/// </summary>
public sealed class GetCurrentSelectionCommand : IRevitCommand
{
    public string Name => "get_current_selection";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        var elements = uiDoc.Selection.GetElementIds()
            .Select(id =>
            {
                var el = doc.GetElement(id);
                return new
                {
                    id = id.Value,
                    label = ElementSummaryBuilder.BuildLabel(doc, el),
                    name = el?.Name,
                    category = el?.Category?.Name,
                    type = el?.GetType().Name
                };
            })
            .ToList<object>();

        return new
        {
            count = elements.Count,
            elements,
            view = uiDoc.ActiveView?.Name
        };
    }
}
