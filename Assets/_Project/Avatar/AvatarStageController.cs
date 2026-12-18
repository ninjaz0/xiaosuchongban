using System;

namespace Xiaosu.Avatar
{
    /// <summary>
    /// Pure state machine for the egg -> hatching -> character flow. Kept free of engine
    /// types so it can be exercised by EditMode tests and reused by any avatar adapter.
    /// </summary>
    public sealed class AvatarStageController
    {
        private AvatarStage _stage = AvatarStage.Egg;

        public AvatarStage Stage
        {
            get { return _stage; }
        }

        public event Action<AvatarStage> Changed;

        public bool BeginHatch()
        {
            if (_stage != AvatarStage.Egg) return false;
            Set(AvatarStage.Hatching);
            return true;
        }

        public bool CompleteHatch()
        {
            if (_stage != AvatarStage.Hatching) return false;
            Set(AvatarStage.Character);
            return true;
        }

        public bool CancelHatch()
        {
            if (_stage != AvatarStage.Hatching) return false;
            Set(AvatarStage.Egg);
            return true;
        }

        public void ShowEgg()
        {
            Set(AvatarStage.Egg);
        }

        public void Reset(AvatarStage stage)
        {
            Set(stage);
        }

        private void Set(AvatarStage stage)
        {
            if (_stage == stage) return;
            _stage = stage;
            Action<AvatarStage> handler = Changed;
            if (handler != null) handler(stage);
        }
    }
}
