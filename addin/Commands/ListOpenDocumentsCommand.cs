using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista los documentos abiertos en la sesion actual de Revit.
/// </summary>
public sealed class ListOpenDocumentsCommand : IRevitCommand
{
    public string Name => "list_open_documents";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var activeDoc = application.ActiveUIDocument?.Document;

        var documents = application.Application.Documents
            .Cast<Autodesk.Revit.DB.Document>()
            .Select(doc => new
            {
                title = doc.Title,
                path = doc.PathName,
                is_active = activeDoc is not null && doc.Equals(activeDoc),
                is_family_document = doc.IsFamilyDocument,
                is_read_only = doc.IsReadOnly
            })
            .OrderByDescending(d => d.is_active)
            .ThenBy(d => d.title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new
        {
            status = "ok",
            count = documents.Count,
            active_title = activeDoc?.Title,
            active_path = activeDoc?.PathName,
            documents
        };
    }
}
