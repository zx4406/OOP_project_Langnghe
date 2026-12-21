using System.Reflection;
using System.Runtime.Loader;
using LangNghe.AI;
using LangNghe.AI.Plugins;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Events;
using LangNghe.Core.Plugins;

namespace LangNghe.Server.Application;

public sealed record LoadedPluginInfo(
    string Name,
    string Version,
    string Description,
    string FileName);

public sealed record PluginLoadResult(
    IReadOnlyList<LoadedPluginInfo> LoadedPlugins,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> SearchedDirectories);

/// <summary>
/// Dynamic Live OCP plugin loader using an isolated AssemblyLoadContext.
/// Scans relative plugins/ folders for *.dll assemblies implementing ILangNghePlugin
/// (and optionally IBotPlugin) without recompiling Core, AI, or Server.
/// Corrupt or incompatible DLLs are safely logged and never crash startup.
/// </summary>
public static class PluginLoader
{
    private static readonly HashSet<string> CoreAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        "LangNghe.Core",
        "LangNghe.AI",
        "LangNghe.Infrastructure",
        "LangNghe.Server",
        "LangNghe.Simulation"
    };

    public static IReadOnlyList<string> CandidateDirectories(string contentRoot, string? extraDirectory = null)
    {
        var dirs = new List<string>();
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string full = Path.GetFullPath(path.Trim());
            if (!dirs.Contains(full, StringComparer.OrdinalIgnoreCase))
            {
                dirs.Add(full);
            }
        }

        Add(extraDirectory);

        string? env = Environment.GetEnvironmentVariable("LANGNGHE_PLUGINS");
        if (!string.IsNullOrWhiteSpace(env))
        {
            foreach (string part in env.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                Add(part);
            }
        }

        Add(Path.Combine(contentRoot, "plugins"));
        Add(Path.Combine(contentRoot, "..", "..", "plugins"));
        Add(Path.Combine(AppContext.BaseDirectory, "plugins"));
        Add(Path.Combine(Directory.GetCurrentDirectory(), "plugins"));
        return dirs;
    }

    public static PluginLoadResult LoadInto(
        HuongUocFactory huongUocFactory,
        BotFactory botFactory,
        IGameEventBus eventBus,
        string contentRoot,
        ILogger? logger = null,
        string? explicitDirectoryOnly = null)
    {
        ArgumentNullException.ThrowIfNull(huongUocFactory);
        ArgumentNullException.ThrowIfNull(botFactory);
        ArgumentNullException.ThrowIfNull(eventBus);

        IReadOnlyList<string> dirs = string.IsNullOrWhiteSpace(explicitDirectoryOnly)
            ? CandidateDirectories(contentRoot)
            : [Path.GetFullPath(explicitDirectoryOnly)];

        List<string> existingDirs = dirs.Where(Directory.Exists).ToList();
        var loaded = new List<LoadedPluginInfo>();
        var errors = new List<string>();
        var seenFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (existingDirs.Count == 0)
        {
            return new PluginLoadResult(loaded, errors, dirs);
        }

        var context = new PluginLoadContext(existingDirs);
        foreach (string dir in existingDirs)
        {
            string[] files;
            try
            {
                files = Directory.GetFiles(dir, "*.dll");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                string message = $"Cannot read plugin directory '{dir}': {ex.Message}";
                errors.Add(message);
                logger?.LogWarning(ex, "{Message}", message);
                continue;
            }

            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                string fileName = Path.GetFileName(file);
                if (!seenFileNames.Add(fileName) || IsSkippedAssembly(fileName))
                {
                    continue;
                }

                LoadSingleAssembly(context, file, huongUocFactory, botFactory, eventBus, loaded, errors, logger);
            }
        }

        return new PluginLoadResult(loaded, errors, dirs);
    }

    private static void LoadSingleAssembly(
        PluginLoadContext context,
        string filePath,
        HuongUocFactory huongUocFactory,
        BotFactory botFactory,
        IGameEventBus eventBus,
        List<LoadedPluginInfo> loaded,
        List<string> errors,
        ILogger? logger)
    {
        string fileName = Path.GetFileName(filePath);
        Assembly assembly;
        try
        {
            using FileStream fs = File.OpenRead(Path.GetFullPath(filePath));
            assembly = context.LoadFromStream(fs);
        }
        catch (Exception ex) when (ex is BadImageFormatException or FileLoadException or IOException)
        {
            string message = $"Failed to load plugin assembly '{fileName}': {ex.Message}";
            errors.Add(message);
            logger?.LogWarning(ex, "{Message}", message);
            return;
        }

        List<Type> pluginTypes;
        try
        {
            pluginTypes = assembly.GetTypes()
                .Where(IsInstantiablePluginType)
                .ToList();
        }
        catch (ReflectionTypeLoadException ex)
        {
            pluginTypes = ex.Types
                .Where(t => t is not null && IsInstantiablePluginType(t))
                .Select(t => t!)
                .ToList();
            string message = $"Partial type load failure in plugin '{fileName}': {ex.Message}";
            errors.Add(message);
            logger?.LogWarning(ex, "{Message}", message);
        }
        catch (Exception ex)
        {
            string message = $"Failed inspecting types in plugin '{fileName}': {ex.Message}";
            errors.Add(message);
            logger?.LogWarning(ex, "{Message}", message);
            return;
        }

        foreach (Type type in pluginTypes)
        {
            try
            {
                var plugin = (ILangNghePlugin)Activator.CreateInstance(type)!;
                plugin.RegisterCore(huongUocFactory, eventBus);
                if (plugin is IBotPlugin botPlugin)
                {
                    botPlugin.RegisterBots(botFactory);
                }

                loaded.Add(new LoadedPluginInfo(plugin.Name, plugin.Version, plugin.Description, fileName));
                logger?.LogInformation("Loaded plugin '{Name}' v{Version} from {File}.",
                    plugin.Name, plugin.Version, fileName);
            }
            catch (Exception ex)
            {
                string message = $"Plugin '{type.FullName}' in '{fileName}' failed during registration: {ex.Message}";
                errors.Add(message);
                logger?.LogWarning(ex, "{Message}", message);
            }
        }
    }

    private static bool IsInstantiablePluginType(Type t) =>
        t is { IsPublic: true, IsAbstract: false, IsClass: true } &&
        typeof(ILangNghePlugin).IsAssignableFrom(t) &&
        t.GetConstructor(Type.EmptyTypes) is not null;

    private static bool IsSkippedAssembly(string fileName)
    {
        string name = Path.GetFileNameWithoutExtension(fileName);
        if (CoreAssemblies.Contains(name)) return true;

        return name.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase)
               || name.Equals("netstandard", StringComparison.OrdinalIgnoreCase)
               || name.Equals("mscorlib", StringComparison.OrdinalIgnoreCase);
    }

    private sealed class PluginLoadContext : AssemblyLoadContext
    {
        private readonly IReadOnlyList<string> _pluginDirs;

        public PluginLoadContext(IReadOnlyList<string> pluginDirs)
            : base("LangNghePlugins", isCollectible: false)
        {
            _pluginDirs = pluginDirs;
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            string? name = assemblyName.Name;
            if (string.IsNullOrWhiteSpace(name)) return null;

            // Always share Core/AI/Server/Framework assemblies from default context
            if (CoreAssemblies.Contains(name) || IsSkippedAssembly(name + ".dll"))
            {
                return null;
            }

            foreach (string dir in _pluginDirs)
            {
                string candidate = Path.Combine(dir, name + ".dll");
                if (File.Exists(candidate))
                {
                    using FileStream fs = File.OpenRead(candidate);
                    return LoadFromStream(fs);
                }
            }

            return null;
        }
    }
}
