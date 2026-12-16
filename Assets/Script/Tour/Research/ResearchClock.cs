using System.Diagnostics;

namespace SRTP.Tour.Research
{
    /// <summary>研究计时用的时钟（秒）。事件后检查、卡片超时、冷却都读它，不受 Time.timeScale 影响。</summary>
    public interface IClock
    {
        double Now { get; }
    }

    /// <summary>单调时钟：Stopwatch（Android 上是 CLOCK_MONOTONIC，设备深度休眠时是否继续计时要在真机上核实，D09）。</summary>
    public sealed class StopwatchClock : IClock
    {
        readonly Stopwatch watch = Stopwatch.StartNew();

        public double Now { get { return watch.Elapsed.TotalSeconds; } }
    }

    /// <summary>测试用的假时钟：只在 Advance 或直接赋值时前进。</summary>
    public sealed class FakeClock : IClock
    {
        public double Now { get; set; }

        public void Advance(double seconds)
        {
            Now += seconds;
        }
    }

    public static class ResearchClock
    {
        static IClock current;

        /// <summary>当前使用的时钟；默认是单调时钟，回归检查可以换成 FakeClock（用完要换回来）。</summary>
        public static IClock Current
        {
            get { return current ?? (current = new StopwatchClock()); }
            set { current = value; }
        }

        public static double Now { get { return Current.Now; } }
    }
}
