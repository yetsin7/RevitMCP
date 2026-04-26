using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista todas las revisiones del proyecto con sus fechas y láminas asignadas.
/// </summary>
public sealed class ListRevisionsCommand : IRevitCommand
{
    public string Name => "list_revisions";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var revisions = Revision.GetAllRevisionIds(doc)
            .Select(id => doc.GetElement(id) as Revision)
            .Where(r => r != null)
            .Select(r =>
            {
                var sheets = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewSheet))
                    .Cast<ViewSheet>()
                    .Where(s => s.GetAllRevisionIds().Contains(r!.Id))
                    .Select(s => new { s.Id.Value, s.SheetNumber, s.Name })
                    .ToList();

                return new
                {
                    revision_id   = r!.Id.Value,
                    seq_number    = r.SequenceNumber,
                    revision_date = r.RevisionDate,
                    description   = r.Description,
                    issued_by     = r.IssuedBy,
                    issued_to     = r.IssuedTo,
                    visible       = r.Visibility != RevisionVisibility.Hidden,
                    sheets        = sheets.Select(s => new { sheet_id = s.Value, sheet_number = s.SheetNumber, sheet_name = s.Name }).ToList()
                };
            })
            .ToList();

        return new { status = "ok", count = revisions.Count, revisions };
    }
}
