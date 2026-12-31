using System;

namespace MirageAtelier.Gear;

/// <summary>What to hand over, copy or give back: the gear, how someone looks without it, or both.</summary>
[Flags]
public enum Parts
{
    Gear = 1,
    Appearance = 2,
    Both = Gear | Appearance,
}
