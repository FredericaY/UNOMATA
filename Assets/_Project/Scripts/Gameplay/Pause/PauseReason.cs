using System;

namespace Unomata.Gameplay
{
    [Flags]
    public enum PauseReason
    {
        None = 0,
        Manual = 1,
        FocusLost = 2,
        ApplicationSuspended = 4
    }
}
