using System;
using Godot;

namespace Unblessed;

/// A start for looking after something while somebody works at the same machine, see Tools/trial.py. It leaves the mouse alone.
public static class Trial
{
    public static readonly bool Runs = Array.IndexOf(OS.GetCmdlineUserArgs(), "--trial") >= 0;

    /// The only way to change the mouse: the engine takes it even for a window that is not in front.
    public static void Mouse(Input.MouseModeEnum mode)
    {
        if (!Runs && Input.MouseMode != mode) Input.MouseMode = mode;
    }
}
