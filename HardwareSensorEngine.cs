using LibreHardwareMonitor.Hardware;

namespace Win11Master;

public sealed class HardwareSnapshot
{
    public string CpuName { get; set; } = "CPU";
    public float? CpuLoad { get; set; }
    public float? CpuTemp { get; set; }
    public float? CpuClock { get; set; }

    public string GpuName { get; set; } = "GPU";
    public float? GpuLoad { get; set; }
    public float? GpuTemp { get; set; }
    public float? GpuClock { get; set; }
    public float? GpuVramUsedMb { get; set; }
    public float? GpuVramTotalMb { get; set; }

    public float? RamUsedGb { get; set; }
    public float? RamAvailGb { get; set; }
    public float? RamLoad { get; set; }
}

public sealed class HardwareSensorEngine : IDisposable
{
    private readonly Computer _computer;
    private readonly object _lock = new();
    private bool _disposed;

    public HardwareSensorEngine()
    {
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true
        };
        _computer.Open();
    }

    public HardwareSnapshot ReadSnapshot()
    {
        var snap = new HardwareSnapshot();
        lock (_lock)
        {
            if (_disposed) return snap;

            foreach (IHardware hw in _computer.Hardware)
            {
                try
                {
                    hw.Update();
                    foreach (IHardware sub in hw.SubHardware)
                        sub.Update();

                    if (hw.HardwareType == HardwareType.Cpu)
                    {
                        snap.CpuName = hw.Name;
                        ParseCpu(hw, snap);
                    }
                    else if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                    {
                        // Приоритет дискретной видеокарте, если их несколько
                        bool isDiscrete = hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd;
                        if (snap.GpuLoad is null || isDiscrete)
                        {
                            snap.GpuName = hw.Name;
                            ParseGpu(hw, snap);
                        }
                    }
                    else if (hw.HardwareType == HardwareType.Memory)
                    {
                        ParseMemory(hw, snap);
                    }
                }
                catch { }
            }
        }

        return snap;
    }

    private static void ParseCpu(IHardware hw, HardwareSnapshot snap)
    {
        float clockSum = 0;
        int clockCount = 0;

        foreach (ISensor s in hw.Sensors)
        {
            if (!s.Value.HasValue) continue;
            float val = s.Value.Value;

            if (s.SensorType == SensorType.Load && s.Name.Contains("Total", StringComparison.OrdinalIgnoreCase))
            {
                snap.CpuLoad = val;
            }
            else if (s.SensorType == SensorType.Temperature)
            {
                if (s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                    s.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
                    s.Name.Contains("Core Max", StringComparison.OrdinalIgnoreCase))
                {
                    snap.CpuTemp = val;
                }
                else if (snap.CpuTemp is null && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                {
                    snap.CpuTemp = val;
                }
            }
            else if (s.SensorType == SensorType.Clock && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
            {
                clockSum += val;
                clockCount++;
            }
        }

        if (clockCount > 0)
            snap.CpuClock = clockSum / clockCount;
    }

    private static void ParseGpu(IHardware hw, HardwareSnapshot snap)
    {
        foreach (ISensor s in hw.Sensors)
        {
            if (!s.Value.HasValue) continue;
            float val = s.Value.Value;

            if (s.SensorType == SensorType.Load && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                snap.GpuLoad = val;
            else if (s.SensorType == SensorType.Temperature && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                snap.GpuTemp = val;
            else if (s.SensorType == SensorType.Clock && s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                snap.GpuClock = val;
            else if (s.SensorType == SensorType.SmallData && s.Name.Contains("Memory Used", StringComparison.OrdinalIgnoreCase))
                snap.GpuVramUsedMb = val;
            else if (s.SensorType == SensorType.SmallData && s.Name.Contains("Memory Total", StringComparison.OrdinalIgnoreCase))
                snap.GpuVramTotalMb = val;
        }
    }

    private static void ParseMemory(IHardware hw, HardwareSnapshot snap)
    {
        foreach (ISensor s in hw.Sensors)
        {
            if (!s.Value.HasValue) continue;
            float val = s.Value.Value;

            if (s.SensorType == SensorType.Data && s.Name.Equals("Memory Used", StringComparison.OrdinalIgnoreCase))
                snap.RamUsedGb = val;
            else if (s.SensorType == SensorType.Data && s.Name.Equals("Memory Available", StringComparison.OrdinalIgnoreCase))
                snap.RamAvailGb = val;
            else if (s.SensorType == SensorType.Load && s.Name.Equals("Memory", StringComparison.OrdinalIgnoreCase))
                snap.RamLoad = val;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            try { _computer.Close(); } catch { }
        }
    }
}
