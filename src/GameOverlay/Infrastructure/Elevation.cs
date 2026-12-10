using System.Security.Principal;

namespace GameOverlay.Infrastructure;

public static class Elevation
{
    public static bool IsElevated { get; } = Check();

    private static bool Check()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
