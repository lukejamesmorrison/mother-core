namespace IngameScript
{
    /// <summary>
    /// This class acts as a base for all Core Modules.  It exposes several capabilities 
    /// that are useful across multiple Core Modules, simplifying access.
    /// </summary>
    public abstract class BaseCoreModule : BaseModule, ICoreModule
    {
        /// <summary>
        /// Constructor for the BaseCoreModule class.
        /// </summary>
        /// <param name="mother"></param>
        public BaseCoreModule(Mother mother) : base(mother) { }

        /// <summary>
        /// Gets the core indicators for the module, including queued task count, 
        /// autopilot engagement status, active blocks count, and almanac count.
        /// </summary>
        /// <param name="clock"></param>
        /// <param name="almanacCount"></param>
        /// <returns></returns>
        protected string GetCoreIndicators(Clock clock, int almanacCount)
            => string.Join("  ",
                clock.QueuedTaskCount > 0 ? "W" : "   ",
                Mother.AutopilotEngaged ? "A" : "   ",
                Mother.GetModule<ActivityMonitor>().ActiveBlocks.Count > 0 ? "M" : "   ",
                $"{almanacCount}");
    }
}
