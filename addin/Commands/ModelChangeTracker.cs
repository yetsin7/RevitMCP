using System.IO;

namespace RevitMcp.AddIn.Commands;

// Registra mutaciones del modelo Revit para activar capturas automáticas
// y rastrea las imágenes exportadas para eliminarlas al cerrar Revit.
internal static class ModelChangeTracker
{
    private static int _mutationCount = 0;
    private static readonly HashSet<string> _trackedFiles = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> _trackedDirs  = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _lock = new();

    // Prefijos de comandos que cuentan como mutación del modelo
    private static readonly string[] MutationPrefixes =
    {
        "create_", "delete_", "place_", "move_", "copy_", "rotate_", "mirror_",
        "set_", "batch_", "join_", "auto_", "assign_", "apply_", "generate_",
        "import_", "load_", "duplicate_", "rename_", "configure_"
    };

    public static int MutationCount => _mutationCount;

    public static void RecordMutation(string commandName)
    {
        if (IsMutationCommand(commandName))
            Interlocked.Increment(ref _mutationCount);
    }

    public static void ResetMutationCount() => Interlocked.Exchange(ref _mutationCount, 0);

    // Registra un archivo exportado para limpieza al cerrar Revit
    public static void TrackFile(string path)
    {
        lock (_lock) { _trackedFiles.Add(path); }
    }

    // Registra un directorio de capturas para limpieza al cerrar Revit
    public static void TrackDirectory(string dir)
    {
        lock (_lock) { _trackedDirs.Add(dir); }
    }

    // Elimina todos los archivos y directorios rastreados — llamar desde OnShutdown
    public static void CleanupAll()
    {
        List<string> files, dirs;
        lock (_lock)
        {
            files = _trackedFiles.ToList();
            dirs  = _trackedDirs.ToList();
            _trackedFiles.Clear();
            _trackedDirs.Clear();
        }

        foreach (var f in files)
        {
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        }

        foreach (var d in dirs)
        {
            try
            {
                if (Directory.Exists(d))
                    Directory.Delete(d, recursive: true);
            }
            catch { }
        }
    }

    private static bool IsMutationCommand(string commandName)
    {
        foreach (var prefix in MutationPrefixes)
            if (commandName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
}
