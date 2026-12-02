namespace Win11Master;

public static class SharedTelemetryService
{
    private static readonly object _lock = new();
    private static HardwareSensorEngine? _sensors;
    private static EtwFpsCounter? _fps;
    private static int _refCount;

    public static void Acquire()
    {
        lock (_lock)
        {
            if (_refCount == 0)
            {
                _sensors = new HardwareSensorEngine();
                _fps = new EtwFpsCounter();
                _fps.Start();
            }
            _refCount++;
        }
    }

    public static void Release()
    {
        lock (_lock)
        {
            if (_refCount <= 0) return;
            _refCount--;
            if (_refCount == 0)
            {
                try { _fps?.Dispose(); } catch { }
                try { _sensors?.Dispose(); } catch { }
                _fps = null;
                _sensors = null;
            }
        }
    }

    public static HardwareSnapshot ReadHardware()
    {
        lock (_lock)
        {
            return _sensors?.ReadSnapshot() ?? new HardwareSnapshot();
        }
    }

    public static FpsSnapshot ReadFps()
    {
        lock (_lock)
        {
            return _fps?.GetSnapshot() ?? new FpsSnapshot(0, 0, 0, 0, "", false);
        }
    }

    public static void ResetFpsStats()
    {
        lock (_lock)
        {
            _fps?.ResetStats();
        }
    }
}
