using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una nota de texto en una vista, en el punto indicado (mm).
/// Usa el primer TextNoteType disponible.
/// view_id es opcional; si se omite usa la vista activa.
/// </summary>
public sealed class CreateTextNoteCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_text_note";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;
        var view = ResolveTargetView(doc, uiDoc, arguments);

        var x = arguments.GetProperty("x_mm").GetDouble() / MillimetersPerFoot;
        var y = arguments.GetProperty("y_mm").GetDouble() / MillimetersPerFoot;
        var text = arguments.GetProperty("text").GetString() ?? string.Empty;

        var textType = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault()
            ?? throw new InvalidOperationException("No TextNoteType available in the project.");

        TextNote note;
        using (var tx = new Transaction(doc, "MCP — Create Text Note"))
        {
            tx.Start();
            var options = new TextNoteOptions(textType.Id) { HorizontalAlignment = HorizontalTextAlignment.Left };
            note = TextNote.Create(doc, view.Id, new XYZ(x, y, 0), text, options);
            tx.Commit();
        }

        return new
        {
            status = "created",
            view_id = view.Id.Value,
            view_name = view.Name,
            text_note_id = note.Id.Value
        };
    }

    private static View ResolveTargetView(Document doc, UIDocument uiDoc, JsonElement arguments)
    {
        if (arguments.TryGetProperty("view_id", out var viewIdProp)
            && viewIdProp.ValueKind is JsonValueKind.Number)
        {
            var viewId = new ElementId(viewIdProp.GetInt64());
            return doc.GetElement(viewId) as View
                ?? throw new InvalidOperationException($"view_id {viewIdProp.GetInt64()} no corresponde a una vista.");
        }

        return uiDoc.ActiveView ?? throw new InvalidOperationException("No active view.");
    }
}
