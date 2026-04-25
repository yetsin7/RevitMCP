using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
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

    /// <summary>
    /// Invocado por Revit al arrancar. Inicializa el registro de comandos,
    /// el dispatcher (vinculado a un ExternalEvent), el servidor HTTP y
    /// crea el panel de cinta con el botón de estado.
    /// </summary>
    public Result OnStartup(UIControlledApplication application)
    {
        try
        {
            var registry = new CommandRegistry();
            RegisterBuiltInCommands(registry);

            _dispatcher = new CommandDispatcher(registry);
            var externalEvent = ExternalEvent.Create(_dispatcher);
            _dispatcher.AttachExternalEvent(externalEvent);

            _httpServer = new HttpServer(DefaultPort, _dispatcher);
            _httpServer.Start();

            RegisterMauCodeChat(application, _dispatcher);
            CreateRibbonUi(application);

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
                "modelo. Usa la API de Anthropic con tu propia key."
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
    private const string CliSystemPromptAppend =
        "Estás operando dentro del panel 'Revit AI' de un add-in de Autodesk Revit. " +
        "El usuario tiene Revit abierto y un MCP llamado 'revit' registrado que expone " +
        "herramientas para crear/modificar el modelo. PROTOCOLO ESTRICTO:\n" +
        "• Responde siempre en español natural.\n" +
        "• Usa search_tools antes de execute_tool. Cada tool tiene risk: low/medium/high.\n" +
        "• risk=low (list/get/count): ejecuta directamente.\n" +
        "• risk=medium (crear elementos): describe brevemente y procede.\n" +
        "• risk=high (delete/move/rotate/mirror/set_parameter/assign_material/save_project/" +
        "export_pdf): NUNCA ejecutes sin confirmación explícita del usuario en su mensaje " +
        "más reciente ('sí', 'confirmo', 'ok', 'hazlo'). Si no la hay, lista los " +
        "elementos afectados y pide confirmación.\n" +
        "• Las coordenadas se expresan en milímetros.\n" +
        "• Para 'esto'/'estos': llama get_current_selection primero.";

    private static void RegisterMauCodeChat(UIControlledApplication application, CommandDispatcher dispatcher)
    {
        var config = ChatConfig.Load();
        IChatBackend? backend = null;
        var welcomeMessage = BuildWelcomeMessage(config);

        if (config.IsValid)
        {
            backend = config.Mode switch
            {
                ChatMode.Cli => new ClaudeCliClient(config.ClaudeExePath, CliSystemPromptAppend, config.Model),
                ChatMode.Api => BuildApiBackend(config, dispatcher),
                _ => null
            };
        }

        var viewModel = new ChatViewModel(backend, config.IsValid, welcomeMessage);
        var pane = new ChatPane(viewModel);
        var provider = new ChatPaneProvider(pane);

        application.RegisterDockablePane(ChatPaneIds.RevitAIChat, "Revit AI", provider);
    }

    /// <summary>Construye el backend de modo API (cuando hay API key válida).</summary>
    private static IChatBackend BuildApiBackend(ChatConfig config, CommandDispatcher dispatcher)
    {
        var catalog = ToolCatalog.Load();
        var client = new AnthropicClient(config);
        return new ChatOrchestrator(client, dispatcher, catalog);
    }

    /// <summary>Mensaje de bienvenida según el modo y validez de la configuración.</summary>
    private static string BuildWelcomeMessage(ChatConfig config)
    {
        if (!config.IsValid)
        {
            return $"⚠ {config.ValidationMessage}\n" +
                $"Edita {ChatConfig.GetConfigFilePath()} y reinicia Revit.";
        }
        return config.Mode == ChatMode.Cli
            ? "Revit AI listo (modo CLI con tu suscripción Claude). Pídeme cosas como “lista los niveles” o “crea una habitación de 6×4 m”."
            : "Revit AI listo (modo API). Pídeme cosas como “lista los niveles” o “crea una habitación de 6×4 m”.";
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
        _httpServer?.Stop();
        _httpServer = null;
        _dispatcher = null;
        return Result.Succeeded;
    }

    /// <summary>
    /// Registra los comandos disponibles. Cada comando expone una operación
    /// de la API de Revit. Mantén este registro alineado con los <c>tools</c>
    /// que expone el servidor MCP en <c>server/src/index.ts</c>.
    /// </summary>
    private static void RegisterBuiltInCommands(CommandRegistry registry)
    {
        // Proyecto / salud
        registry.Register(new PingCommand());
        registry.Register(new ListTemplatesCommand());
        registry.Register(new ListLevelsCommand());
        registry.Register(new CreateLevelCommand());
        registry.Register(new NewProjectCommand());
        registry.Register(new OpenProjectCommand());
        registry.Register(new SaveProjectCommand());

        // Muros
        registry.Register(new CreateWallCommand());
        registry.Register(new CreateWallChainCommand());
        registry.Register(new CreateRectangularRoomWallsCommand());

        // Edición de elementos
        registry.Register(new DeleteElementCommand());
        registry.Register(new DeleteElementsCommand());
        registry.Register(new MoveElementCommand());
        registry.Register(new CopyElementCommand());
        registry.Register(new RotateElementCommand());
        registry.Register(new MirrorElementCommand());

        // Inspección
        registry.Register(new GetElementByIdCommand());
        registry.Register(new GetElementsByCategoryCommand());
        registry.Register(new GetElementParametersCommand());
        registry.Register(new SetElementParameterCommand());
        registry.Register(new GetElementGeometryCommand());
        registry.Register(new GetCurrentSelectionCommand());

        // Familias e instancias
        registry.Register(new ListFamilyTypesCommand());
        registry.Register(new LoadFamilyCommand());
        registry.Register(new PlaceFamilyInstanceCommand());

        // Elementos hospedados
        registry.Register(new PlaceDoorCommand());
        registry.Register(new PlaceWindowCommand());

        // Pisos, cubiertas y cielos
        registry.Register(new CreateFloorCommand());
        registry.Register(new CreateRoofByFootprintCommand());
        registry.Register(new CreateCeilingCommand());
        registry.Register(new CreateFloorsFromRoomsCommand());

        // Habitaciones
        registry.Register(new CreateRoomCommand());
        registry.Register(new AutoCreateRoomsFromWallsCommand());

        // Auto-colocación
        registry.Register(new AutoPlaceDoorsCommand());
        registry.Register(new AutoPlaceWindowsCommand());

        // Materiales
        registry.Register(new ListMaterialsCommand());
        registry.Register(new AssignMaterialToElementCommand());

        // Vistas
        registry.Register(new ListViewsCommand());
        registry.Register(new CreateFloorPlanCommand());
        registry.Register(new CreateSectionCommand());
        registry.Register(new CreateElevationCommand());
        registry.Register(new Create3DViewCommand());

        // Anotación
        registry.Register(new CreateDimensionCommand());
        registry.Register(new CreateTextNoteCommand());
        registry.Register(new CreateTagCommand());

        // Documentación
        registry.Register(new CreateSheetCommand());
        registry.Register(new PlaceViewOnSheetCommand());
        registry.Register(new ExportPdfCommand());

        // Validación / cantidades
        registry.Register(new ListRevitWarningsCommand());
        registry.Register(new CountElementsByCategoryCommand());

        // Generadores inteligentes
        registry.Register(new GenerateHouseLayoutCommand());
    }
}
