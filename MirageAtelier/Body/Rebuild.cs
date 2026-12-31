using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace MirageAtelier.Body;

/// <summary>
/// Hides one character for a moment, which makes the game build their model again when they come back. The
/// way Penumbra does it, which has proven itself.
/// </summary>
internal sealed unsafe class Rebuild
{
    private const int MostHiddenFrames = 10;

    private readonly GameObject* thing;
    private readonly int index;
    private readonly ulong id;
    private GameObject* mount;
    private int frames;

    private Rebuild(GameObject* thing)
    {
        this.thing = thing;
        index = thing->ObjectIndex;
        id = thing->GetGameObjectId();
    }

    /// <summary>Hides them. Null when the game hides them already: then it builds them again by itself.</summary>
    public static Rebuild? Start(GameObject* thing)
    {
        if ((thing->RenderFlags & VisibilityFlags.Model) != 0) return null;

        var rebuild = new Rebuild(thing);
        thing->RenderFlags |= VisibilityFlags.Model;

        // A mount or a pair of wings hangs on the character's model, so it goes along.
        var next = NextTo(thing->ObjectIndex);
        if (next == null || next->ObjectKind is not (ObjectKind.Mount or ObjectKind.Ornament)) return rebuild;
        if ((next->RenderFlags & VisibilityFlags.Model) != 0) return rebuild;
        rebuild.mount = next;
        next->RenderFlags |= VisibilityFlags.Model;
        return rebuild;
    }

    private static GameObject* NextTo(int index) => At(index + 1);

    private static GameObject* At(int index)
    {
        var objects = GameObjectManager.Instance()->Objects.IndexSorted;
        return index < objects.Length ? objects[index].Value : null;
    }

    public GameObject* Thing => thing;

    /// <summary>Still hidden by this.</summary>
    public bool IsHiding { get; private set; } = true;

    /// <summary>Someone else is in their place now, or no one.</summary>
    public bool IsGone => At(index) != thing || thing->GetGameObjectId() != id;

    /// <summary>Call every frame. They come back as soon as the old model is gone.</summary>
    public void NextFrame()
    {
        if (!IsHiding) return;
        if (!IsGone && thing->DrawObject != null && ++frames < MostHiddenFrames) return;
        Show();
    }

    /// <summary>Ends it, right now.</summary>
    public void Show()
    {
        if (!IsHiding) return;
        IsHiding = false;
        // Gone in the meantime: nothing left to show.
        if (IsGone) return;

        thing->RenderFlags &= ~VisibilityFlags.Model;
        if (mount != null && NextTo(index) == mount) mount->RenderFlags &= ~VisibilityFlags.Model;
    }
}
