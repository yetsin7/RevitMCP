namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Encola parámetros de creación de habitaciones para ejecutarlos en OnIdling,
/// donde UIDocument.ActiveView puede asignarse de forma fiable en Revit 2027.
/// doc.Create.NewRoom(Level, UV) y NewRooms2(Level) requieren un FloorPlan activo
/// que no puede garantizarse desde IExternalEventHandler.Execute().
/// </summary>
internal static class PendingRoomCreation
{
    // Solicitud de habitación individual
    public static bool IsQueued { get; set; }
    public static string? LevelName { get; set; }
    public static double X_ft { get; set; }
    public static double Y_ft { get; set; }
    public static string? Name { get; set; }
    public static string? Number { get; set; }

    // Solicitud de habitaciones automáticas (NewRooms2)
    public static bool IsAutoQueued { get; set; }
    public static string? AutoLevelName { get; set; }

    // Resultado escrito por OnIdling — leído en el siguiente Execute() y borrado
    public static object? Result { get; set; }

    // true cuando ya se intentó activar la vista — el siguiente Idling crea habitaciones sin verificar
    public static bool ViewActivated { get; set; }

    // Contador de reintentos de activación de vista ("temporarily disabled")
    public static int ViewActivationRetries { get; set; }

    public static void ClearRequest()
    {
        IsQueued              = false;
        IsAutoQueued          = false;
        LevelName             = null;
        AutoLevelName         = null;
        X_ft                  = 0;
        Y_ft                  = 0;
        Name                  = null;
        Number                = null;
        ViewActivated         = false;
        ViewActivationRetries = 0;
    }
}
