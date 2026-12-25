# Questing Bots 1.2.0 for SPT 5

OpenAI Codex ported [DanW’s Questing Bots](https://github.com/dwesterwick/SPTQuestingBots/tree/9f2c7dd7a2d73a4eb7a2e74d4cc1a4bfaf147cef) to **SPT 5.0.0 and EFT 48982** for solo raids. See the [port diff](https://github.com/nanomoeamezao/SPTQuestingBots/commit/c5425fd19a16545a256cfcb305378ae73a8c27c7) and [build instructions](README.md#build-and-install).

## What changed

- **Client and server.** Both target .NET 10. The client registers its Unity components with IL2CPP, wraps managed coroutines and replaces Mono code transformations with hooks on EFT methods. The build packages a private JSON library for quest data. The server uses SPT 5 routes for configuration, quest templates, map settings and raid timing.
- **Quest generation.** The [validator](Client/Helpers/QuestDefinitionValidator.cs) converts legacy placement zones and checks coordinates, actions, doors and switches. A bad objective can be skipped while valid objectives in the same quest survive. A missing walkable spawn point previously stopped quest generation on Interchange. The [builder](Client/Components/BotQuestBuilder.cs) now logs the missing target and continues.
- **Spawning.** The [server](Server/Services/Spawning/InitSpawningSystemService.cs) removes stock PMC waves only on maps where Questing Bots schedules PMCs. It handles regular, boss, custom and rolled waves. The server checks client metadata and configuration before enabling the mod. If stock waves are unavailable and the scheduler fails to initialize, the [startup guard](Client/Patches/RaidStartupGuardPatch.cs) blocks the raid and explains how to recover.
- **Movement and cleanup.** Patrol resumption checks that the bot is ready when control changes between AI layers. Bot disposal releases its objective manager. Raid teardown clears generators, assignments, registrations and group tracking before another raid starts.
- **Looting and extraction.** The forced-search timer starts only when Looting Bots accepts the request. A timed `Inhibit` delays scanning and `Default` leaves the policy alone. The [SAIN integration](Client/ExternalMods/LoadedModInfo/SAINModInfo.cs) handles the plugin ID casing difference and checks the extraction API and preset toggle before choosing SAIN. It falls back to EFT extraction when SAIN extraction is unavailable or disabled.

To keep stock waves and continue questing, set `bot_spawns.enabled` to `false` in the server configuration. To keep stock player Scav conversion too, disable `adjust_pscav_chance.enabled` separately. Restart both server and client. For SAIN extraction, enable both `questing.extraction_requirements.use_sain_for_extracting` and **SAIN Extract Behavior**.

## How the port was tested

OpenAI Codex created [SPT Raid Tools](https://github.com/nanomoeamezao/SPT-Raid-Tools). The tests used an adapted Raid Driver to run two raids per client launch, leave early and return through the results screens. Raid Observer checked world creation, ticking bots, disposal and menu returns. Additional mod-specific probes tracked assignments, AI layers, loot transfers and extraction requests for individual bots. Those probes are separate from the published base tools.

The paired tests used Looting Bots 2.0.0, SAIN 4.5.1, BigBrain 2.0.0 and Waypoints 1.9.0.

| Scenario | Observed result |
| --- | --- |
| Interchange with stock waves | In each raid, nine PMCs worked on objectives and two assignments reached `Completed`. The map accepted 159 of 193 shipped objectives. |
| Factory with the default scheduler | Six PMCs spawned per raid. One PMC completed a forced scan, acquired loot, resumed questing, entered SAIN combat and later switched to EFT extraction. Combat resumed before a confirmed exit. |
| Factory with SAIN extraction enabled | Five accepted requests reached the SAIN extraction layer across two raids. No successful exit was confirmed within the observation window. |

The Interchange and SAIN extraction runs used the final Questing Bots client and an earlier Looting Bots build. Separate [client fixtures](Client/Tests) covered all 13 shipped map files, a custom quest, invalid targets and a missing scheduling hook. Server checks also confirmed that disabling the scheduler restored stock PMC waves on Factory and Interchange.

**Limits.** The short software-rendered runs did not verify a single PMC completing the entire quest, loot, combat, resumed quest and extraction sequence. Player Scav timing, crowd spacing, other maps, standalone play and Fika remain unverified.
