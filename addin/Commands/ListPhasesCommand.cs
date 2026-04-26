using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista todas las fases del proyecto ordenadas por secuencia.
/// </summary>
public sealed class ListPhasesCommand : IRevitCommand
{
    public string Name => "list_phases";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var phases = new FilteredElementCollector(doc)
            .OfClass(typeof(Phase))
            .Cast<Phase>()
            .OrderBy(p => p.get_Parameter(BuiltInParameter.PHASE_SEQUENCE_NUMBER)?.AsInteger() ?? 0)
            .Select(p => new
            {
                phase_id = p.Id.Value,
                name     = p.Name,
                sequence = p.get_Parameter(BuiltInParameter.PHASE_SEQUENCE_NUMBER)?.AsInteger() ?? 0
            })
            .ToList();

        return new { status = "ok", count = phases.Count, phases };
    }
}
