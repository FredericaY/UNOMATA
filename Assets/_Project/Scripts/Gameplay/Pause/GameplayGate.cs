using System;
namespace Unomata.Gameplay
{
    public static class GameplayGate
    {
        public static bool IsManaged(GameplayClockModel clock) => clock != null && clock.Context != Guid.Empty;
        public static bool IsBlocked(GameplayClockModel clock, GamePauseModel pause, int frame) =>
            IsManaged(clock) && (clock.IsFrameBlocked || clock.Frame != frame || (pause != null && pause.IsPaused));
    }
}
