using System;
using System.Collections.Generic;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using MirageAtelier.Gear;
using CharacterStruct = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace MirageAtelier.Body;

/// <summary>One character for the <see cref="Shaper"/>: how they should look, and which drawn models are theirs.</summary>
public abstract unsafe class Shape(Look look)
{
    internal Look Look { get; } = look;

    /// <summary>Off while Glamourer does it, or after an error.</summary>
    public bool IsOn { get; set; }

    /// <summary>What a new model was already made for, so that never happens twice for the same.</summary>
    internal Appearance? Tried;

    /// <summary>While they get a new model.</summary>
    internal Rebuild? Rebuild;

    /// <summary>The last model the hook changed. Until the game has put it in its place, nothing else tells whose it is.</summary>
    internal CharacterBase* Made;

    /// <summary>The appearance to draw, or null for the character's own.</summary>
    internal Appearance? Wanted => IsOn && Look.IsReshaped ? Look.Appearance : null;

    /// <summary>This is their model, or that of a copy of them in group pose or a cutscene.</summary>
    protected internal abstract bool Owns(Human* human);

    /// <summary>They or one of those copies have no model, so one that is made now can be theirs.</summary>
    protected internal abstract bool IsMissing();

    /// <summary>Call at the start of every frame.</summary>
    internal void NextFrame()
    {
        Rebuild?.NextFrame();
        if (Rebuild is { IsHiding: false }) Rebuild = null;
    }

    /// <summary>Ends hiding them, right now.</summary>
    internal void ShowAgain()
    {
        Rebuild?.Show();
        Rebuild = null;
    }

    /// <summary>For when they are gone.</summary>
    internal void ForgetModel()
    {
        Rebuild = null;
        Tried = null;
        Made = null;
    }
}

/// <summary>
/// The part of the engine for the body: hair, face, colours. Like the rest it only touches the drawn
/// model, and the character's own appearance stays there to go back to.
///
/// The game can change everything on a model that's already there, except the race, the sex and the face.
/// Those need a new model. With a new face on the old one the game would crash later, when the character
/// looks at something. So for that the character is hidden for a moment, which makes the game build them
/// again, and the hook on that puts the picked appearance in. The same hook covers a new zone.
/// </summary>
public sealed unsafe class Shaper : IDisposable
{
    private delegate CharacterBase* CreateDelegate(uint model, CustomizeData* customize, EquipmentModelId* equipment, byte usage);

    private delegate byte UpdateDelegate(Human* human, Human.DrawData* data, byte skipEquipment);

    /// <summary>What was done to one drawn character.</summary>
    public struct State
    {
        internal PartState Part;

        /// <summary>They should have another race, sex or face, but can't have a new model yet.</summary>
        internal bool WrongModel;
    }

    private readonly List<Shape> shapes = [];
    private readonly Action<nint> onBodyChanged;
    private readonly IPluginLog log;
    private readonly Hook<CreateDelegate> createHook;
    private readonly Hook<UpdateDelegate> updateHook;

    /// <param name="onBodyChanged">Gets every model whose body the game just changed.</param>
    public Shaper(Action<nint> onBodyChanged, IGameInteropProvider interop, IPluginLog log)
    {
        this.onBodyChanged = onBodyChanged;
        this.log = log;
        createHook = interop.HookFromAddress<CreateDelegate>((nint)CharacterBase.MemberFunctionPointers.Create, OnCreate);
        updateHook = interop.HookFromAddress<UpdateDelegate>((nint)Human.MemberFunctionPointers.UpdateDrawData, OnUpdate);
        createHook.Enable();
        updateHook.Enable();
    }

    public void Add(Shape shape) => shapes.Add(shape);

    public void Remove(Shape shape)
    {
        shape.ShowAgain();
        shapes.Remove(shape);
    }

    public void Dispose()
    {
        createHook.Dispose();
        updateHook.Dispose();
    }

    /// <summary>Changes a drawn character to what the look says, if it's different.</summary>
    /// <param name="canRebuild">Whether they can have a new model now.</param>
    public void Sync(Shape shape, CharacterStruct* character, Human* human, ref State state, bool canRebuild, long now)
    {
        var wanted = shape.Wanted;
        // Nearly always: they look like in the game, and always did.
        if (wanted == null && state is { Part.IsActive: false, WrongModel: false }) return;
        // On their way out.
        if (shape.Rebuild != null) return;

        var current = AppearanceOf(&human->Customize);
        var target = wanted ?? AppearanceOf(&character->DrawData.CustomizeData);
        state.WrongModel = !current.SameModel(target);
        if (!state.WrongModel)
        {
            if (canRebuild) shape.Tried = null;
        }
        else if (canRebuild && shape.Tried?.SameModel(target) != true)
        {
            shape.Tried = target;
            shape.Rebuild = Rebuild.Start(&character->GameObject);
            return;
        }
        else if (!current.SameKind(target))
        {
            // Nothing of someone else fits on this one.
            return;
        }
        else
        {
            // Everything but the face, until that's possible.
            target = target.With(Trait.Face, current[Trait.Face]);
            if (wanted != null) wanted = target;
        }

        ulong? value = wanted == null ? null : ValueOf(wanted);
        if (wanted != null && wanted.Equals(current))
        {
            // Made or changed by one of the hooks already.
            state.Part.Has(value!.Value);
            return;
        }

        if (state.Part.Next(value, ValueOf(current), now) != PartState.Step.Leave) Send(human, target);
    }

    private void Send(Human* human, Appearance appearance)
    {
        // Only the start of this is used when it's told to leave the gear alone.
        Human.DrawData data = default;
        Write(appearance, &data.CustomizeData);
        // It only loads the hair when this says it's another one.
        human->HairId = 0;
        updateHook.Original(human, &data, 1);
    }

    public static Appearance AppearanceOf(CustomizeData* data) => new(new ReadOnlySpan<byte>(data, Appearance.Size));

    private static void Write(Appearance appearance, CustomizeData* data) => appearance.Data.CopyTo(new Span<byte>(data, Appearance.Size));

    /// <summary>One number for a whole appearance (FNV-1a), to compare and remember.</summary>
    private static ulong ValueOf(Appearance appearance)
    {
        var value = 14695981039346656037UL;
        foreach (var part in appearance.Data) value = (value ^ part) * 1099511628211UL;
        return value;
    }

    // The game making or changing a model by itself. Both hooks put the picked appearance in what the game
    // hands over, and take it out again after: that can be its own record of the character, which has to stay
    // true.

    private CharacterBase* OnCreate(uint model, CustomizeData* customize, EquipmentModelId* equipment, byte usage)
    {
        Appearance? own = null;
        Shape? shape = null;
        try
        {
            // Any human: only their own appearance tells who it is.
            if (model == 0 && customize != null && shapes.Exists(s => s.Wanted != null))
            {
                var asked = AppearanceOf(customize);
                shape = shapes.Find(s => s.Wanted != null && asked.Equals(s.Look.OwnAppearance) && s.IsMissing());
                if (shape != null)
                {
                    own = asked;
                    Write(shape.Wanted!, customize);
                }
            }
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not change a new model");
        }

        var answer = createHook.Original(model, customize, equipment, usage);
        if (own != null)
        {
            Write(own, customize);
            shape!.Made = answer;
        }

        return answer;
    }

    /// <summary>What a model gets in place of the character's own appearance, or null when that's right.</summary>
    private Appearance? WantedFor(Human* human, CustomizeData* customize)
    {
        if (!shapes.Exists(s => s.Wanted != null)) return null;
        var asked = AppearanceOf(customize);
        return shapes.Find(s => s.Wanted != null && asked.Equals(s.Look.OwnAppearance) && (s.Made == (CharacterBase*)human || s.Owns(human)))?.Wanted;
    }

    private byte OnUpdate(Human* human, Human.DrawData* data, byte skipEquipment)
    {
        Appearance? own = null;
        try
        {
            if (data != null && WantedFor(human, &data->CustomizeData) is { } wanted && wanted.SameKind(AppearanceOf(&human->Customize)))
            {
                own = AppearanceOf(&data->CustomizeData);
                Write(wanted.With(Trait.Face, human->Customize.Face), &data->CustomizeData);
            }
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not change a model");
        }

        var answer = updateHook.Original(human, data, skipEquipment);
        if (own != null) Write(own, &data->CustomizeData);
        onBodyChanged((nint)human);
        return answer;
    }
}
