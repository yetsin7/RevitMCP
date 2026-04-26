using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una revisión en el proyecto para control de emisión de planos.
/// Aparece en la tabla de revisiones del bloque de título.
/// Para asociar la revisión a una lámina, coloca una nube de revisión o
/// usa el menú Gestionar → Revisiones → Asignar a lámina en Revit.
///
/// Parámetros:
///   revision_date    (string) — fecha de la revisión (p.ej. "2026-04-25").
///   description      (string) — descripción/nota de la revisión.
///   issued_by        (string, opcional) — nombre del emisor.
///   issued_to        (string, opcional) — destinatario.
/// </summary>
public sealed class CreateRevisionCommand : IRevitCommand
{
    public string Name => "create_revision";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var revDate  = arguments.GetProperty("revision_date").GetString() ?? "";
        var desc     = arguments.GetProperty("description").GetString() ?? "";
        var issuedBy = arguments.TryGetProperty("issued_by", out var ibp) ? ibp.GetString() ?? "" : "";
        var issuedTo = arguments.TryGetProperty("issued_to", out var itp) ? itp.GetString() ?? "" : "";

        Revision rev;
        using var tx = new Transaction(doc, "MCP — Create Revision");
        tx.Start();

        rev = Revision.Create(doc);
        rev.RevisionDate = revDate;
        rev.Description  = desc;
        rev.IssuedBy     = issuedBy;
        rev.IssuedTo     = issuedTo;

        tx.Commit();

        return new
        {
            status        = "created",
            revision_id   = rev.Id.Value,
            revision_date = rev.RevisionDate,
            description   = rev.Description,
            issued_by     = rev.IssuedBy,
            issued_to     = rev.IssuedTo,
            seq_number    = rev.SequenceNumber
        };
    }
}
