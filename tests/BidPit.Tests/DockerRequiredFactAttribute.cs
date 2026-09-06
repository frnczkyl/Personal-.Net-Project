using System.Diagnostics;

namespace BidPit.Tests;

/// <summary>
/// Marks a test that needs a real PostgreSQL container. Skips rather than fails when
/// Docker is not available, so the unit suite still runs on a machine without it.
/// CI always has Docker, so these never silently skip where it matters.
/// </summary>
public sealed class DockerRequiredFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> DockerAvailable = new(Probe);

    public DockerRequiredFactAttribute()
    {
        if (!DockerAvailable.Value)
        {
            Skip = "Docker is not available on this machine.";
        }
    }

    private static bool Probe()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("docker", "info")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });

            if (process is null)
            {
                return false;
            }

            return process.WaitForExit(20_000) && process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
