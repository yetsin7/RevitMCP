using System.IO;
using System.Text.Json;
using System.Xml.Linq;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lee el archivo KeyboardShortcuts.xml del perfil del usuario en Revit
/// y devuelve todas las asignaciones de atajos. Almacena el resultado en
/// caché estática compartida con ExecuteRevitCommandCommand para búsquedas
/// rápidas sin releer el archivo en cada llamada.
/// </summary>
public sealed class ScanKeyboardShortcutsCommand : IRevitCommand
{
    public string Name => "scan_keyboard_shortcuts";

    /// <summary>Mapa atajo → lista de CommandNames (ej: "DR" → ["ID_OBJECTS_DOOR"]).</summary>
    internal static Dictionary<string, List<string>> ShortcutToCommand { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Mapa CommandName → lista de atajos (ej: "ID_OBJECTS_DOOR" → ["DR"]).</summary>
    internal static Dictionary<string, List<string>> CommandToShortcut { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Marca de tiempo del último escaneo exitoso.</summary>
    internal static DateTime LastScanTime { get; private set; } = DateTime.MinValue;

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var xmlPath = FindShortcutsFile();
        if (xmlPath is null)
            throw new InvalidOperationException(
                "No se encontró KeyboardShortcuts.xml en el perfil de Revit. " +
                "Abre Revit al menos una vez para que se genere el archivo.");

        var shortcuts = LoadAndCache(xmlPath);

        return new
        {
            status = "ok",
            file_path = xmlPath,
            last_scan = LastScanTime.ToString("o"),
            total = shortcuts.Count,
            shortcuts
        };
    }

    /// <summary>
    /// Busca el archivo KeyboardShortcuts.xml en la carpeta AppData del usuario
    /// para la versión más reciente de Revit instalada.
    /// </summary>
    internal static string? FindShortcutsFile()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var revitBase = Path.Combine(appData, "Autodesk", "Revit");

        if (!Directory.Exists(revitBase))
            return null;

        // Ordenar descendente para preferir la versión más reciente (2027, 2026...)
        foreach (var dir in Directory.GetDirectories(revitBase, "Autodesk Revit *")
                                     .OrderByDescending(d => d))
        {
            var candidate = Path.Combine(dir, "KeyboardShortcuts.xml");
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    /// <summary>
    /// Parsea el XML, actualiza los mapas de caché y devuelve la lista
    /// de entradas con su nombre de comando y atajos asignados.
    /// </summary>
    internal static List<object> LoadAndCache(string xmlPath)
    {
        var shortcutToCommand = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var commandToShortcut = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var result = new List<object>();

        var doc = XDocument.Load(xmlPath);

        foreach (var item in doc.Descendants("ShortcutItem"))
        {
            var commandName = item.Attribute("CommandName")?.Value ?? "";
            var rawShortcuts = item.Attribute("Shortcuts")?.Value ?? "";

            if (string.IsNullOrWhiteSpace(commandName))
                continue;

            // Los atajos múltiples se separan con '#' en el XML de Revit
            var shortcuts = rawShortcuts
                .Split('#', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .ToList();

            result.Add(new { command_name = commandName, shortcuts });

            commandToShortcut[commandName] = shortcuts;

            foreach (var sc in shortcuts)
            {
                if (!shortcutToCommand.TryGetValue(sc, out var list))
                {
                    list = new List<string>();
                    shortcutToCommand[sc] = list;
                }
                list.Add(commandName);
            }
        }

        ShortcutToCommand = shortcutToCommand;
        CommandToShortcut = commandToShortcut;
        LastScanTime = DateTime.UtcNow;

        return result;
    }
}
