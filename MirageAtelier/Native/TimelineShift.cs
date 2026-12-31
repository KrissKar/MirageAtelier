using FFXIVClientStructs.FFXIV.Component.GUI;

namespace MirageAtelier.Native;

/// <summary>
/// Moves one of the game's own nodes when its place comes from a timeline. The game puts such a node back on
/// every frame, so the places in the timeline have to move. Every window has its own copy of those.
/// </summary>
public static unsafe class TimelineShift
{
    /// <summary>The first group of an animation has the places.</summary>
    private const int Places = 0;

    /// <returns>How many places the timeline has.</returns>
    public static int MoveX(AtkTimeline* timeline, float by)
    {
        if (timeline == null || timeline->Resource == null) return 0;

        var moved = 0;
        for (var i = 0; i < timeline->Resource->AnimationCount; i++)
        {
            ref var places = ref timeline->Resource->Animations[i].KeyGroups[Places];
            if (places.Type != AtkTimelineKeyGroupType.Float2 || places.KeyFrames == null) continue;

            for (var frame = 0; frame < places.KeyFrameCount; frame++, moved++)
                places.KeyFrames[frame].Value.Float2.Item1 += by;
        }

        return moved;
    }
}
