using System;
using System.Reflection;
using FikaServer.Models.Enums;
using FikaServer.Services;
using HarmonyLib;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Services.Bot;

namespace RadioNorvinsk.Patches;

/// <summary>Each player's game calls this when their raid loads: remembers the map for the end of the raid.</summary>
public class LocalRaidStartPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(MatchController), nameof(MatchController.StartLocalRaidAsync));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, StartLocalRaidRequestData request)
    {
        PatchContext.Guard("Raid start", () => PatchContext.Raids?.OnLocalRaidStart(sessionId, request));
    }
}

/// <summary>
/// Each player's game calls this when their raid ends, with their profile as the raid left it.
/// A prefix: the saved profile still holds the pre-raid state (level) at this point.
/// </summary>
public class LocalRaidEndPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(MatchController), nameof(MatchController.EndLocalRaidAsync));
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, EndLocalRaidRequestData request)
    {
        PatchContext.Guard("Raid end", () => PatchContext.Raids?.OnLocalRaidEnd(sessionId, request));
    }
}

/// <summary>
/// SPT hands every bot it generates to its bot cache, a raid's bots as the raid's host asks for them: remembers who
/// they are, to name a player's killer at the end of the raid.
/// </summary>
public class BotGeneratedPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(MatchBotDetailsCacheService), nameof(MatchBotDetailsCacheService.CacheBot));
    }

    [PatchPrefix]
    public static void Prefix(BotBase botToCache)
    {
        PatchContext.Guard("Bot generation", () => PatchContext.Bots?.Add(botToCache));
    }
}

/// <summary>
/// Fika deletes a match when its host leaves the raid, which the host can only do once everybody else is out,
/// or when the match times out.
/// </summary>
public class MatchDeletedPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(MatchService), nameof(MatchService.DeleteMatch));
    }

    [PatchPrefix]
    public static void Prefix(MongoId matchId)
    {
        PatchContext.Guard("Match end", () => PatchContext.Raids?.OnMatchDeleted(matchId));
    }
}

/// <summary>The raid host's game reports the match status to Fika: IN_GAME once the raid is running.</summary>
public class MatchStatusPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(MatchService), nameof(MatchService.SetMatchStatus));
    }

    // No lambda here, unlike the other patches. A lambda would capture `status`, a Fika enum, in a field of a
    // compiler-made class. SPT lays out every class of a mod's DLL as it loads it, one mod folder at a time, in the
    // order the disk lists them. On a Linux server Fika's folder can come after this one, and the whole mod was refused.
    [PatchPrefix]
    public static void Prefix(MatchService __instance, MongoId matchId, EFikaMatchStatus status)
    {
        try
        {
            PatchContext.Raids?.OnMatchStatus(matchId, __instance.GetMatch(matchId), status);
        }
        catch (Exception ex)
        {
            PatchContext.Logger?.Error("[Radio Norvinsk] Match status failed.", ex);
        }
    }
}
