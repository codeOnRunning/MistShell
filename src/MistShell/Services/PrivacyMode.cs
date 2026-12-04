namespace MistShell.Services;

/// <summary>
/// Global, display-only privacy mode. It is intentionally not persisted:
/// every application start begins in normal (visible) mode.
/// </summary>
public static class PrivacyMode
{
    public static bool IsEnabled { get; private set; }

    public static event Action? Changed;

    public static void Set(bool enabled)
    {
        if (IsEnabled == enabled) return;
        IsEnabled = enabled;
        Changed?.Invoke();
    }
}
