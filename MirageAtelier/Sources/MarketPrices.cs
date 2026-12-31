using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MirageAtelier.Sources;

/// <summary>What the cheapest one on the market costs, and the world it's on.</summary>
/// <param name="Gil">0 when there is none.</param>
/// <param name="World">A row of the World sheet.</param>
public sealed record MarketPrice(long Gil, uint World);

/// <summary>
/// The cheapest offers in the whole region, from Universalis (universalis.app): players share what they see on
/// the market boards there. Remembers them for a while, so it's only asked once for each item.
/// </summary>
/// <param name="problem">Told once when Universalis doesn't answer.</param>
public sealed class MarketPrices(HttpMessageHandler handler, string version, Action<Exception> problem) : IDisposable
{
    private static readonly TimeSpan Lasts = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    private readonly HttpClient client = new(handler)
    {
        BaseAddress = new Uri("https://universalis.app/api/v2/"),
        Timeout = TimeSpan.FromSeconds(10),
        DefaultRequestHeaders = { { "User-Agent", $"MirageAtelier/{version} (Dalamud plugin)" } },
    };

    private readonly CancellationTokenSource closing = new();
    private readonly ConcurrentDictionary<(uint World, uint Item), Answer> answers = new();
    private bool complained;

    /// <param name="Price">Null while it's on its way, or when there was no answer.</param>
    private sealed record Answer(MarketPrice? Price, bool HasFailed, long Until);

    /// <summary>The price, or null when it isn't known.</summary>
    /// <param name="world">Where the player is. It decides which region this is about.</param>
    /// <param name="ask">Whether to ask for it then. It's there a moment later.</param>
    /// <param name="hasFailed">There's no price because Universalis didn't answer.</param>
    public MarketPrice? Get(uint world, uint item, bool ask, out bool hasFailed)
    {
        answers.TryGetValue((world, item), out var answer);
        var now = Environment.TickCount64;
        if (ask && world != 0 && (answer == null || now >= answer.Until))
        {
            // The old one stays until there is a new one.
            answers[(world, item)] = answer = new Answer(answer?.Price, false, now + (long)RetryAfter.TotalMilliseconds);
            // The first one takes a moment to get started, which shouldn't be the game's.
            _ = Task.Run(() => Ask(world, item));
        }

        hasFailed = answer is { HasFailed: true };
        return answer?.Price;
    }

    private async Task Ask(uint world, uint item)
    {
        try
        {
            await using var stream = await client.GetStreamAsync($"aggregated/{world}/{item}", closing.Token).ConfigureAwait(false);
            var price = await Read(stream, closing.Token).ConfigureAwait(false);
            answers[(world, item)] = new Answer(price, false, Environment.TickCount64 + (long)Lasts.TotalMilliseconds);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException or InvalidOperationException)
        {
            if (closing.IsCancellationRequested) return;
            answers[(world, item)] = new Answer(null, true, Environment.TickCount64 + (long)RetryAfter.TotalMilliseconds);
            if (complained) return;
            complained = true;
            problem(ex);
        }
    }

    /// <summary>The cheapest of the normal and the high quality ones. An item that isn't for sale has no price at all.</summary>
    private static async Task<MarketPrice> Read(Stream stream, CancellationToken stop)
    {
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: stop).ConfigureAwait(false);
        if (!json.RootElement.TryGetProperty("results", out var results)) throw new JsonException("There are no results in the answer.");

        var best = new MarketPrice(0, 0);
        foreach (var result in results.EnumerateArray())
        {
            foreach (var quality in (ReadOnlySpan<string>)["nq", "hq"])
            {
                if (!result.TryGetProperty(quality, out var offers) || !offers.TryGetProperty("minListing", out var cheapest) ||
                    !cheapest.TryGetProperty("region", out var region) || !region.TryGetProperty("price", out var price)) continue;
                var gil = (long)price.GetDouble();
                if (gil <= 0 || (best.Gil != 0 && gil >= best.Gil)) continue;
                best = new MarketPrice(gil, region.TryGetProperty("worldId", out var world) ? world.GetUInt32() : 0);
            }
        }

        return best;
    }

    public void Dispose()
    {
        closing.Cancel();
        client.Dispose();
        closing.Dispose();
    }
}
