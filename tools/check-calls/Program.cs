// Unity removes from the game the engine functions that it doesn't use. Il2CppInterop still lists them, but they
// throw "Method unstripping failed" when called. This tool finds the calls to such functions before the mod runs.
//
// Usage: check-calls <mod.dll> <folder with the game's libraries> <folder with the .NET libraries>
using Mono.Cecil;
using Mono.Cecil.Cil;

const int MaxDepth = 60;    // functions examined for each call, to keep the check fast

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(args[1]);
resolver.AddSearchDirectory(args[2]);
var mod = ModuleDefinition.ReadModule(args[0], new ReaderParameters { AssemblyResolver = resolver });

var alreadyChecked = new HashSet<string>();
int good = 0, missing = 0, unresolved = 0;

// Every function called by every method of the mod, once each.
foreach (var type in mod.GetTypes())
    foreach (var method in type.Methods)
        foreach (var called in CallsIn(method))
        {
            if (!alreadyChecked.Add(called.FullName)) continue;
            var definition = Resolve(called);
            if (definition == null) { unresolved++; continue; }
            string path = PathToMissing(definition);
            if (path == null) { good++; continue; }
            missing++;
            Console.WriteLine($"MISSING in {method.Name}: {called.FullName}   via {path}");
        }

// build.ps1 looks for this line and for the MISSING ones.
Console.WriteLine($"checked {good + missing}, missing {missing}, unresolved {unresolved}");

// Follows the calls inside Unity's code, since a function that exists may call one that doesn't.
// Returns the chain of calls that leads to a missing function, or null if there is none.
string PathToMissing(MethodDefinition start)
{
    var toVisit = new Stack<(MethodDefinition Method, string Path)>();
    toVisit.Push((start, start.DeclaringType.Name + "." + start.Name));
    var visited = new HashSet<string>();
    while (toVisit.Count > 0)
    {
        var (method, path) = toVisit.Pop();
        if (!visited.Add(method.FullName) || visited.Count > MaxDepth) continue;
        if (IsMissing(method)) return path;
        if (!IsUnity(method)) continue;
        foreach (var called in CallsIn(method))
        {
            if (!IsUnity(called)) continue;
            var definition = Resolve(called);
            if (definition != null) toVisit.Push((definition, path + " > " + definition.Name));
        }
    }
    return null;
}

static IEnumerable<MethodReference> CallsIn(MethodDefinition method)
{
    if (!method.HasBody) return Enumerable.Empty<MethodReference>();
    return method.Body.Instructions.Select(instruction => instruction.Operand).OfType<MethodReference>();
}

static bool IsMissing(MethodDefinition method)
{
    return method.HasBody && method.Body.Instructions.Any(instruction =>
        instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "Method unstripping failed");
}

static bool IsUnity(MethodReference method)
{
    return (method.DeclaringType.Namespace ?? "").StartsWith("UnityEngine");
}

// The function's code, or null if its library is not available.
static MethodDefinition Resolve(MethodReference method)
{
    try { return method.Resolve(); }
    catch { return null; }
}
