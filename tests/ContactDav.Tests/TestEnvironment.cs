using System.Runtime.CompilerServices;

namespace ContactDav.Tests;

/// <summary>
/// Integration tests build dozens of hosts in one process; regular inotify
/// watchers exhaust the system limit. Switch .NET file providers to polling
/// mode before the first host is built.
/// </summary>
public static class TestEnvironment
{
    [ModuleInitializer]
    public static void Init() =>
        Environment.SetEnvironmentVariable("DOTNET_USE_POLLING_FILE_WATCHER", "true");
}
