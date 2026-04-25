using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista las advertencias activas del documento (las mismas que muestra
/// Revit en *Manage → Review Warnings*). Es el primer paso para una
/// auditoría BIM del modelo.
/// </summary>
public sealed class ListRevitWarningsCommand : IRevitCommand
{
    public string Name => "list_revit_warnings";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var warnings = doc.GetWarnings()
            .Select(w => new
            {
                description = w.GetDescriptionText(),
                severity = w.GetSeverity().ToString(),
                element_ids = w.GetFailingElements().Select(id => id.Value).ToArray(),
                has_resolutions = w.HasResolutions()
            })
            .ToList<object>();

        return new { count = warnings.Count, warnings };
    }
}
