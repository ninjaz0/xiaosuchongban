using Xiaosu.Core.Companion;

namespace Xiaosu.UI
{
    /// <summary>
    /// What the UI needs from the desktop host (composition root): avatar presentation and
    /// app-level commands that are shared with the menu bar item.
    /// </summary>
    public interface ICompanionUiHost
    {
        void PresentReaction(CompanionReaction reaction);
        void PlayAvatar(string actionId, string emotionId);
        void SetTalking(bool talking);
        System.Threading.Tasks.Task ClaimEgg(OnboardingAnswers answers);
        void ToggleMute();
        void TogglePause();
        void StartFocus(int focusMinutes, int restMinutes);
        void StopFocus();
        void Quit();
        void OpenDataFolder();
        /// <summary>Called whenever a panel opens or closes so the host can manage keyboard focus.</summary>
        void PanelsChanged();
        /// <summary>Research-only blind comparison: same neutral look for every preset, names hidden (PRD A02).</summary>
        bool BlindResearchMode { get; set; }
    }
}
