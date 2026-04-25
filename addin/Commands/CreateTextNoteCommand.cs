using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una nota de texto en la vista activa, en el punto indicado (mm).
/// Usa el primer TextNoteType disponible.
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
            note = TextNote.Create(doc, uiDoc.ActiveView.Id, new XYZ(x, y, 0), text, options);
            tx.Commit();
        }

        return new { status = "created", text_note_id = note.Id.Value };
    }
}
