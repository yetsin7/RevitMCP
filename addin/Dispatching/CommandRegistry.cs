namespace RevitMcp.AddIn.Dispatching;

/// <summary>
/// Registro de comandos disponibles. Mantiene un diccionario nombre → comando
/// y lo expone al dispatcher para resolución por nombre.
/// </summary>
public sealed class CommandRegistry
{
    private readonly Dictionary<string, IRevitCommand> _commands = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Agrega un comando al registro. Lanza si ya existe uno con el mismo nombre.</summary>
    public void Register(IRevitCommand command)
    {
        if (_commands.ContainsKey(command.Name))
        {
            throw new InvalidOperationException($"Command already registered: {command.Name}");
        }
        _commands[command.Name] = command;
    }

    /// <summary>Resuelve un comando por nombre. Devuelve null si no existe.</summary>
    public IRevitCommand? Resolve(string name) =>
        _commands.TryGetValue(name, out var command) ? command : null;

    /// <summary>Devuelve los nombres de los comandos registrados (útil para diagnóstico).</summary>
    public IReadOnlyCollection<string> Names => _commands.Keys;
}
