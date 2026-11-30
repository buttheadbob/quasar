using System.Reflection;
using Xunit;

namespace Quasar.Tests;

/// <summary>
/// Runs a test only on Linux. Other platforms report it as skipped rather than
/// silently passed.
/// </summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
            Skip = "This test requires Linux.";
    }
}

/// <summary>
/// Runs a test only on Windows. Other platforms report it as skipped rather than
/// silently passed.
/// </summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
            Skip = "This test requires Windows.";
    }
}

/// <summary>
/// Runs a test only on Linux with a <c>python3</c> interpreter on the PATH, for tests that run one of the Python
/// scripts Quasar ships. Elsewhere it is reported as skipped rather than silently passed.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class LinuxPythonFactAttribute : FactAttribute
{
    public LinuxPythonFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
            Skip = "This test requires Linux.";
        else if (!OnPath("python3"))
            Skip = "This test requires a python3 interpreter on the PATH.";
    }

    private static bool OnPath(string program) =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(folder => File.Exists(Path.Combine(folder, Path.GetFileName(program))));
}

/// <summary>
/// Runs a theory only on Linux. Other platforms report it as skipped rather than
/// silently passed.
/// </summary>
public sealed class LinuxTheoryAttribute : TheoryAttribute
{
    public LinuxTheoryAttribute()
    {
        if (!OperatingSystem.IsLinux())
            Skip = "This test requires Linux.";
    }
}

/// <summary>
/// Looks up a member of a type by name for tests that read or set private state. A member that was renamed or removed
/// fails with a message that names it, not with a null reference far from the cause.
/// </summary>
public static class TestMembers
{
    public static FieldInfo Field(Type type, string name, BindingFlags flags) =>
        type.GetField(name, flags) ?? throw new InvalidOperationException($"{type} has no field '{name}' with {flags}.");

    public static PropertyInfo Property(Type type, string name, BindingFlags flags = BindingFlags.Public | BindingFlags.Instance) =>
        type.GetProperty(name, flags) ?? throw new InvalidOperationException($"{type} has no property '{name}' with {flags}.");

    public static MethodInfo Method(Type type, string name, BindingFlags flags) =>
        type.GetMethod(name, flags) ?? throw new InvalidOperationException($"{type} has no method '{name}' with {flags}.");
}
