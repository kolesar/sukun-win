using System.Diagnostics;
using System.Reflection;

namespace Sukun.Tests;

/// <summary>
/// Zero-dependency test harness. Sukun for Windows ships without third-party NuGet
/// packages, so the suite runs as a console executable instead of xUnit.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute { }

public static class Program
{
    private static int _passed;
    private static int _failed;
    private static readonly List<string> Failures = new();

    public static int Main(string[] args)
    {
        var filter = args.FirstOrDefault(a => !a.StartsWith('-'));
        var verbose = args.Contains("--verbose") || args.Contains("-v");
        var methods = Assembly.GetExecutingAssembly()
            .GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<TestAttribute>() is not null)
            .Where(m => filter is null || $"{m.DeclaringType?.Name}.{m.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.DeclaringType?.Name, StringComparer.Ordinal)
            .ThenBy(m => m.Name, StringComparer.Ordinal)
            .ToList();

        Console.WriteLine($"Sukun.Core test suite — {methods.Count} tests");
        Console.WriteLine(new string('-', 64));

        foreach (var method in methods)
        {
            var label = $"{method.DeclaringType?.Name}.{method.Name}";
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var result = method.Invoke(null, null);
                if (result is Task task) task.GetAwaiter().GetResult();
                stopwatch.Stop();
                _passed++;
                if (verbose) Console.WriteLine($"  PASS  {label} ({stopwatch.ElapsedMilliseconds} ms)");
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                var actual = ex is TargetInvocationException { InnerException: not null } tie ? tie.InnerException! : ex;
                _failed++;
                Failures.Add($"{label}: {actual.Message}");
                Console.WriteLine($"  FAIL  {label}");
                Console.WriteLine($"        {actual.Message}");
                if (actual.StackTrace is not null && verbose)
                {
                    Console.WriteLine(actual.StackTrace);
                }
            }
        }

        Console.WriteLine(new string('-', 64));
        Console.WriteLine($"Passed: {_passed}   Failed: {_failed}");
        if (_failed > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Failures:");
            foreach (var failure in Failures) Console.WriteLine($"  - {failure}");
            return 1;
        }
        return 0;
    }
}

public static class Assert
{
    public static void True(bool condition, string message = "expected true")
    {
        if (!condition) throw new Exception(message);
    }

    public static void False(bool condition, string message = "expected false")
    {
        if (condition) throw new Exception(message);
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception(message ?? $"expected <{expected}> but was <{actual}>");
        }
    }

    public static void NotEqual<T>(T unexpected, T actual, string? message = null)
    {
        if (EqualityComparer<T>.Default.Equals(unexpected, actual))
        {
            throw new Exception(message ?? $"did not expect <{actual}>");
        }
    }

    public static void Near(double expected, double actual, double tolerance = 1e-6, string? message = null)
    {
        if (Math.Abs(expected - actual) > tolerance)
        {
            throw new Exception(message ?? $"expected <{expected}> ±{tolerance} but was <{actual}>");
        }
    }

    public static void Between(double min, double max, double actual, string? message = null)
    {
        if (actual < min || actual > max)
        {
            throw new Exception(message ?? $"expected between {min} and {max} but was {actual}");
        }
    }

    public static void Contains(string haystack, string needle, StringComparison comparison = StringComparison.Ordinal)
    {
        if (!haystack.Contains(needle, comparison))
        {
            throw new Exception($"expected <{haystack}> to contain <{needle}>");
        }
    }

    public static void Empty<T>(IEnumerable<T> values, string? message = null)
    {
        if (values.Any()) throw new Exception(message ?? "expected an empty sequence");
    }

    public static void NotNull(object? value, string message = "expected a non-null value")
    {
        if (value is null) throw new Exception(message);
    }

    public static T Throws<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T expected)
        {
            return expected;
        }
        catch (Exception other)
        {
            throw new Exception($"expected {typeof(T).Name} but got {other.GetType().Name}: {other.Message}");
        }
        throw new Exception($"expected {typeof(T).Name} but nothing was thrown");
    }
}
