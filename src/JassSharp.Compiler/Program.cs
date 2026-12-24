using JassSharp;
using System.Text;
using System.Text.Json;
using JassSharp.Emit;
using JassSharp.Syntax;
using JassSharp.Objects;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

if (args is ["objects", "fields", _, _, _] or ["objects", "fields", _, _, _, "--config", _])
{
    try
    {
        if (!Enum.TryParse<ObjectKind>(args[3], out var category) || !Enum.IsDefined(category) ||
            category.ToString() != args[3] || args[4].Length != 4 || !args[4].All(c => c >= ' ' && c <= '~'))
            throw new InvalidDataException("Expected an object category and four-character base ID.");
        var metadata = ObjectMetadata.Load(Path.GetFullPath(args[2]), args.Length == 7 ? args[6] : null);
        Console.WriteLine(JsonSerializer.Serialize(metadata.Fields(category, args[4]), JsonSerializerOptions.Web));
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("objects fields: " + ex.Message);
        return 1;
    }
}

if (args is ["objects", "pack" or "split", var inputPath, var outputPathArg])
{
    try
    {
        if (args[1] == "pack") ObjectBundle.Pack(inputPath, outputPathArg);
        else ObjectBundle.Read(File.ReadAllBytes(inputPath)).Split(outputPathArg);
        Console.WriteLine($"Created {outputPathArg}.");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"objects {args[1]}: {ex.Message}");
        return 1;
    }
}

if (args is ["catalog", _] or ["catalog", _, "--wts", _])
{
    try
    {
        Console.Write(ObjectCatalog.FromFile(args[1], args.Length == 4 ? MapStrings.FromFile(args[3]) : null));
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("catalog: " + ex.Message);
        return 1;
    }
}

if (args is ["objects", var projectRoot])
{
    try
    {
        string projectPath = Path.GetFullPath(projectRoot);
        string src = Path.Combine(projectPath, "src");
        List<ObjectDefinition> definitions = [];
        var metadata = ObjectMetadata.Load(projectPath);
        foreach (string source in Directory.EnumerateFiles(src, "*.w3js", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal))
        {
            try { ObjectDeclarations.ReadSource(source, definitions, metadata); }
            catch (ParseException ex)
            {
                throw new InvalidDataException($"{source}:{ex.Line}:{ex.Col}: {ex.Message}", ex);
            }
        }
        if (definitions.Count == 0) throw new InvalidDataException("No object declarations in src.");
        string destination = Path.Combine(projectPath, "bin", "objects");
        ObjectDeclarations.WriteTables(definitions, null, destination);
        Console.WriteLine($"Exported {definitions.Count} object declarations to {destination}.");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("objects: " + ex.Message);
        return 1;
    }
}

if (args.Length == 0 ||
    args[0] is not ("build" or "check" or "map" or "symbols") ||
    (args[0] != "map" && args.Length < 2))
{
    Console.Error.WriteLine("usage:");
    Console.Error.WriteLine("  jasssharp catalog <war3map.w3u> [--wts war3map.wts]");
    Console.Error.WriteLine("  jasssharp objects fields <project-dir> <kind> <base-id> [--config file.json]");
    Console.Error.WriteLine("  jasssharp objects pack <table-dir> <new-file.w3o>");
    Console.Error.WriteLine("  jasssharp objects split <file.w3o> <new-dir>");
    Console.Error.WriteLine("  jasssharp objects <project-dir>");
    Console.Error.WriteLine("  jasssharp build <file.w3js> [--target lua] [--config file.json]");
    Console.Error.WriteLine("  jasssharp check <file.w3js> [--config file.json]");
    Console.Error.WriteLine("  jasssharp map [--project dir] [--config file.json] [--run]");
    Console.Error.WriteLine("  jasssharp symbols <file.w3js> [--project dir]");
    return 1;
}

var cmd = args[0];

if (cmd == "check")
{
    var path = Path.GetFullPath(args[1]);
    if (!File.Exists(path))
    {
        Console.Error.WriteLine($"file not found: {path}");
        return 1;
    }

    string? checkConfig = null;
    for (var i = 2; i < args.Length; i++)
    {
        if (args[i] == "--config" && i + 1 < args.Length)
            checkConfig = args[++i];
        else
        {
            Console.Error.WriteLine($"unknown or incomplete check option: {args[i]}");
            return 1;
        }
    }

    var diagnostics = new List<JassSharp.Diagnostic>();

    try
    {
        var projectDirectory = FindProjectDirectory(path);
        var mode = ReadProjectMode(projectDirectory, checkConfig);
        var metadata = mode == "wc3" ? ObjectMetadata.Load(projectDirectory, checkConfig) : null;
        var unit = ObjectDeclarations.ReadSource(path, metadata: metadata);
        if (mode is not ("wc3" or "headless"))
            throw new InvalidDataException($"unsupported project mode '{mode}'.");
        var allUnits = MapBuild.LoadProject(projectDirectory);
        var imports = MapBuild.ResolveImports(unit, allUnits);

        diagnostics.AddRange(MapBuild.FindLuaGlobalSymbolCollisions(imports.Append(unit))
            .Select(message => new JassSharp.Diagnostic(1, 1, "error", message, path)));

        diagnostics.AddRange(JassSharp.Checker.Check(
            unit,
            path,
            imports,
            implicitWarcraft3: mode == "wc3",
            strictUnknownCalls: ReadStrictUnknownCalls(projectDirectory, checkConfig)));
    }
    catch (ParseException ex)
    {
        diagnostics.Add(new JassSharp.Diagnostic(ex.Line, ex.Col, "error", ex.Message, path));
    }
    catch (InvalidDataException ex)
    {
        diagnostics.Add(new JassSharp.Diagnostic(1, 1, "error", ex.Message, path));
    }
    catch (Exception ex)
    {
        diagnostics.Add(new JassSharp.Diagnostic(1, 1, "error", ex.Message, path));
    }

    Console.WriteLine(JsonSerializer.Serialize(diagnostics));
    return diagnostics.Any(d => d.Severity == "error") ? 1 : 0;
}

if (cmd == "map")
{
    var project = Directory.GetCurrentDirectory();
    var run = false;
    string? configName = null;

    for (var i = 1; i < args.Length; i++)
    {
        if (args[i] == "--project" && i + 1 < args.Length)
            project = args[++i];
        else if (args[i] == "--config" && i + 1 < args.Length)
            configName = args[++i];
        else if (args[i] == "--run")
            run = true;
        else
        {
            Console.Error.WriteLine($"unknown or incomplete map option: {args[i]}");
            return 1;
        }
    }

    return MapBuild.Run(project, run, configName);
}

if (cmd == "symbols")
{
    var project = Directory.GetCurrentDirectory();
    for (var i = 2; i < args.Length; i++)
    {
        if (args[i] == "--project" && i + 1 < args.Length)
            project = args[++i];
        else
        {
            Console.Error.WriteLine($"unknown or incomplete symbols option: {args[i]}");
            return 1;
        }
    }

    try
    {
        List<ObjectDefinition> declaredObjects = [];
        var all = MapBuild.LoadProject(project, declaredObjects);
        var kinds = declaredObjects.ToDictionary(d => d.Symbol, d => d.Kind.ToString());
        var currentFile = args[1];
        if (!File.Exists(currentFile))
        {
            Console.Error.WriteLine($"file not found: {currentFile}");
            return 1;
        }

        var current = ObjectDeclarations.ReadSource(currentFile);
        var imports = MapBuild.ResolveImports(current, all);

        var result = new
        {
            namespaces = all.ToDictionary(
                kv => kv.Key,
                kv => new
                {
                    classes = kv.Value.Classes.Select(c => c.Name),
                    interfaces = (kv.Value.Interfaces ?? []).Select(i => i.Name),
                    functions = kv.Value.Functions.Select(f => f.Name),
                    consts = kv.Value.Consts.Select(c => c.Name),
                    rawcodes = kv.Value.Consts.Where(c => c.Value is RawExpr)
                        .Select(c => new
                        {
                            name = c.Name, id = ((RawExpr)c.Value).Id,
                            kind = kinds.GetValueOrDefault(kv.Key + "." + c.Name)
                        }),
                    fields = kv.Value.Fields.Select(f => f.Name)
                }),
            currentImports = imports.Select(u => u.Name).ToList()
        };

        Console.WriteLine(JsonSerializer.Serialize(result));
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"symbols: {ex.Message}");
        return 1;
    }
}

var file = Path.GetFullPath(args[1]);
if (!File.Exists(file))
{
    Console.Error.WriteLine($"file not found: {file}");
    return 1;
}

var target = "lua";
string? buildConfig = null;
for (var i = 2; i < args.Length; i++)
{
    if (args[i] == "--target" && i + 1 < args.Length)
        target = args[++i].Trim().ToLowerInvariant();
    else if (args[i] == "--config" && i + 1 < args.Length)
        buildConfig = args[++i];
    else
    {
        Console.Error.WriteLine($"unknown or incomplete build option: {args[i]}");
        return 1;
    }
}

if (target != "lua")
{
    Console.Error.WriteLine($"unsupported target '{target}'. JASS# supports only the Lua target.");
    return 1;
}

try
{
    var projectDirectory = FindProjectDirectory(file);
    var mode = ReadProjectMode(projectDirectory, buildConfig);
    var metadata = mode == "wc3" ? ObjectMetadata.Load(projectDirectory, buildConfig) : null;
    var unit = ObjectDeclarations.ReadSource(file, metadata: metadata);
    if (mode is not ("wc3" or "headless"))
        throw new InvalidDataException($"unsupported project mode '{mode}'. Supported modes are 'wc3' and 'headless'.");
    var allUnits = MapBuild.LoadProject(projectDirectory, metadata: metadata);
    var imports = MapBuild.ResolveImports(unit, allUnits);
    var globalSymbolCollisions = MapBuild.FindLuaGlobalSymbolCollisions(imports.Append(unit));
    if (globalSymbolCollisions.Count > 0)
    {
        foreach (string collision in globalSymbolCollisions)
            Console.Error.WriteLine("error: " + collision);
        return 1;
    }

    foreach (var sourceUnit in imports.Append(unit))
    {
        var sourceImports = imports.Where(dependency => dependency.Name != sourceUnit.Name);
        var diagnostics = Checker.Check(
            sourceUnit,
            sourceUnit.Name == unit.Name ? file : null,
            sourceImports,
            implicitWarcraft3: mode == "wc3",
            strictUnknownCalls: ReadStrictUnknownCalls(projectDirectory, buildConfig));
        foreach (var diagnostic in diagnostics)
            Console.Error.WriteLine($"{sourceUnit.Name}:{diagnostic.Line}:{diagnostic.Col}: {diagnostic.Severity}: {diagnostic.Message}");
        if (diagnostics.Any(diagnostic => diagnostic.Severity == "error"))
            return 1;
    }

    var sourceDirectory = Path.GetDirectoryName(file) ?? Directory.GetCurrentDirectory();
    var outputDirectory = Path.Combine(sourceDirectory, "bin");
    Directory.CreateDirectory(outputDirectory);

    var outputPath = Path.Combine(
        outputDirectory,
        Path.GetFileNameWithoutExtension(file) + ".lua");

    var generatedParts = new List<string>();
    var emitter = new LuaEmitter(sharedChunk: true);
    foreach (var imported in imports)
        generatedParts.Add(emitter.Emit(
            imported,
            imports.Where(dependency => dependency.Name != imported.Name),
            headless: mode == "headless",
            finalizeHooks: false));
    generatedParts.Add(emitter.Emit(
        unit, imports, headless: mode == "headless", finalizeHooks: false));
    generatedParts.Add(LuaEmitter.EmitHookFinalizer());
    File.WriteAllText(outputPath, string.Join("\n", generatedParts), new UTF8Encoding(false));
    Console.WriteLine(outputPath);
}
catch (ParseException ex)
{
    Console.Error.WriteLine($"error at {ex.Line}:{ex.Col}: {ex.Message}");
    return 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 1;
}

return 0;


static string ReadProjectMode(string projectDirectory, string? configName = null)
{
    string configPath = string.IsNullOrWhiteSpace(configName)
        ? Path.Combine(projectDirectory, "jasssharp.json")
        : Path.GetFullPath(Path.IsPathRooted(configName) ? configName : Path.Combine(projectDirectory, configName));
    if (!File.Exists(configPath))
        return "wc3";

    using var document = JsonDocument.Parse(File.ReadAllText(configPath));
    var root = document.RootElement;
    if (!root.TryGetProperty("mode", out var modeElement) || modeElement.ValueKind == JsonValueKind.Null)
        return "wc3";
    if (modeElement.ValueKind != JsonValueKind.String)
        throw new InvalidDataException("project configuration property 'mode' must be a string");

    return modeElement.GetString()?.Trim().ToLowerInvariant() ?? "wc3";
}


static bool ReadStrictUnknownCalls(string projectDirectory, string? configName = null)
{
    string configPath = string.IsNullOrWhiteSpace(configName)
        ? Path.Combine(projectDirectory, "jasssharp.json")
        : Path.GetFullPath(Path.IsPathRooted(configName)
            ? configName
            : Path.Combine(projectDirectory, configName));
    if (!File.Exists(configPath))
        return false;

    using var document = JsonDocument.Parse(File.ReadAllText(configPath));
    var root = document.RootElement;
    if (!root.TryGetProperty("strictUnknownCalls", out var strictElement))
        return false;
    if (strictElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        throw new InvalidDataException("project configuration property 'strictUnknownCalls' must be a boolean");

    return strictElement.GetBoolean();
}

static string FindProjectDirectory(string sourceFile)
{
    var directory = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(sourceFile))!);

    for (DirectoryInfo? current = directory; current is not null; current = current.Parent)
    {
        if (Directory.Exists(Path.Combine(current.FullName, "src")))
            return current.FullName;
    }

    return directory.FullName;
}
