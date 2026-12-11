using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using FikaServer.Models.Enums;
using FikaServer.Models.Fika;
using RadioNorvinsk.Chronicle;
using RadioNorvinsk.Levels;
using SPTarkov.Server.Core.Helpers.InRaid;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Servers;

namespace RadioNorvinsk.Raids;

/// <summary>
/// Reads what SPT and Fika know about a raid and hands the chronicler a story.
/// Scav raids are ignored from start to end.
/// </summary>
internal sealed class RaidReporter(
    Chronicler chronicler,
    LevelTracker levels,
    ExtractionGroups extractions,
    BotRoster bots,
    SaveServer saveServer,
    ProfileHelper profileHelper,
    WeatherHelper weatherHelper)
{
    // Raid shorter than this: the "already?!" lines.
    private static readonly TimeSpan QuickDeath = TimeSpan.FromMinutes(2);

    private static readonly HashSet<DamageType> Bleeding = [DamageType.LightBleeding, DamageType.HeavyBleeding];
    private static readonly HashSet<DamageType> Blasts = [DamageType.Landmine, DamageType.Artillery, DamageType.Explosion, DamageType.ThermobaricExplosion];

    // Session id -> map id, from the raid's start: the end-of-raid request doesn't carry the map.
    private readonly ConcurrentDictionary<string, string> _locations = new();
    private readonly ConcurrentDictionary<string, byte> _announcedMatches = new();

    // Session id -> the maps a player has left by transit, in a raid that goes on. Each map ends like a raid of its
    // own, its time counted from zero, but the game carries the kills over to the next map: the end of the next one
    // would tell them again.
    private readonly ConcurrentDictionary<string, Journey> _journeys = new();

    public void OnLocalRaidStart(MongoId sessionId, StartLocalRaidRequestData request)
    {
        var key = sessionId.ToString();
        if (!string.IsNullOrEmpty(request?.Location))
        {
            _locations[key] = request.Location;
        }

        // A raid that doesn't start where the transit was headed is a new one: the transit never got there.
        if (_journeys.TryGetValue(key, out var journey) && !journey.Reaches(request?.Location, chronicler.Names))
        {
            _journeys.TryRemove(key, out _);
        }
    }

    /// <summary>Fika marks a match IN_GAME once its raid has started: one message for the whole squad.</summary>
    public void OnMatchStatus(MongoId matchId, FikaMatch match, EFikaMatchStatus status)
    {
        if (status == EFikaMatchStatus.COMPLETE)
        {
            _announcedMatches.TryRemove(matchId.ToString(), out _);
            return;
        }

        if (status != EFikaMatchStatus.IN_GAME || match == null || match.Side != EFikaSide.PMC
            || !_announcedMatches.TryAdd(matchId.ToString(), 0))
        {
            return;
        }

        var players = match.Players.ToArray();
        extractions.Started(matchId.ToString(), players.Select(player => player.Key.ToString()));

        var location = match.RaidConfig?.Location ?? "";
        var squad = players
            .Where(player => !player.Value.IsSpectator)
            .Select(player => NicknameOf(player.Key))
            .Where(nickname => !string.IsNullOrEmpty(nickname))
            .ToList();

        if (squad.Count == 0 && !string.IsNullOrEmpty(match.HostUsername))
        {
            squad.Add(match.HostUsername);
        }

        chronicler.RaidStarted(location, Clock(location, match.Time), squad);
    }

    /// <summary>Fika deletes a match once its host has left, which it can only do last: everybody is out.</summary>
    public void OnMatchDeleted(MongoId matchId)
    {
        _announcedMatches.TryRemove(matchId.ToString(), out _);
        extractions.Ended(matchId.ToString());
    }

    public void OnLocalRaidEnd(MongoId sessionId, EndLocalRaidRequestData request)
    {
        var result = request?.Results;
        var profile = result?.Profile;
        var player = profile?.Info?.Nickname;
        if (string.IsNullOrEmpty(player) || string.Equals(profile.Info.Side, "Savage", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var key = sessionId.ToString();
        var eft = profile.Stats?.Eft;
        var victims = eft?.Victims?.ToList() ?? [];
        _locations.TryRemove(key, out var location);
        location ??= victims.LastOrDefault()?.Location ?? "";
        var names = chronicler.Names;

        // After a transit, the raid's time adds up over its maps, and the kills of the earlier maps were already told.
        var transit = result.Result == ExitStatus.TRANSIT;
        _journeys.TryGetValue(key, out var journey);
        var playTime = TimeSpan.FromSeconds(result.PlayTime ?? 0) + (journey?.PlayTime ?? TimeSpan.Zero);
        var newVictims = journey == null ? victims : victims.Where(victim => !journey.Victims.Contains(Journey.Key(victim))).ToList();
        var destination = transit ? request.LocationTransit?.Location : null;
        if (transit)
        {
            _journeys[key] = new Journey(destination, playTime, victims.Select(Journey.Key).ToHashSet());
        }
        else
        {
            _journeys.TryRemove(key, out _);
        }

        var bosses = newVictims
            .Where(victim => Names.IsBoss(victim.Role))
            .Select(victim => new BossKill(names.Boss(victim.Role, victim.Name), names.Weapon(victim.Weapon), victim.Distance, names.Hit(victim.BodyPart, null)))
            .ToList();

        // Before this request is processed, the saved profile still holds the level the raid started at.
        var saved = saveServer.ProfileExists(sessionId) ? saveServer.GetProfile(sessionId)?.CharacterData?.PmcData?.Info : null;
        var prestige = saved?.PrestigeLevel ?? profile.Info.PrestigeLevel ?? 0;
        var level = levels.Claim(sessionId.ToString(), prestige, saved?.Level, profileHelper.GetLevelFromExperience(profile.Info.Experience ?? 0));

        var outcome = result.Result switch
        {
            ExitStatus.KILLED => RaidOutcome.Died,
            ExitStatus.MISSINGINACTION => RaidOutcome.Missing,
            ExitStatus.SURVIVED => RaidOutcome.Extracted,
            ExitStatus.RUNNER => RaidOutcome.RunThrough,
            ExitStatus.TRANSIT => RaidOutcome.Transit,
            _ => RaidOutcome.None,
        };

        var end = new RaidEnd(
            player,
            location,
            playTime,
            outcome,
            outcome == RaidOutcome.Died ? Death(sessionId, player, result.KillerId, eft, location, playTime) : null,
            bosses,
            level,
            prestige,
            destination);

        // Fika lets a squad through a transit only all together: the others' ends are seconds away.
        if (outcome == RaidOutcome.Transit)
        {
            if (!extractions.HoldTransit(key, end))
            {
                chronicler.SquadTransited([end]);
            }

            return;
        }

        // A squad's extractions wait for the end of their raid, to go out together.
        if (outcome is RaidOutcome.Extracted or RaidOutcome.RunThrough && chronicler.AnnouncesExtractions
            && extractions.Hold(key, end))
        {
            return;
        }

        // When nobody extracts, the raid's last message gets the link to its recording, once the raid is over.
        extractions.Posted(key, chronicler.RaidEnded(end));
    }

    private DeathStory Death(MongoId sessionId, string player, MongoId? killerId, EftStats eft, string location, TimeSpan playTime)
    {
        var names = chronicler.Names;
        var cause = eft?.DeathCause?.DamageType;
        var culprit = FindCulprit(sessionId, killerId, eft);
        var aggressor = culprit.Aggressor;
        var role = culprit.Role;
        var self = culprit.Self;
        var teammate = culprit.Teammate;
        var nobody = !self && !teammate && culprit.Name == null && role == null;

        var keys = new List<string>();
        string indirectCause = null;
        if (self)
        {
            keys.Add("death.suicide");
        }
        else if (teammate)
        {
            keys.Add("death.friendlyFire");
        }
        else if (cause == DamageType.Fall)
        {
            keys.Add("death.fall");
            indirectCause = names.Cause(cause.ToString());
        }
        else if (cause is { } bleed && Bleeding.Contains(bleed))
        {
            keys.Add("death.bleeding");
            indirectCause = names.Cause(cause.ToString());
        }
        else if (cause is { } blast && Blasts.Contains(blast) && nobody)
        {
            keys.Add("death.explosion");
            indirectCause = names.Cause(cause.ToString());
        }
        else if (nobody && cause is not null and not DamageType.Bullet and not DamageType.Melee)
        {
            keys.Add("death.environment");
            indirectCause = names.Cause(cause.ToString());
        }
        else
        {
            if (Names.IsBoss(role))
            {
                keys.Add("death.boss");
            }

            if (playTime < QuickDeath)
            {
                keys.Add("death.quick");
            }

            if (string.Equals(aggressor?.HeadSegment, "Eyes", StringComparison.OrdinalIgnoreCase))
            {
                keys.Add("death.headEyes");
            }

            if (Names.IsScav(role))
            {
                keys.Add("death.scav");
            }
        }

        keys.Add("death");

        // Bosses' bot names are random Cyrillic: the boss's own name tells the story better.
        var killer = Names.IsBoss(role) ? names.Boss(role, culprit.Name) : culprit.Name;
        var killerWithRole = self || killer == null && role == null ? null
            : teammate || Names.IsBoss(role) || role == null ? killer
            : killer == null ? names.Role(role)
            : $"{killer} ({names.Role(role)})";

        var bodyPart = aggressor?.BodyPart ?? eft?.DamageHistory?.LethalDamagePart;

        // The weapon that hit, from the killer's record (a Fika client's has none); else the one in the killer's hands.
        var weapon = !string.IsNullOrEmpty(aggressor?.WeaponName) ? aggressor.WeaponName
            : self || nobody ? null
            : eft?.DeathCause?.WeaponId;

        return new DeathStory(
            player,
            keys.ToArray(),
            killer,
            killerWithRole,
            names.Weapon(weapon),
            names.Hit(bodyPart, aggressor?.HeadSegment),
            indirectCause,
            location,
            playTime);
    }

    /// <summary>
    /// Who fired the lethal shot. <paramref name="killerId"/> and the profile's <c>DeathCause</c> come from the lethal
    /// hit. Its <c>Aggressor</c> is the last one to have hit the player, recorded as each hit lands, but Fika's "force
    /// save on death" saves the profile as the lethal hit kills, before that hit is recorded: <c>Aggressor</c> can be
    /// a hit behind, a boss the player killed a minute earlier, and is empty after a one-shot kill.
    /// </summary>
    private Culprit FindCulprit(MongoId sessionId, MongoId? killerId, EftStats eft)
    {
        var aggressor = eft?.Aggressor;

        // No player behind the last hit: a mine, a fall, the bleeding...
        if (killerId is not { } id)
        {
            return new Culprit(null, null, false, false, null);
        }

        if (id == sessionId)
        {
            return new Culprit(null, null, true, false, null);
        }

        if (saveServer.ProfileExists(id))
        {
            var nickname = NicknameOf(id);
            return new Culprit(nickname, null, false, true, SameName(aggressor, nickname) ? aggressor : null);
        }

        if (bots.Find(id) is { } bot)
        {
            return new Culprit(bot.Name, bot.Role, false, false, SameName(aggressor, bot.Name) ? aggressor : null);
        }

        // A bot from before the server's last start, or generated by a mod of its own: the profile's word for it,
        // unless the lethal hit says otherwise.
        return aggressor != null && Agrees(aggressor, eft.DeathCause)
            ? new Culprit(aggressor.Name, aggressor.Role, false, false, aggressor)
            : new Culprit(null, RoleOf(eft?.DeathCause), false, false, null);
    }

    private static bool SameName(Aggressor aggressor, string name)
    {
        return name != null && string.Equals(aggressor?.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase);
    }

    // The weapon that hit against the one in the killer's hands when the player died, and their roles.
    private static bool Agrees(Aggressor aggressor, DeathCause cause)
    {
        var weapon = aggressor.WeaponName?.Split(' ')[0];
        if (!string.IsNullOrEmpty(weapon) && !string.IsNullOrEmpty(cause?.WeaponId) && weapon != cause.WeaponId)
        {
            return false;
        }

        var role = RoleOf(cause);
        return role == null || string.Equals(role, aggressor.Role, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The killer's role in <c>DeathCause</c>. The game writes it only when it ran the killer's AI itself, on the
    /// raid's host. Elsewhere it stays at its default, marksman, and only the side tells a PMC.
    /// </summary>
    private static string RoleOf(DeathCause cause)
    {
        if (cause?.Role is not { } role)
        {
            return null;
        }

        if (role != WildSpawnType.marksman)
        {
            return role.ToString();
        }

        return cause.Side switch
        {
            PlayerSide.Usec => "pmcUSEC",
            PlayerSide.Bear => "pmcBEAR",
            _ => null,
        };
    }

    private string Clock(string location, EFikaTime time)
    {
        // Factory's time of day comes with the map, not with the clock.
        if (string.Equals(location, "factory4_day", StringComparison.OrdinalIgnoreCase))
        {
            return chronicler.Names.Label("factoryDay");
        }

        if (string.Equals(location, "factory4_night", StringComparison.OrdinalIgnoreCase))
        {
            return chronicler.Names.Label("factoryNight");
        }

        var now = weatherHelper.GetInRaidTime();
        return chronicler.Names.Clock(time == EFikaTime.PAST ? now.AddHours(12) : now);
    }

    private string NicknameOf(MongoId profileId)
    {
        return saveServer.ProfileExists(profileId) ? saveServer.GetProfile(profileId)?.CharacterData?.PmcData?.Info?.Nickname : null;
    }
}

/// <summary>Who killed a player, as far as the end of their raid tells.</summary>
/// <param name="Name">A nickname, a bot's name. Null when unknown.</param>
/// <param name="Role">The bot's role ("pmcUSEC", "bossKnight"...). Null for a player, or when unknown.</param>
/// <param name="Aggressor">The profile's record of the killer's hits, when it is about them: weapon, where it hit.</param>
internal sealed record Culprit(string Name, string Role, bool Self, bool Teammate, Aggressor Aggressor);

/// <summary>What a player's raid has been so far, when they left a map by transit.</summary>
/// <param name="Destination">The map the transit leads to, as the game names it ("Shoreline"). Null when unknown.</param>
/// <param name="PlayTime">The time spent on the maps already left.</param>
/// <param name="Victims">Everyone killed on those maps, already told: <see cref="Key"/> of each.</param>
internal sealed record Journey(string Destination, TimeSpan PlayTime, IReadOnlySet<string> Victims)
{
    /// <summary>A kill, the same on every map: the victim's profile id.</summary>
    public static string Key(Victim victim)
    {
        return victim.ProfileId?.ToString() ?? $"{victim.Name}|{victim.Role}|{victim.Time}";
    }

    /// <summary>
    /// Whether a raid starting on <paramref name="location"/> is where the transit leads. By the map's name too:
    /// Factory and Ground Zero each come in two versions, under two ids.
    /// </summary>
    public bool Reaches(string location, Names names)
    {
        return Destination == null
            || string.Equals(Destination, location, StringComparison.OrdinalIgnoreCase)
            || location != null && names.Map(Destination) == names.Map(location);
    }
}
