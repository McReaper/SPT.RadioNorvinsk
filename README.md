# SPT.RadioNorvinsk

[![Downloads](https://img.shields.io/github/downloads/McReaper/SPT.RadioNorvinsk/total)](https://github.com/McReaper/SPT.RadioNorvinsk/releases)

![Radio Norvinsk](docs/media/thumbnail.jpg)

Server mod for **SPT 4.1.6 + Fika** that gives your server a radio host. **Radio Norvinsk** announces the notable moments of your friends' sessions in a Discord channel, in the voice of a calm local radio with a dry joke now and then, and never notifies anyone.

Server-side only: players install nothing.

> 📻 So, I'm told there's a crowd on Customs: Reapy, Dima and Kolya. It's going to get noisy.
>
> 🎯 Head, eyes, for Kolya on Customs. The helmet couldn't do a thing.
>
> 📻 Reapy and Dima just extracted on Customs, after 34 min in the raid.<br>
> 👑 And along the way, Reapy got **Reshala**: M4A1, 87 m, head 🎯.<br>
> And Dima reaches level 23.
>
> 📻 Dima logs off after 2h14. The bitcoin farm, meanwhile, keeps running.

## What it posts

| Event | When | Switch |
|---|---|---|
| Connection | A player's game logs in with their profile. | `events.connect` |
| Disconnection | A player quits the game, or a game that dropped stays gone for `reconnectGraceMinutes`. The message gives the session's length. | `events.disconnect` |
| Raid start | A PMC raid starts: one message for the whole Fika squad, with the map and the in-raid time. | `events.raidStart` |
| Death | A player dies in a PMC raid: killer and what they were (scav, raider, boss...), weapon, body part, map, time in raid. The cause shows when it isn't the killer's bullet (bleeding, fall, mine...). Missing in action counts as a death. | `events.death` |
| Extraction | Players extract from a PMC raid, run-throughs included: one message for everyone who got out, once the raid is over. A transit to another map gets its own message too, one for the squad: who goes on, and where to. | `events.extraction` |
| Level up | A player gains a level, in a raid or out of it (quest rewards). The prestige shows once the player has one. | `events.levelUp` |
| Boss kill | A player kills a boss in a PMC raid: weapon, distance, body part. The Goons and the cultist priest count, the guards and Kaban's snipers don't. With TacticalToaster's Black Division mod, Wedge and every Black Division operator count too, each operator under their callsign: "Vector (Black Division)". | `events.bossKill` |

A player's raid is told in one message: how it ended, then the bosses they killed and the level they reached in it. Bosses come out at that point, not when they fall: the server only learns about kills when the player leaves the raid.

Deaths go out as they happen. Extractions wait for the end of the raid, when the Fika host leaves (Fika only lets the host leave once everyone else is out), and the squad gets a single message: who got out, then each one's bosses and level. A player who got out alone gets their own message.

A transit ends a map, not the raid: the Fika match carries on to the next map. Fika only lets the squad through all together, everyone still alive, so the map is over for everybody. Its extractions go out then, followed by one message for the squad's transit, with the bosses killed on that map. The raid's time adds up over its maps, and each map's bosses are told once, at the end of that map: the game carries a raid's kills over from map to map.

With the extraction or death switch off, the bosses and the level still go out, in a message of their own. A level reached outside a raid gets a message of its own too.

Raid starts and deaths (missing in action too) come with a small card of facts. The other messages are text only. Scav raids are ignored entirely.

Quitting the game from its menu ends the session at once. A game that drops without quitting (crash, lost connection, slow PC) and comes back within the grace delay stays in the same session, and nothing is posted either way.

Deaths get lines picked for the situation when one applies, from the most specific to the plain one: suicide (own grenade), friendly fire, fall, bleeding, explosion, a cause nobody fired (dehydration, radiation...), killed by a boss, within the first 2 minutes, head-eyes, by a scav.

With [Raid Review](#raid-review) on the server, a raid's last message ends with a link to its recording.

After midnight comes the night show: until 05:00, the radio's messages open with 🌃 instead of 📻. Deaths keep their 💀 and 🎯.

**No pings, no notifications.** Every message goes out with Discord's *suppress notifications* flag and an empty `allowed_mentions`. Nobody gets pinged, not even by a nickname like `@everyone`.

## Requirements

> [!WARNING]
> Radio Norvinsk requires **[Fika](https://forge.sp-tarkov.com/mod/2326/project-fika) 2.4.x** on the server. It hooks Fika's server mod, so SPT refuses to load Radio Norvinsk without it. Fika is the only mod it requires.

- SPT 4.1.6
- Fika 2.4.x
- A Discord channel where you can create a webhook.
- Optional: Ekky's [Raid Review](https://github.com/ekky-llc/spt-raid-review), for a link to each raid's recording. See [Raid Review](#raid-review).

## Install

1. Download `RadioNorvinsk-<version>.zip` from the [releases](https://github.com/McReaper/SPT.RadioNorvinsk/releases) and extract it into your SPT folder, the one that holds `SPT_Runtime`. The mod lands in `SPT_Runtime/user/mods/RadioNorvinsk/`.
2. Start the server once. It creates `config/config.json` in the mod's folder and asks, in the console, for a webhook URL. Until it has one, the radio stays off.
3. In Discord, open the channel's settings > *Integrations* > *Webhooks* > *New Webhook*, copy its URL and paste it as `webhookUrl`.
4. Restart the server. The console prints:

```
[Radio Norvinsk] On the air, in 'en'.
```

The webhook URL is a secret: anyone who has it can post in the channel.

To give the radio its face, set `persona.avatarUrl` to `https://raw.githubusercontent.com/McReaper/SPT.RadioNorvinsk/main/docs/media/avatar.png`.

Fika has a Discord webhook of its own, in `fika.jsonc`. Leave it off: it would announce raid starts a second time.

To update, extract the new zip over the old one. Your `config/config.json` is kept, and completed with any new settings.

## Configuration

`config/config.json`, created with these defaults and read when the server starts. Comments are allowed.

When an update brings new settings, the next start adds them to your file with their defaults and lists them in the console. Your values stay as they are, but the file's comments are lost in that rewrite. Otherwise the mod leaves the file alone.

| Key | Default | Meaning |
|---|---|---|
| `webhookUrl` | `""` | Discord webhook to post to. Empty: the radio stays off. |
| `language` | `"en"` | A file name in `locales/`, without `.json`. |
| `persona.name` | `"Radio Norvinsk"` | Name shown on each message. |
| `persona.avatarUrl` | `""` | Public image URL shown on each message. Empty: the webhook's own avatar. |
| `events.connect` | `true` | Post connections. |
| `events.disconnect` | `true` | Post disconnections. |
| `events.raidStart` | `true` | Post PMC raid starts. |
| `events.death` | `true` | Post deaths and missing in action. |
| `events.extraction` | `true` | Post extractions and transits. |
| `events.levelUp` | `true` | Post level-ups. |
| `events.bossKill` | `true` | Post boss kills. |
| `reconnectGraceMinutes` | `10` | How long a game that dropped without quitting can be gone and still be in the same session. |
| `raidReviewUrl` | `""` | Raid Review's page as your players open it, e.g. `http://my-server:7829`. Empty: no link. Unused without Raid Review. See [Raid Review](#raid-review). |

Discord keeps each avatar it has fetched for a given URL. After changing the image behind the same URL, add `?v=2` (then `?v=3`...) to the URL so Discord fetches it again.

Each message is logged in the server console in tan, with Discord's response time. Warnings and errors keep SPT's yellow and red.

```
[Radio Norvinsk] Posted death.headEyes (Kolya) (142 ms).
```

## Raid Review

With Ekky's [Raid Review](https://github.com/ekky-llc/spt-raid-review) installed on the server, each raid's last message ends with a link to the raid's recording:

> 📻 Reapy and Dima just extracted on Customs, after 34 min in the raid.<br>
> 🎞️ [Watch the raid on Raid Review](#raid-review)

- **Which message.** The squad's extractions, which already wait for the end of the raid. When nobody got out, the raid's last death: it goes out as usual, and the link is added to it once the raid is over, so Discord marks it as edited.
- **Transits.** Each map of the raid has a recording of its own. A map left by transit links to its recording in the transit's message, and the raid's last map gets its link as above.
- **When.** The link only exists once the raid is over: each game sends its recording to Raid Review as it leaves the raid. Radio Norvinsk looks for it when the Fika host has left, the last one out, and waits up to 20 s more for it.
- **Which recording.** Each player whose game runs Raid Review's plugin records the raid on their own. The link opens the host's recording, the only one with the bots' AI (SAIN, quests), or else the longest one. Without any recording, there is no link.
- **Setup.** Set `raidReviewUrl` to Raid Review's page as your players open it in their browser: the server's address and Raid Review's `web_client_port` (7829 by default). The server can't guess the address its players use. While the setting is empty, the console says so at start.
- **No dependency.** Radio Norvinsk finds Raid Review when the server loads it, and reads its recordings through the web API its page uses. Without Raid Review, nothing changes.
- Raid Review keeps its last 30 recordings by default (`autoDeleteLimit` in its config), and every player who records counts: with a squad of three, about 10 raids. Older links lead nowhere.

## Languages

`en` (default) and `fr` ship with the mod. To add one, copy `locales/en.json` to `locales/<code>.json`, translate it and set `language` to `<code>`. Any key the file lacks is said in English. Updates replace `en.json` and `fr.json`: put your own lines in a file of your own.

Each key under `lines` holds several variants. They take turns by the week, so the radio doesn't keep saying the same things:

- **Each week says a third of a key's lines**, never fewer than four, and the next week the next third. One week never repeats the one before, and every line comes back every three weeks or so. A key with fewer than 8 lines says all of them every week.
- **Within the week**, the radio goes through all of them in random order before any comes back, and never says the same one twice in a row.
- **Lines for a day of the week** go under `days`, by day (`monday` to `sunday`) then by key: `days.friday.connect` joins `lines.connect` on Fridays, with the same placeholders. Your own language's `lines.<key>` leaves out English's day lines for that key, so give it its own `days` too.
- **The radio's day starts at 05:00**, server time: a Friday night session that runs past midnight still gets Friday's lines. Weeks start on Monday at 05:00. In Docker, set the container's `TZ` (e.g. `Europe/Paris`), or the server's time is UTC.
- **From midnight to 05:00**, a line that opens with 📻 opens with `formats.nightIcon` (🌃) instead. Leave it empty for no night icon.

Placeholders:

| Key | Placeholders |
|---|---|
| `connect` | `{player}` |
| `disconnect` | `{player}`, `{duration}` |
| `raidStartSolo`, `raidStartSquad` | `{player}` (first of the squad), `{squad}`, `{count}`, `{map}`, `{mapAt}`, `{time}` |
| `death`, `death.<situation>` | `{player}`, `{killer}`, `{boss}`, `{weapon}`, `{map}`, `{mapAt}`, `{raidTime}` |
| `mia` | `{player}`, `{map}`, `{mapAt}`, `{raidTime}` |
| `extract`, `extractRunThrough` | `{player}`, `{map}`, `{mapAt}`, `{raidTime}` |
| `extractSquad`, `extractSquadRunThrough` | `{squad}`, `{count}`, `{map}`, `{mapAt}`, `{raidTime}` (the longest). `extractSquadRunThrough` when every one of them ran through. |
| `transit` | `{player}`, `{map}`, `{mapAt}` (the map left), `{destination}`, `{destinationAt}` (the next one), `{raidTime}` (on every map so far) |
| `transitSquad` | `{squad}`, `{count}`, `{map}`, `{mapAt}`, `{destination}`, `{destinationAt}`, `{raidTime}` (the longest) |
| `levelUp` | `{player}`, `{level}` ("12", or "12 (prestige 1)" once the player has prestiged) |
| `bossKill` | `{player}`, `{boss}`, `{weapon}`, `{distance}`, `{map}`, `{mapAt}` |
| `endBoss`, `endBossShort` | `{player}`, `{boss}`, `{details}` ("RSASS, 15 m, head 🎯"). `endBossShort` when nothing is known of the shot. |
| `endBosses` | `{player}`, `{bosses}` |
| `endLevel` | `{player}`, `{level}` |

An end-of-raid message opens with the outcome's line (`extract`, `extractSquad`, `transit`, `death`...) and adds the `end…` lines after it, so those carry no 📻. When the outcome isn't announced, `bossKill` or `levelUp` opens it instead. A killed boss stands out: its name goes through `formats.bossName` (bold), and its `endBoss` or `endBosses` line through `formats.bossLine`, on a line of its own (a quote with 👑). Deaths open with 💀 instead of 📻, head-eyes deaths with 🎯, and a hit to the head reads "head 🎯" wherever it is told (`formats.headHit`). The link to a raid's recording comes last, on a line of its own, from `formats.raidReview` (`{url}`).

`{mapAt}` is the map with its preposition, from `mapsAt` ("on Customs", "sur Customs"). The other sections (`maps`, `roles`, `bodyParts`, `headSegments`, `causes`, `labels`, `formats`) name what the game only gives as ids. Weapon names come from the game's own translations.

## Build

Requires the .NET 10 SDK and an SPT 4.1.6 install with Fika: the build references `FikaServer.dll`.

```sh
dotnet build -c Release -p:SPTPath="C:\SPT"
# add -p:InstallToSPT=true to copy the DLL and locales into SPT_Runtime/user/mods/RadioNorvinsk
# add -p:Dist=true to build dist/RadioNorvinsk-<version>.zip, the release archive
```

If the repo sits in `<SPT>/Development/SPT.RadioNorvinsk`, `SPTPath` can be omitted. The version is set once, in `RadioNorvinsk.csproj`.

## License

[MIT](LICENSE.md).
