using UnityEngine;

/// <summary>
/// Simple global input gate.
/// Gameplay scripts should early-out when InputLock.IsLocked is true.
/// PauseMenu sets this during pause so actions like flashlight toggle won't run.
/// </summary>
public static class InputLock
{
    /// <summary>
    /// When true, gameplay input should be ignored.
    /// UI can still work (buttons, etc.).
    /// </summary>
    public static bool IsLocked { get; private set; }

    /// <summary>
    /// Optional reason for debugging.
    /// </summary>
    public static string Reason { get; private set; }

    public static void Lock(string reason = null)
    {
        IsLocked = true;
        Reason = reason;
    }

    public static void Unlock()
    {
        IsLocked = false;
        Reason = null;
    }
}
