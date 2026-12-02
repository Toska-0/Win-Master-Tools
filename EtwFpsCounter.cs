using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace Win11Master;

public sealed record FpsSnapshot(
    int CurrentFps,
    double FrametimeMs,
    int AvgFps,
    int OnePercentLowFps,
    string ActiveProcessName,
    bool IsEtwActive);

public sealed class EtwFpsCounter : IDisposable
{
    private static readonly Guid DxgiProviderGuid = new("ca11c036-0102-4a2d-a6ad-f03cfed5d3c9");
    private static readonly Guid D3d9ProviderGuid = new("783aca0a-790e-4d7f-8451-aa850511c6b9");

    private const string SessionName = "Win11MasterTools_FPS_ETW";

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private readonly object _lock = new();
    private readonly List<double> _recentTimestampsMs = new();
    private readonly List<double> _recentFrametimesMs = new();
    private readonly Stopwatch _sw = Stopwatch.StartNew();

    private TraceEventSession? _session;
    private Thread? _etwThread;
    private volatile bool _running;
    private volatile bool _etwActive;

    private double _lastFrameTimeMs;
    private uint _currentTargetPid;
    private string _currentTargetName = "";
    private long _totalFrames;
    private double _sessionStartMs;

    public void Start()
    {
        if (_running) return;
        _running = true;
        _sessionStartMs = _sw.Elapsed.TotalMilliseconds;

        _etwThread = new Thread(RunEtwLoop)
        {
            IsBackground = true,
            Name = "ETW-FPS-Listener"
        };
        _etwThread.Start();
    }

    public void ResetStats()
    {
        lock (_lock)
        {
            _totalFrames = 0;
            _sessionStartMs = _sw.Elapsed.TotalMilliseconds;
            _recentFrametimesMs.Clear();
            _recentTimestampsMs.Clear();
        }
    }

    public FpsSnapshot GetSnapshot()
    {
        UpdateForegroundTarget();

        double now = _sw.Elapsed.TotalMilliseconds;
        lock (_lock)
        {
            // Оставляем кадры только за последнюю 1 секунду
            _recentTimestampsMs.RemoveAll(t => now - t > 1000.0);
            int fps = _recentTimestampsMs.Count;
            double frametime = fps > 0 ? 1000.0 / fps : 0.0;

            double elapsedSec = Math.Max(0.1, (now - _sessionStartMs) / 1000.0);
            int avgFps = (int)Math.Round(_totalFrames / elapsedSec);

            int onePctLow = 0;
            if (_recentFrametimesMs.Count >= 10)
            {
                var sorted = _recentFrametimesMs.OrderByDescending(x => x).ToList();
                int top1PctCount = Math.Max(1, sorted.Count / 100);
                double worstAvgMs = sorted.Take(top1PctCount).Average();
                if (worstAvgMs > 0.01)
                    onePctLow = (int)Math.Round(1000.0 / worstAvgMs);
            }

            return new FpsSnapshot(fps, frametime, avgFps, onePctLow, _currentTargetName, _etwActive);
        }
    }

    private void UpdateForegroundTarget()
    {
        try
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return;
            _ = GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == _currentTargetPid) return;

            string name = "";
            try
            {
                using var p = Process.GetProcessById((int)pid);
                name = p.ProcessName;
            }
            catch { }

            lock (_lock)
            {
                if (pid != _currentTargetPid)
                {
                    _currentTargetPid = pid;
                    _currentTargetName = name;
                    _recentTimestampsMs.Clear();
                    _recentFrametimesMs.Clear();
                    _lastFrameTimeMs = 0;
                }
            }
        }
        catch { }
    }

    private void RunEtwLoop()
    {
        try
        {
            // Закрываем старую сессию если осталась от прошлого запуска
            try { TraceEventSession.GetActiveSession(SessionName)?.Dispose(); } catch { }

            _session = new TraceEventSession(SessionName)
            {
                StopOnDispose = true
            };

            // Включаем DXGI и D3D9 Present события
            _session.EnableProvider(DxgiProviderGuid, TraceEventLevel.Informational);
            _session.EnableProvider(D3d9ProviderGuid, TraceEventLevel.Informational);

            _session.Source.AllEvents += OnTraceEvent;
            _etwActive = true;
            _session.Source.Process();
        }
        catch
        {
            _etwActive = false;
        }
    }

    private void OnTraceEvent(TraceEvent data)
    {
        if (!_running) return;

        // DXGI Present_Start (ID 42) или D3D9 Present_Start (ID 1)
        bool isPresent =
            (data.ProviderGuid == DxgiProviderGuid && data.ID == (TraceEventID)42) ||
            (data.ProviderGuid == D3d9ProviderGuid && data.ID == (TraceEventID)1);

        if (!isPresent) return;

        int pid = data.ProcessID;
        double now = _sw.Elapsed.TotalMilliseconds;

        lock (_lock)
        {
            if (_currentTargetPid != 0 && pid != _currentTargetPid)
                return;

            _recentTimestampsMs.Add(now);
            _totalFrames++;

            if (_lastFrameTimeMs > 0)
            {
                double dt = now - _lastFrameTimeMs;
                if (dt > 0.5 && dt < 500)
                {
                    _recentFrametimesMs.Add(dt);
                    if (_recentFrametimesMs.Count > 1200)
                        _recentFrametimesMs.RemoveRange(0, 200);
                }
            }
            _lastFrameTimeMs = now;
        }
    }

    public void Dispose()
    {
        _running = false;
        try { _session?.Stop(); } catch { }
        try { _session?.Dispose(); } catch { }
    }
}
