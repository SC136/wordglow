using System.Runtime.InteropServices;

namespace WordGlow;

/// <summary>Keeps Windows from dimming or sleeping the display while music plays, when enabled by the user.</summary>
static class Power
{
    const uint EsContinuous = 0x80000000;
    const uint EsSystemRequired = 0x00000001;
    const uint EsDisplayRequired = 0x00000002;

    static bool _holding;

    internal static void KeepAwake(bool active)
    {
        if (active == _holding) return;
        _holding = active;
        try
        {
            SetThreadExecutionState(active ? EsContinuous | EsDisplayRequired | EsSystemRequired : EsContinuous);
        }
        catch (Exception)
        {
            // Never interrupt playback if the OS refuses the execution-state call.
        }
    }

    [DllImport("kernel32.dll")]
    static extern uint SetThreadExecutionState(uint esFlags);
}
