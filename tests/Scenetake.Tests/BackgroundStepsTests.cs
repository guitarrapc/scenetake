using System.Diagnostics;
using System.Globalization;

namespace Scenetake.Tests;

public sealed class BackgroundStepsTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task StrictCleanupChecksNaturalExitsAfterTheLastPoll(bool continueOnError)
    {
        var work = Directory.CreateTempSubdirectory("scenetake-background-test-").FullName;
        try
        {
            using var background = new BackgroundSteps();
            var start = new ProcessStartInfo { WorkingDirectory = work };
            if (OperatingSystem.IsWindows())
            {
                // No cmdlet: the first one makes Windows PowerShell search every module folder, which takes about 21
                // seconds on GitHub's win-arm64 runner, longer than the wait for 'ready'.
                start.FileName = "powershell.exe";
                start.ArgumentList.Add("-NoProfile");
                start.ArgumentList.Add("-Command");
                start.ArgumentList.Add("[IO.File]::WriteAllText('pid', [string]$PID); [Console]::WriteLine('ready'); while (![IO.File]::Exists('release')) { [Threading.Thread]::Sleep(10) }; [Console]::WriteLine('late failure'); exit 23");
            }
            else
            {
                start.FileName = "/bin/sh";
                start.ArgumentList.Add("-c");
                start.ArgumentList.Add("echo $$ > pid; echo ready; while [ ! -e release ]; do sleep 0.01; done; echo 'late failure'; exit 23");
            }

            var started = await background.StartAsync(1, "child", continueOnError, start, "ready", 20);
            await Assert.That(started.BackgroundProblem is null).IsTrue();
            await Assert.That(background.FindFailure() is null).IsTrue();

            var pid = int.Parse(File.ReadAllText(Path.Combine(work, "pid")), CultureInfo.InvariantCulture);
            using var child = Process.GetProcessById(pid);
            var exit = child.WaitForExitAsync();
            File.WriteAllText(Path.Combine(work, "release"), "");
            await exit.WaitAsync(TimeSpan.FromSeconds(20));

            var failure = background.StopAll(strict: true);
            await Assert.That(continueOnError ? failure is null : failure is { ExitCode: 23, AfterReady: true }
                && failure.OutputTail.Contains("late failure")).IsTrue();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }
}
