using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using RevitMcp.AddIn.Chat;
using RevitMcp.AddIn.Commands;
using RevitMcp.AddIn.Dispatching;
using RevitMcp.AddIn.Http;

namespace RevitMcp.AddIn;

/// <summary>
/// Punto de entrada del add-in. Implementa <see cref="IExternalApplication"/>
/// para que Revit lo cargue al inicio. Levanta el servidor HTTP local y
/// registra el <see cref="ExternalEvent"/> que ejecuta los comandos en el
/// hilo principal de Revit.
/// </summary>
public sealed class RevitMcpApplication : IExternalApplication
{
    private const int DefaultPort = 8765;

    private HttpServer? _httpServer;
    private CommandDispatcher? _dispatcher;
    private static RevitMcpApplication? _current;
    private static Autodesk.Revit.DB.Document? _lastActiveDoc;

    // true mientras OnIdling ejecuta creación de habitaciones — permite auto-cerrar diálogos
    private static bool _isIdlingCreatingRooms;

    // P/Invoke para traer la ventana de Revit al frente tras activar una vista
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    private const int SwRestore = 9;

    /// <summary>
    /// Invocado por Revit al arrancar. Inicializa el registro de comandos,
    /// el dispatcher (vinculado a un ExternalEvent), el servidor HTTP y
    /// crea el panel de cinta con el botón de estado.
    /// </summary>
    public Result OnStartup(UIControlledApplication application)
    {
        try
        {
            _current = this;
            var registry = new CommandRegistry();
            RegisterBuiltInCommands(registry);

            _dispatcher = new CommandDispatcher(registry);
            var externalEvent = ExternalEvent.Create(_dispatcher);
            _dispatcher.AttachExternalEvent(externalEvent);

            _httpServer = new HttpServer(DefaultPort, _dispatcher);
            _httpServer.Start();

            // Auto-acepta diálogos modales de Revit solo durante comandos MCP
            application.DialogBoxShowing += OnDialogBoxShowing;

            // Activa vistas diferidas: UIDocument.ActiveView no puede asignarse
            // desde IExternalEventHandler.Execute() en Revit 2027; se encola el
            // ElementId y se aplica aquí, en el siguiente ciclo Idling.
            application.Idling += OnIdling;

            RegisterMauCodeChat(application, _dispatcher);
            CreateRibbonUi(application);

            // Escanear atajos de teclado del usuario en segundo plano para que
            // execute_revit_command los tenga disponibles desde el primer uso.
            Task.Run(() =>
            {
                var xmlPath = Commands.ScanKeyboardShortcutsCommand.FindShortcutsFile();
                if (xmlPath is not null)
                    Commands.ScanKeyboardShortcutsCommand.LoadAndCache(xmlPath);
            });

            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            TaskDialog.Show("Revit MCP", $"Failed to start MCP bridge:\n{ex.Message}");
            return Result.Failed;
        }
    }

    /// <summary>
    /// Crea un panel "MCP" dentro de la pestaña Complementos con un único
    /// botón que actúa como indicador visual del estado del bridge.
    /// El click no abre diálogos: el icono y el texto comunican el estado.
    /// </summary>
    private static void CreateRibbonUi(UIControlledApplication application)
    {
        var panel = application.CreateRibbonPanel("MCP");
        var assemblyPath = typeof(RevitMcpApplication).Assembly.Location;

        var statusButton = new PushButtonData(
            name: "RevitMcpStatus",
            text: "Activo",
            assemblyName: assemblyPath,
            className: "RevitMcp.AddIn.UI.StatusCommand")
        {
            ToolTip = "Bridge MCP activo en http://127.0.0.1:8765",
            LongDescription =
                "El add-in está cargado y escuchando órdenes del cliente IA " +
                "(Claude, OpenAI, Ollama). Si la IA reporta que no puede conectar, " +
                "reinicia Revit."
        };

        var largeIcon = LoadEmbeddedIcon("RevitMcp.AddIn.Resources.mcp_active_32.png");
        var smallIcon = LoadEmbeddedIcon("RevitMcp.AddIn.Resources.mcp_active_16.png");
        if (largeIcon is not null) statusButton.LargeImage = largeIcon;
        if (smallIcon is not null) statusButton.Image = smallIcon;

        // Botón "Mau Code" — abre el panel de chat anclable.
        var chatButton = new PushButtonData(
            name: "RevitAIChat",
            text: "Revit AI",
            assemblyName: assemblyPath,
            className: "RevitMcp.AddIn.UI.OpenChatPaneCommand")
        {
            ToolTip = "Abre el panel de chat con la IA dentro de Revit.",
            LongDescription =
                "Revit AI — chatea en español para crear, modificar y analizar el " +
                "modelo. Alterna entre Claude/OpenAI por suscripción o API key."
        };
        if (largeIcon is not null) chatButton.LargeImage = largeIcon;
        if (smallIcon is not null) chatButton.Image = smallIcon;

        panel.AddItem(statusButton);
        panel.AddItem(chatButton);
    }

    /// <summary>
    /// Carga la configuración del chat, construye el orquestador (si hay
    /// API key) y registra el DockablePane "Mau Code para Revit". El panel
    /// queda oculto por defecto y se abre desde el botón de la cinta.
    /// </summary>
    private static void RegisterMauCodeChat(UIControlledApplication application, CommandDispatcher dispatcher)
    {
        var config = ChatConfig.Load();
        var welcomeMessage = BuildWelcomeMessage(config);
        var viewModel = new ChatViewModel(config, new ChatBackendFactory(dispatcher), welcomeMessage);
        var pane = new ChatPane(viewModel);
        var provider = new ChatPaneProvider(pane);

        application.RegisterDockablePane(ChatPaneIds.RevitAIChat, "Revit AI", provider);
    }

    /// <summary>Mensaje de bienvenida según el modo y validez de la configuración.</summary>
    private static string BuildWelcomeMessage(ChatConfig config)
    {
        if (!config.IsValid)
        {
            return $"⚠ {config.ValidationMessage}\n" +
                $"Edita {ChatConfig.GetConfigFilePath()} y reinicia Revit.";
        }
        return config.Provider switch
        {
            ChatProvider.ClaudeCli => "Revit AI listo con Claude por suscripción. Puedes cambiar proveedor/modelo desde el selector.",
            ChatProvider.OpenAiCodex => "Revit AI listo con OpenAI Codex por suscripción local. Puedes cambiar proveedor/modelo desde el selector.",
            ChatProvider.Anthropic => "Revit AI listo con Claude API. Puedes cambiar proveedor/modelo desde el selector.",
            ChatProvider.OpenAiApi => "Revit AI listo con OpenAI API. Puedes cambiar proveedor/modelo desde el selector.",
            _ => "Revit AI listo. Puedes cambiar proveedor/modelo desde el selector."
        };
    }

    /// <summary>
    /// Carga un icono PNG embebido como recurso en el ensamblado y lo
    /// devuelve como <see cref="ImageSource"/> congelado, listo para
    /// asignarse a un botón de la cinta. Devuelve null si el recurso falta
    /// (no queremos que un icono ausente impida cargar el add-in).
    /// </summary>
    private static ImageSource? LoadEmbeddedIcon(string resourceName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return null;

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>
    /// Invocado por Revit al cerrar. Detiene el servidor HTTP y libera
    /// recursos asociados al dispatcher.
    /// </summary>
    public Result OnShutdown(UIControlledApplication application)
    {
        application.DialogBoxShowing -= OnDialogBoxShowing;
        application.Idling -= OnIdling;
        _httpServer?.Stop();
        _httpServer = null;

        // Auto-guardar el documento activo antes de cerrar — referencia guardada en OnIdling
        if (_lastActiveDoc != null)
        {
            try
            {
                if (!_lastActiveDoc.IsReadOnly && !string.IsNullOrWhiteSpace(_lastActiveDoc.PathName))
                    _lastActiveDoc.Save();
            }
            catch { /* guardar es best-effort: no fallar el shutdown */ }
        }

        _dispatcher = null;
        if (ReferenceEquals(_current, this)) _current = null;

        // Eliminar imágenes exportadas por MCP durante esta sesión
        Commands.ModelChangeTracker.CleanupAll();

        return Result.Succeeded;
    }

    public static bool RestartBridge()
    {
        return _current?.RestartHttpServer() == true;
    }

    /// <summary>
    /// Auto-acepta diálogos modales de Revit mientras se ejecuta un comando
    /// MCP. Responde "Sí" a TaskDialogs y "OK" a MessageBoxes para que la IA
    /// pueda operar sin intervención manual del usuario.
    /// Solo actúa si <see cref="CommandDispatcher.IsExecutingCommand"/> está activo.
    /// </summary>
    private static void OnDialogBoxShowing(object? sender, DialogBoxShowingEventArgs e)
    {
        // Auto-cerrar diálogos informativos de esquema/advertencia (DialogId conocidos)
        // para evitar bloqueos al abrir proyectos.
        bool autoClose = CommandDispatcher.IsExecutingCommand || _isIdlingCreatingRooms;

        if (e is TaskDialogShowingEventArgs td)
        {
            bool isInfoOnly = td.DialogId?.Contains("WrongSchema", StringComparison.OrdinalIgnoreCase) == true
                || td.DialogId?.Contains("Schema", StringComparison.OrdinalIgnoreCase) == true;

            if (autoClose)
                e.OverrideResult((int)TaskDialogResult.Close);
            else if (isInfoOnly)
                e.OverrideResult((int)TaskDialogResult.Close);
        }
        else if (autoClose)
        {
            e.OverrideResult(1); // IDOK para MessageBox
        }
    }

    /// <summary>
    /// Ciclo Idling: activa vistas y ejecuta creaciones de habitaciones.
    /// IMPORTANTE: uidoc.ActiveView SOLO puede asignarse directamente en este método
    /// (no en helpers llamados desde él). Revit 2027 lanza "temporarily disabled"
    /// si el assignment ocurre en un stack frame más profundo.
    /// </summary>
    private static void OnIdling(object? sender, IdlingEventArgs e)
    {
        if (sender is not UIApplication uiApp) return;
        _current?.EnsureHttpServerRunning();

        if (uiApp.ActiveUIDocument?.Document is { } activeDoc)
        {
            Chat.RevitProjectContext.CurrentDocumentPath = activeDoc.PathName;
            _lastActiveDoc = activeDoc;
        }

        var uidoc = uiApp.ActiveUIDocument;
        if (uidoc is null) return;
        var doc = uidoc.Document;

        // Activar vista explícita encolada por ActivateViewCommand
        var pendingId = Commands.PendingViewActivation.ViewId;
        if (pendingId is not null)
        {
            Commands.PendingViewActivation.ViewId = null;
            var view = doc.GetElement(pendingId) as View;
            if (view is not null)
            {
                uidoc.ActiveView = view;
                // Traer la ventana de Revit al frente para que el usuario vea la vista
                var hwnd = Process.GetCurrentProcess().MainWindowHandle;
                ShowWindow(hwnd, SwRestore);
                SetForegroundWindow(hwnd);
            }
            return;
        }

        bool hasPendingRooms = Commands.PendingRoomCreation.IsQueued || Commands.PendingRoomCreation.IsAutoQueued;
        if (!hasPendingRooms) return;

        if (!Commands.PendingRoomCreation.ViewActivated)
        {
            // Activar FloorPlan del nivel — DEBE hacerse inline aquí, no en helpers.
            // Un solo intento: si falla, proceder de todas formas para no bloquearse.
            var levelName2 = Commands.PendingRoomCreation.IsQueued
                ? Commands.PendingRoomCreation.LevelName
                : Commands.PendingRoomCreation.AutoLevelName;
            var roomLevel2 = ResolveRoomLevel(doc, levelName2);

            if (roomLevel2 is null)
            {
                Commands.PendingRoomCreation.Result = new { status = "error", message = $"Level '{levelName2}' not found." };
                Commands.PendingRoomCreation.ClearRequest();
                return;
            }

            var fp2 = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .FirstOrDefault(v => !v.IsTemplate
                    && v.ViewType == ViewType.FloorPlan
                    && v.GenLevel?.Id == roomLevel2.Id);

            if (fp2 is not null)
                try { uidoc.ActiveView = fp2; } catch { /* intentar continuar con la vista activa */ }

            Commands.PendingRoomCreation.ViewActivated = true;
            // Crear habitaciones en el MISMO ciclo donde se activó la vista
            _isIdlingCreatingRooms = true;
            try { ExecutePendingRoomCreation(doc, uidoc); }
            finally { _isIdlingCreatingRooms = false; }
        }
        else
        {
            _isIdlingCreatingRooms = true;
            try { ExecutePendingRoomCreation(doc, uidoc); }
            finally { _isIdlingCreatingRooms = false; }
        }
    }

    private void EnsureHttpServerRunning()
    {
        if (_httpServer?.IsListening == true) return;
        RestartHttpServer();
    }

    private bool RestartHttpServer()
    {
        if (_dispatcher is null) return false;

        try { _httpServer?.Stop(); } catch { /* best effort */ }

        try
        {
            _httpServer = new HttpServer(DefaultPort, _dispatcher);
            _httpServer.Start();
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Crea habitaciones en el nivel encolado. La vista FloorPlan fue activada en
    /// el Idling previo (Fase 1). No verifica la vista activa — NewRooms2 usará
    /// el estado interno de Revit que fue preparado en Fase 1.
    /// </summary>
    private static void ExecutePendingRoomCreation(Document doc, UIDocument uidoc)
    {
        try
        {
            var levelName = Commands.PendingRoomCreation.IsQueued
                ? Commands.PendingRoomCreation.LevelName
                : Commands.PendingRoomCreation.AutoLevelName;

            var level = ResolveRoomLevel(doc, levelName);
            if (level is null)
            {
                Commands.PendingRoomCreation.Result = new { status = "error", message = $"Level '{levelName}' not found." };
                return;
            }

            Commands.PendingRoomCreation.Result = Commands.PendingRoomCreation.IsQueued
                ? IdlingCreateSingleRoom(doc, level)
                : IdlingCreateAutoRooms(doc, level);
        }
        catch (Exception ex)
        {
            Commands.PendingRoomCreation.Result = new { status = "error", message = ex.Message };
        }
        finally
        {
            Commands.PendingRoomCreation.ClearRequest();
        }
    }

    private static Level? ResolveRoomLevel(Document doc, string? name)
    {
        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .ToList();
        if (levels.Count == 0) return null;
        if (string.IsNullOrWhiteSpace(name)) return levels.OrderBy(l => l.Elevation).First();
        return levels.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Elimina advertencias durante el commit para evitar diálogos bloqueantes.</summary>
    private sealed class SuppressWarningsPreprocessor : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor a)
        {
            foreach (var f in a.GetFailureMessages())
                if (f.GetSeverity() == FailureSeverity.Warning) a.DeleteWarning(f);
            return FailureProcessingResult.Continue;
        }
    }

    private static object IdlingCreateSingleRoom(Document doc, Level level)
    {
        try
        {
            using var tx = new Transaction(doc, "MCP — Create Room");
            var fo = tx.GetFailureHandlingOptions();
            fo.SetFailuresPreprocessor(new SuppressWarningsPreprocessor());
            tx.SetFailureHandlingOptions(fo);
            tx.Start();
            doc.Regenerate(); // forzar cálculo de límites antes de colocar la habitación
            var room = doc.Create.NewRoom(level, new UV(
                Commands.PendingRoomCreation.X_ft,
                Commands.PendingRoomCreation.Y_ft));
            if (room?.IsValidObject != true)
            {
                tx.RollBack();
                return new { status = "error", message = "Room not created — verify wall enclosure at UV point." };
            }
            var name   = Commands.PendingRoomCreation.Name;
            var number = Commands.PendingRoomCreation.Number;
            if (!string.IsNullOrWhiteSpace(name))   room.Name   = name;
            if (!string.IsNullOrWhiteSpace(number)) room.Number = number;
            doc.Regenerate(); // recalcular área antes de leer Room.Area
            tx.Commit();
            return new { status = "created", room_id = room.Id.Value, name = room.Name, number = room.Number, level = level.Name, area_m2 = Math.Round(room.Area * 0.092903, 3) };
        }
        catch (Exception ex) { return new { status = "error", message = ex.Message }; }
    }

    private static object IdlingCreateAutoRooms(Document doc, Level level)
    {
        try
        {
            ICollection<ElementId> created;
            using var tx = new Transaction(doc, "MCP — Auto Create Rooms");
            var fo = tx.GetFailureHandlingOptions();
            fo.SetFailuresPreprocessor(new SuppressWarningsPreprocessor());
            tx.SetFailureHandlingOptions(fo);
            tx.Start();
            doc.Regenerate();
            created = doc.Create.NewRooms2(level);
            tx.Commit();

            var rooms = created
                .Select(id => doc.GetElement(id) as Room)
                .Where(r => r?.IsValidObject == true)
                .Select(r => new { id = r!.Id.Value, name = r.Name, number = r.Number, area_m2 = Math.Round(r.Area * 0.092903, 3) })
                .ToList<object>();

            return new { status = "created", count = rooms.Count, level = level.Name, rooms };
        }
        catch (Exception ex) { return new { status = "error", message = ex.Message }; }
    }

    /// <summary>
    /// Registra los comandos disponibles. Cada comando expone una operación
    /// de la API de Revit. Mantén este registro alineado con los <c>tools</c>
    /// que expone el servidor MCP en <c>server/src/index.ts</c>.
    /// </summary>
    private static void RegisterBuiltInCommands(CommandRegistry registry)
    {
        registry.Register(new PingCommand());
        registry.Register(new ListOpenDocumentsCommand());
        registry.Register(new ActivateOpenDocumentCommand());
        registry.Register(new ListTemplatesCommand());
        registry.Register(new ListLevelsCommand());
        registry.Register(new CreateLevelCommand());
        registry.Register(new NewProjectCommand());
        registry.Register(new OpenProjectCommand());
        registry.Register(new ListRecentProjectsCommand());
        registry.Register(new SaveProjectCommand());
        registry.Register(new CreateWallCommand());
        registry.Register(new CreateWallChainCommand());
        registry.Register(new CreateRectangularRoomWallsCommand());
        registry.Register(new DeleteElementCommand());
        registry.Register(new DeleteElementsCommand());
        registry.Register(new ClearProjectCommand());
        registry.Register(new MoveElementCommand());
        registry.Register(new CopyElementCommand());
        registry.Register(new RotateElementCommand());
        registry.Register(new MirrorElementCommand());
        registry.Register(new GetElementByIdCommand());
        registry.Register(new GetElementsByCategoryCommand());
        registry.Register(new GetElementParametersCommand());
        registry.Register(new SetElementParameterCommand());
        registry.Register(new GetElementGeometryCommand());
        registry.Register(new GetCurrentSelectionCommand());
        registry.Register(new GetActiveViewElementsCommand());
        registry.Register(new ListFamilyTypesCommand());
        registry.Register(new LoadFamilyCommand());
        registry.Register(new PlaceFamilyInstanceCommand());
        registry.Register(new PlaceDoorCommand());
        registry.Register(new PlaceWindowCommand());
        registry.Register(new CreateFloorCommand());
        registry.Register(new CreateRoofByFootprintCommand());
        registry.Register(new CreateCeilingCommand());
        registry.Register(new CreateFloorsFromRoomsCommand());
        registry.Register(new CreateRoomCommand());
        registry.Register(new AutoCreateRoomsFromWallsCommand());
        registry.Register(new AutoPlaceDoorsCommand());
        registry.Register(new AutoPlaceWindowsCommand());
        registry.Register(new ListMaterialsCommand());
        registry.Register(new AssignMaterialToElementCommand());
        registry.Register(new ListViewsCommand());
        registry.Register(new CreateFloorPlanCommand());
        registry.Register(new CreateSectionCommand());
        registry.Register(new CreateElevationCommand());
        registry.Register(new Create3DViewCommand());
        registry.Register(new CreateDimensionCommand());
        registry.Register(new CreateTextNoteCommand());
        registry.Register(new CreateTagCommand());
        registry.Register(new CreateSheetCommand());
        registry.Register(new PlaceViewOnSheetCommand());
        registry.Register(new ExportPdfCommand());
        registry.Register(new ListRevitWarningsCommand());
        registry.Register(new CountElementsByCategoryCommand());
        registry.Register(new GenerateHouseLayoutCommand());
        registry.Register(new AutoDimensionWallsCommand());
        registry.Register(new Configure3DViewCommand());
        registry.Register(new CreateCameraViewCommand());
        registry.Register(new ConfigureViewGraphicsCommand());
        registry.Register(new ImportFamiliesFromProjectCommand());
        registry.Register(new ActivateViewCommand());
        registry.Register(new ListSystemTypesCommand());
        registry.Register(new ChangeElementTypeCommand());
        registry.Register(new PlaceRoomTagsCommand());
        registry.Register(new SetViewScaleCommand());
        registry.Register(new DuplicateAndModifyWallTypeCommand());
        registry.Register(new BatchChangeTypeCommand());
        registry.Register(new RenameViewCommand());
        registry.Register(new CreateGridCommand());
        registry.Register(new AutoInteriorDimensionsCommand());
        registry.Register(new CreateScheduleCommand());
        registry.Register(new CreateMaterialTakeoffCommand());
        registry.Register(new GetScheduleDataCommand());
        registry.Register(new SetTitleBlockParametersCommand());
        registry.Register(new SetViewCropRegionCommand());
        registry.Register(new MoveViewportCommand());
        registry.Register(new CreateDetailLineCommand());
        registry.Register(new CreateFilledRegionCommand());
        registry.Register(new CreateColumnCommand());
        registry.Register(new CreateStairCommand());
        registry.Register(new GetTitleBlockParametersCommand());
        registry.Register(new SetProjectInfoCommand());
        registry.Register(new GetSheetContentsCommand());
        registry.Register(new CreateBeamCommand());
        registry.Register(new CreateRailingCommand());
        registry.Register(new ApplyViewTemplateCommand());
        registry.Register(new DuplicateViewCommand());
        registry.Register(new CreateTopographyCommand());
        registry.Register(new SetElementGraphicOverrideCommand());
        registry.Register(new CreateCalloutCommand());
        registry.Register(new TagAllInViewCommand());
        registry.Register(new CreateViewFilterCommand());
        registry.Register(new ListSheetsCommand());
        registry.Register(new GetRoomDataCommand());
        registry.Register(new CreateRevisionCommand());
        registry.Register(new ListRevisionsCommand());
        registry.Register(new GetElementsByCategoryBatchCommand());
        registry.Register(new AlignViewportsOnSheetCommand());
        registry.Register(new CreateSpotElevationCommand());
        registry.Register(new CreateOpeningCommand());
        registry.Register(new CreateLinearArrayCommand());
        registry.Register(new CreateWallSweepCommand());
        registry.Register(new JoinElementsCommand());
        registry.Register(new GetViewsCommand());
        registry.Register(new CreateLegendViewCommand());
        registry.Register(new CreateCurtainWallCommand());
        registry.Register(new CreateGroupCommand());
        registry.Register(new PlaceGroupCommand());
        registry.Register(new ListGroupsCommand());
        registry.Register(new SetElementPhaseCommand());
        registry.Register(new ListPhasesCommand());
        registry.Register(new CreateArcWallCommand());
        registry.Register(new ExportDwgCommand());
        registry.Register(new GetWallDataCommand());
        registry.Register(new SetWallConstraintsCommand());
        registry.Register(new CreateStaircaseCommand());
        registry.Register(new CreateBalconyCommand());
        registry.Register(new CreatePolygonFloorCommand());
        registry.Register(new CreateWallsByOutlineCommand());
        registry.Register(new CreateSectionBoxCommand());
        registry.Register(new ExportImageCommand());
        registry.Register(new GetModelSummaryCommand());
        registry.Register(new PlaceFurnitureBulkCommand());
        registry.Register(new GetFloorPlanDataCommand());
        registry.Register(new ScanKeyboardShortcutsCommand());
        registry.Register(new ExecuteRevitCommandCommand());
        registry.Register(new CaptureModelViewsCommand());
        registry.Register(new CreateProjectTemplateCommand());
        registry.Register(new CreateRoomSeparatorCommand());
        registry.Register(new BatchSetElementParameterCommand());
        registry.Register(new GetRoomBoundariesCommand());
        registry.Register(new CreateCeilingByRoomCommand());
        registry.Register(new CreateCeilingsFromRoomsCommand());
        registry.Register(new GridCreateRoomsCommand());
        registry.Register(new SetLevelRoomBoundingCommand());
        registry.Register(new BatchAssignMaterialCommand());
    }
}
