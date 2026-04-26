using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Activa (abre en pantalla) una vista del proyecto por nombre o por ID.
/// Parámetros: view_name (string) — nombre exacto o parcial.
///             view_id   (number, opcional) — ID del elemento; tiene precedencia.
/// </summary>
public sealed class ActivateViewCommand : IRevitCommand
{
    public string Name => "activate_view";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uidoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");

        var doc = uidoc.Document;

        View? target = null;

        if (arguments.TryGetProperty("view_id", out var idProp))
        {
            var id = new ElementId(idProp.GetInt64());
            target = doc.GetElement(id) as View
                ?? throw new ArgumentException($"No se encontró vista con ID {idProp.GetInt64()}.");
        }
        else
        {
            var name = arguments.TryGetProperty("view_name", out var nameProp)
                ? nameProp.GetString() ?? ""
                : throw new ArgumentException("Se requiere 'view_name' o 'view_id'.");

            // Solo busca en vistas que se pueden abrir (no en templates ni de sistema)
            var allViews = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate)
                .ToList();

            target = allViews.FirstOrDefault(v =>
                        string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))
                  ?? allViews.FirstOrDefault(v =>
                        v.Name.Contains(name, StringComparison.OrdinalIgnoreCase));

            if (target is null)
                throw new ArgumentException($"No se encontró vista que coincida con '{name}'.");
        }

        // En Revit 2027 asignar UIDocument.ActiveView desde IExternalEventHandler
        // lanza "Operation is not valid due to the current state of the object".
        // Se encola el ElementId y el evento Idling (App.cs → OnIdling) aplica
        // la activación en el siguiente ciclo seguro del hilo principal.
        PendingViewActivation.ViewId = target.Id;

        return new
        {
            status    = "queued",
            view_id   = target.Id.Value,
            view_name = target.Name,
            view_type = target.ViewType.ToString()
        };
    }
}
