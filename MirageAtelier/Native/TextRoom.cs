using System.Numerics;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit.UI.Nodes;

namespace MirageAtelier.Native;

/// <summary>Changes the size of a text without laying it out again, for when it gets a new text right after.</summary>
internal static unsafe class TextRoom
{
    public static void Set(TextNode text, Vector2 size)
    {
        AtkResNode* node = text;
        node->SetWidth((ushort)size.X);
        node->SetHeight((ushort)size.Y);
    }
}
