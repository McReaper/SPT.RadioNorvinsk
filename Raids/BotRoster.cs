using System.Collections.Concurrent;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace RadioNorvinsk.Raids;

/// <summary>
/// The bots the server has generated, by profile id: the end of a raid names a player's killer by id only.
/// </summary>
/// <remarks>
/// SPT keeps a cache of its own, but only of PMCs, and it empties it at every end of raid: in a Fika squad, the first
/// player out takes it away from the others.
/// </remarks>
internal sealed class BotRoster
{
    // A few raids' worth of bots. A squad's raid ends player by player, the last ones long after their bots spawned.
    private const int Capacity = 5000;

    private readonly ConcurrentDictionary<MongoId, Bot> _bots = new();
    private readonly ConcurrentQueue<MongoId> _order = new();

    public void Add(BotBase bot)
    {
        var role = bot?.Info?.Settings?.Role;
        if (bot?.Id is not { } id || string.IsNullOrEmpty(role) || !_bots.TryAdd(id, new Bot(bot.Info.Nickname?.Trim(), role)))
        {
            return;
        }

        _order.Enqueue(id);
        while (_order.Count > Capacity && _order.TryDequeue(out var oldest))
        {
            _bots.TryRemove(oldest, out _);
        }
    }

    /// <summary>Null when the server didn't generate this bot, or not since it started.</summary>
    public Bot Find(MongoId id)
    {
        return _bots.TryGetValue(id, out var bot) ? bot : null;
    }
}

/// <param name="Name">The bot's nickname, as the game shows it.</param>
/// <param name="Role">"pmcUSEC", "assault", "bossKnight"...</param>
internal sealed record Bot(string Name, string Role);
