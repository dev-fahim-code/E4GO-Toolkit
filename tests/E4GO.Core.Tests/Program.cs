using System.Diagnostics;
using System.Reflection;
using E4GO.Core.Tests;

// Tiny dependency-free test runner (no NuGet needed): `dotnet run --project tests/E4GO.Core.Tests [name-filter]`
string? filter = args.FirstOrDefault();
var tests = typeof(TestAttribute).Assembly.GetTypes()
    .Where(t => t is { IsClass: true, IsAbstract: false })
    .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
        .Where(m => m.GetCustomAttribute<TestAttribute>() is not null)
        .Select(m => (Type: t, Method: m)))
    .Where(x => filter is null || $"{x.Type.Name}.{x.Method.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase))
    .OrderBy(x => x.Type.Name).ThenBy(x => x.Method.Name)
    .ToList();

int failed = 0;
int skipped = 0;
foreach (var (type, method) in tests)
{
    string name = $"{type.Name}.{method.Name}";
    var sw = Stopwatch.StartNew();
    try
    {
        object instance = Activator.CreateInstance(type)!;
        object? returned = method.Invoke(instance, null);
        if (returned is Task task)
        {
            var finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(60)));
            if (finished != task) throw new AssertionException("Test did not finish within 60 seconds.");
            await task;
        }
        Console.WriteLine($"PASS  {name} ({sw.ElapsedMilliseconds} ms)");
    }
    catch (Exception ex)
    {
        Exception inner = ex is TargetInvocationException { InnerException: not null } tie ? tie.InnerException! : ex;
        if (inner is SkipException)
        {
            // A test that needs something this machine lacks (for example PowerShell) says so instead of passing silently.
            skipped++;
            Console.WriteLine($"SKIP  {name}: {inner.Message}");
            continue;
        }
        failed++;
        Console.WriteLine($"FAIL  {name}: {inner.GetType().Name}: {inner.Message}");
    }
}

Console.WriteLine();
Console.WriteLine($"{tests.Count - failed - skipped} passed, {failed} failed, {skipped} skipped, {tests.Count} total.");
return failed == 0 && tests.Count > 0 ? 0 : 1;
