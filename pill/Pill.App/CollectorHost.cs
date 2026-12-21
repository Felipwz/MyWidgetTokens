using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using Pill.Core;

namespace Pill.App;

/// <summary>Runs the WSL collector as a child process and restarts it with backoff when it dies.</summary>
sealed class CollectorHost : IDisposable
{
    readonly AppPaths _paths;
    readonly Dispatcher _dispatcher;
    readonly RestartBackoff _backoff = new();
    readonly DispatcherTimer _restartTimer;
    Process? _process;
    DateTime _startedAt;
    bool _disposed;

    /// <summary>Why the collector is not running (a <see cref="CollectorFailure"/> code), or null. UI thread only.</summary>
    public string? Failure { get; private set; }

    public CollectorHost(AppPaths paths, Dispatcher dispatcher)
    {
        _paths = paths;
        _dispatcher = dispatcher;
        _restartTimer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher);
        _restartTimer.Tick += (_, _) =>
        {
            _restartTimer.Stop();
            Start();
        };
    }

    public void Start()
    {
        if (_disposed || _process is not null) return;
        var psi = new ProcessStartInfo(CollectorCommand.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,   // kept open: closing it tells the collector to exit
            RedirectStandardOutput = true,  // drained and discarded so the pipe never fills
            RedirectStandardError = true,
        };
        foreach (var arg in CollectorCommand.Arguments(_paths.CollectorDir)) psi.ArgumentList.Add(arg);
        foreach (var (name, value) in CollectorCommand.Environment(
                     _paths.StatusFile, Environment.GetEnvironmentVariable("WSLENV")))
            psi.Environment[name] = value;

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.Exited += (_, _) => _dispatcher.InvokeAsync(() => OnExited(process));
        try
        {
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            _process = process;
            _startedAt = DateTime.UtcNow;
            Failure = null; // a transient failure must not stick
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            if (e is Win32Exception) Failure = CollectorFailure.WslMissing;
            process.Dispose();
            ScheduleRestart(TimeSpan.Zero);
        }
    }

    void OnExited(Process process)
    {
        if (!ReferenceEquals(process, _process)) return;
        var ranFor = DateTime.UtcNow - _startedAt;
        Failure = CollectorFailure.AfterExit(ranFor, File.Exists(_paths.StatusFile));
        _process = null;
        process.Dispose();
        if (!_disposed) ScheduleRestart(ranFor);
    }

    void ScheduleRestart(TimeSpan ranFor)
    {
        _restartTimer.Interval = _backoff.NextDelay(ranFor);
        _restartTimer.Start();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _restartTimer.Stop();
        var process = _process;
        _process = null;
        if (process is null) return;
        try
        {
            process.StandardInput.Close(); // EOF: the collector stops on its own
            if (!process.WaitForExit(3000)) process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or System.IO.IOException
            or AggregateException or NotSupportedException)
        {
            // already gone
        }
        process.Dispose();
    }
}
