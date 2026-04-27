using System.Text.Json;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Ejecuta un comando nativo de la UI de Revit usando UIApplication.PostCommand.
/// Acepta el nombre interno del comando (ej: "ID_OBJECTS_DOOR") o la tecla de
/// acceso rápido configurada por el usuario (ej: "DR"). Si el mapa de atajos
/// no está en caché, lo escanea automáticamente antes de resolver el comando.
///
/// PostCommand activa la herramienta en la UI de Revit (entra en el modo de
/// colocación o ejecución nativo) igual que si el usuario presionara el atajo.
/// La operación se encola para ejecutarse tras el retorno del ExternalEvent.
/// </summary>
public sealed class ExecuteRevitCommandCommand : IRevitCommand
{
    public string Name => "execute_revit_command";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var shortcut = arguments.TryGetProperty("shortcut", out var scProp)
            ? scProp.GetString()?.Trim()
            : null;

        var commandName = arguments.TryGetProperty("command_name", out var cnProp)
            ? cnProp.GetString()?.Trim()
            : null;

        if (string.IsNullOrEmpty(shortcut) && string.IsNullOrEmpty(commandName))
            throw new ArgumentException("Se requiere al menos 'shortcut' o 'command_name'.");

        // Auto-escanear si los mapas de caché están vacíos
        EnsureShortcutsLoaded();

        // Resolver el CommandName desde el atajo si no se proporcionó directamente
        string resolvedCommandName = ResolveCommandName(shortcut, commandName);

        // Buscar el ID en la API de Revit
        var revitCommandId = RevitCommandId.LookupCommandId(resolvedCommandName);
        if (revitCommandId is null)
            throw new InvalidOperationException(
                $"Revit no reconoce el comando '{resolvedCommandName}'. " +
                "Verifica que el nombre sea correcto (ej: 'ID_OBJECTS_DOOR').");

        // Verificar que el comando puede publicarse en el contexto actual
        if (!application.CanPostCommand(revitCommandId))
            throw new InvalidOperationException(
                $"El comando '{resolvedCommandName}' no puede ejecutarse ahora. " +
                "Puede que requiera un documento activo, una vista específica o " +
                "no estar disponible en el contexto actual.");

        application.PostCommand(revitCommandId);

        var allShortcuts = ScanKeyboardShortcutsCommand.CommandToShortcut
            .TryGetValue(resolvedCommandName, out var sc) ? sc : new List<string>();

        return new
        {
            status = "posted",
            command_name = resolvedCommandName,
            shortcut_used = shortcut,
            all_shortcuts = allShortcuts,
            note = "El comando fue enviado a la cola de Revit y se activará inmediatamente."
        };
    }

    /// <summary>
    /// Carga los atajos desde el XML si todavía no están en caché.
    /// Falla silenciosamente si el archivo no existe.
    /// </summary>
    private static void EnsureShortcutsLoaded()
    {
        if (ScanKeyboardShortcutsCommand.ShortcutToCommand.Count > 0)
            return;

        var xmlPath = ScanKeyboardShortcutsCommand.FindShortcutsFile();
        if (xmlPath is not null)
            ScanKeyboardShortcutsCommand.LoadAndCache(xmlPath);
    }

    /// <summary>
    /// Devuelve el CommandName de Revit a partir del atajo o del nombre directo.
    /// Si se da atajo busca en el mapa; si no encuentra, lo intenta directamente
    /// por si el usuario escribió el CommandName en el campo shortcut.
    /// </summary>
    private static string ResolveCommandName(string? shortcut, string? commandName)
    {
        if (!string.IsNullOrEmpty(commandName))
            return commandName;

        // Buscar por atajo exacto (case-insensitive)
        if (ScanKeyboardShortcutsCommand.ShortcutToCommand.TryGetValue(shortcut!, out var candidates)
            && candidates.Count > 0)
            return candidates[0];

        // Fallback: tratar el atajo directamente como CommandName
        // (el usuario pudo escribir "ID_OBJECTS_DOOR" en el campo shortcut)
        return shortcut!;
    }
}
