using System;

namespace OtimizadorWin11
{
    public enum TweakCategory
    {
        ProcessesAndRam,
        PrivacyAndSystem,
        BloatwareAndApps,
        PowerAndGpu,
        NetworkAndLatency,
        OneTimeActions,
        WindowsDefender
    }

    public class OptimizationItem
    {
        public string Id { get; set; }
        public TweakCategory Category { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public bool IsRecommended { get; set; }
        public bool IsExtreme { get; set; }
        public bool IsSelected { get; set; }
        public Action<Action<string, string>, HardwareSnapshot> Execute { get; set; }
        public Func<bool> IsApplied { get; set; }
        public Action<Action<string, string>> Revert { get; set; }
    }
}
