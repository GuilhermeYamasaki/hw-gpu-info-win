using System;
using System.Collections.Generic;

namespace HwGpuMonitor
{
    public sealed class MetricStats
    {
        private const int MaxPercentileSamples = 7200; // ~2h a 1 leitura/s

        public double? Current { get; private set; }
        public double? MinVal { get; private set; }
        public double? MaxVal { get; private set; }

        private double _mean;
        private double _m2;
        private int _count;
        private readonly Queue<double> _window = new Queue<double>();
        private readonly List<double> _sorted = new List<double>();

        public int SampleCount { get { return _count; } }

        public double? AvgVal
        {
            get { return _count == 0 ? (double?)null : _mean; }
        }

        public double? StdDev
        {
            get { return _count == 0 ? (double?)null : Math.Sqrt(Math.Max(0.0, _m2 / _count)); }
        }

        public double? Percentile(double p)
        {
            int n = _sorted.Count;
            if (n == 0) return null;
            int idx = Math.Min(n - 1, Math.Max(0, (int)Math.Ceiling(p * n) - 1));
            return _sorted[idx];
        }

        public double? P95Val { get { return Percentile(0.95); } }
        public double? P98Val { get { return Percentile(0.98); } }

        public void Update(double? value)
        {
            Current = value;
            if (!value.HasValue) return;

            double v = value.Value;
            _count++;
            double delta = v - _mean;
            _mean += delta / _count;
            double delta2 = v - _mean;
            _m2 += delta * delta2;

            if (!MinVal.HasValue || v < MinVal.Value) MinVal = v;
            if (!MaxVal.HasValue || v > MaxVal.Value) MaxVal = v;

            if (_window.Count == MaxPercentileSamples)
            {
                double oldest = _window.Dequeue();
                int pos = _sorted.BinarySearch(oldest);
                if (pos >= 0) _sorted.RemoveAt(pos);
            }

            _window.Enqueue(v);
            int insertIdx = _sorted.BinarySearch(v);
            if (insertIdx < 0) insertIdx = ~insertIdx;
            _sorted.Insert(insertIdx, v);
        }

        public void Reset()
        {
            MinVal = Current;
            MaxVal = Current;
            _window.Clear();
            _sorted.Clear();
            if (Current.HasValue)
            {
                _mean = Current.Value;
                _m2 = 0.0;
                _count = 1;
                _window.Enqueue(Current.Value);
                _sorted.Add(Current.Value);
            }
            else
            {
                _mean = 0.0;
                _m2 = 0.0;
                _count = 0;
            }
        }
    }

    public sealed class FanStatus
    {
        public string State { get; set; } // "ok", "zero_rpm", "alert", "unknown"
        public string Label { get; set; }
        public string Detail { get; set; }
    }

    public sealed class GpuSnapshot
    {
        public double? TempEdge { get; set; }
        public double? TempJunction { get; set; }
        public double? TempMem { get; set; }
        public double? ClockSclkMhz { get; set; }
        public double? ClockMclkMhz { get; set; }
        public double? FanRpm { get; set; }
        public double? FanMaxRpm { get; set; }
        public double? FanPwmPercent { get; set; }
        public double? PowerWatts { get; set; }
        public double? GpuBusyPercent { get; set; }
        public double? VramUsedMb { get; set; }
        public double? VramTotalMb { get; set; }
        public double? Fps { get; set; }

        public double? GetMetric(string key)
        {
            switch (key)
            {
                case "temp_edge": return TempEdge;
                case "temp_junction": return TempJunction;
                case "temp_mem": return TempMem;
                case "clock_sclk_mhz": return ClockSclkMhz;
                case "clock_mclk_mhz": return ClockMclkMhz;
                case "fan_rpm": return FanRpm;
                case "fan_pwm_percent": return FanPwmPercent;
                case "power_watts": return PowerWatts;
                case "gpu_busy_percent": return GpuBusyPercent;
                case "vram_used_mb": return VramUsedMb;
                case "fps": return Fps;
                default: return null;
            }
        }
    }
}
