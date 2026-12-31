namespace MirageAtelier.Gear;

/// <summary>
/// Decides when a part of the drawn character needs a new value. It sends a value once, checks
/// that it's still there, and insists a few times if it isn't. After that it gives way until something
/// changes, so it can never end up reloading a model forever against another plugin.
/// </summary>
public struct PartState
{
    /// <summary>How long to leave the game alone after sending, while it loads the model.</summary>
    public const long RetryDelayMs = 500;
    public const int MaxTries = 3;

    public enum Step
    {
        /// <summary>Nothing to do.</summary>
        Leave,

        /// <summary>Send the wanted value.</summary>
        Send,

        /// <summary>Send the character's own gear.</summary>
        SendOwn,
    }

    /// <summary>Something was sent, and the character's own not yet again.</summary>
    public readonly bool IsActive => sent != null;

    /// <summary>It got this value in another way, so it counts as sent.</summary>
    public void Has(ulong value)
    {
        sent = value;
        tries = 0;
    }

    private ulong? sent;
    private long nextCheck;
    private int tries;
    private ulong refused;

    /// <param name="wanted">The value it should have, or null for the character's own gear.</param>
    /// <param name="current">The value it has, or null while the game is still changing it.</param>
    /// <param name="now">The time in milliseconds.</param>
    public Step Next(ulong? wanted, ulong? current, long now)
    {
        if (wanted == null)
        {
            if (sent == null) return Step.Leave;
            this = default;
            return Step.SendOwn;
        }

        if (sent != wanted)
        {
            sent = wanted;
            tries = 0;
        }
        else
        {
            if (now < nextCheck || current is not { } value) return Step.Leave;
            if (value == wanted)
            {
                tries = 0;
                return Step.Leave;
            }

            if (tries >= MaxTries)
            {
                if (value == refused) return Step.Leave;
                tries = 0;
            }

            refused = value;
            tries++;
        }

        nextCheck = now + RetryDelayMs;
        return Step.Send;
    }
}
