using Xiaosu.CompanionAI.Orchestrator;
using Xiaosu.Core.Companion;

namespace Xiaosu.Bootstrap.Desktop
{
    /// <summary>The single place that decides which ICompanionService implementation the app runs.</summary>
    public static class CompanionServiceFactory
    {
        public static ICompanionService Create(CompanionServiceOptions options) => new CompanionService(options);
    }
}
