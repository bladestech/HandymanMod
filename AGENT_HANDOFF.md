# Handyman Mod agent handoff

Updated 23 December 2026. This is a private PC prototype. Check `git status --short` and `git log -3 --oneline` before editing. The authoritative source is the working tree and the private [main branch](https://github.com/bladestech/HandymanMod). Keep local edits that have not been pushed. The last tested game was 7 Days to Die V3.5.0 b16, Steam build 27246757. Check the installed version again after any game update.

## What the owner wants

Players should build their own power stations or restore existing ones, form electricity companies and sell power to other players. Electricity comes first. HVAC follows later. Explain why a design choice is needed and distinguish measured behavior from proposed gameplay. The owner is busy and asked for automated work without requiring them to join. Coordinate a live player session separately.

Use **Sculta** for original models. Do not use Blender. Aim for realistic, worn 7 Days to Die materials. [HM-07](art/README.md) is the first example. The owner requested Gemini 4 Neon and Helium through Antigravity for parallel work where available. Keep private data, game files and credentials out of external prompts.

## Start here

1. Read [player commands and build instructions](README.md), [roadmap](ROADMAP.md) and [test guide](DEVELOPMENT.md).
2. From the project root in PowerShell 7 run `.\unit-tests.ps1`, then `.\package.ps1`. Packaging builds with the Windows .NET Framework compiler, references the installed game and bundled Harmony, reruns the tests and verifies the archive. Keep syntax compatible with that compiler. Only the Handyman folder in `dist/Handyman-0.1.0.zip` belongs in Mods.
3. This machine uses `D:\SteamLibrary\steamapps\common\7 Days To Die`. Override `-Game` for packaging if needed. The lab scripts have their own game path. Use the same game build on the server and client.
4. For model work run `.\art\build.ps1` with native Sculta 0.4.7. Supply `-Sculta` on a fresh checkout. Inspect the regenerated PNG and GLB before committing. The GLB is separate from the playable package. Unity import, collider, wiring offsets, distance rendering, AssetBundle and client compatibility still need work.

## How the prototype works

- `Handyman/Config` adds three items with stock visuals and provisional recipes. An industrial bank supports six 500 W engines. Preserve its 15,000 buffer and 11,250 refill until new tests justify changing them. Smaller buffers caused wraparound. Named plants group independent circuits. The dispatch planner previews assignments without altering wires.
- `src/HandymanMod.cs` hooks the server power update. Vanilla can skip traversing unchanged lines. Count the cached reading once per powered source update. Only the first service meter on a path bills. Exclude its own 1 W and discount partial draws that left devices off. Never advance power from a reporting command.
- `src/Commands.cs` handles /hm and !hm. `UtilityBook`, `ServiceAgreement` and `Statement` track owner and customer identities, private offers and exact microcredit payments. Test accounts start with 1,000 credits. Cancellation or an unaffordable update ends billing while power stays on. No Dukes move. The whole downstream branch is the customer's responsibility in this pilot.
- Save files are under the world's Handyman folder. `meters.bin` tracks lifetime totals by position. `companies.xml` holds registrations, projects, balances and agreements. The two files are saved separately. Back up the entire world together. Dirty state flushes every 30 seconds and on shutdown. Accounting can suspend after a save error. Preserve the files and inspect the error before restarting.
- `PlantOperations`, `Reports`, `StationWork` and `Restoration` provide owner reports, tracing and commissioning. A quest generator provides evidence of a restart. A separate fueled bank supplies the actual circuit. Keep equipment outside all chunks touched by the quest. [Reset trials](research/restoration.md) explain why one block beyond the building can still be unsafe.

## Reproduce the server evidence

Use fresh trial names. Run one server at a time on port 27955. These commands create disposable unlisted, password-protected, EAC-disabled worlds and quit automatically. Restart reuses the saved fixture and its compiled DLL. Start a fresh pair after changing code. Never connect to a lab world or put Z_Lab or the older probe DLLs in a playable save.

```powershell
$tag = Get-Date -Format yyyyMMddHHmmss
.\test-mod.ps1 -Trial "base$tag"
.\test-mod.ps1 -Trial "base$tag" -Restart
.\test-mod.ps1 -Trial "load$tag" -Suite Dynamic
.\test-mod.ps1 -Trial "site$tag" -Suite Survey
.\test-mod.ps1 -Trial "reset$tag" -Suite Reset
.\test-mod.ps1 -Trial "reset$tag" -Restart
.\verify-mod.ps1 -Integration "base$tag" -Dynamic "load$tag" -Survey "site$tag" -Reset "reset$tag"
```

The verifier refreshes selected text under research. Review the diff before pushing. Its defaults refer to ignored local runs. Other machines need fresh trials. Keep run, dist, personal saves, credentials, raw logs, game binaries and extracted game assets out of Git. Verify the destination remains private before publishing any authorized update.

## Evidence and limits

The original [relay trial](relay-results.csv) used a real player, unloaded chunks and a restart. Later alpha labs call native power methods directly with no players. [Electricity tests](research/electricity.md) cover generator limits, long spans, fuel cutoff, battery charging and trigger pairs. The price preview was tested with simulated player identities. [Dynamic results](research/dynamic.txt) and [restart results](research/integration.txt) are selected evidence. Synthetic traversal sizes are lower bounds. Two 100 m links created by the lab do not establish that a player can place or see them at all view distances.

## Next automated experiment

Test two independent paying meters under one generator at the same time. Extend `tests/Dynamic.cs` using fresh synthetic positions and separate buyer identities. The current sibling fixture uses an unmetered load. Start both branches below capacity, force an overload on only the second, then change their order and let vanilla update several times with no topology changes. Record the powered devices, raw draw, unbilled partial draw, and each customer's balance. Disconnect one branch while leaving its contract open, then reattach it. Confirm the other customer is unaffected except for the power that becomes available. Check conservation of buyer and seller credits and that a remote usage preview has no side effects.

Run the Dynamic suite first. For a meaningful change to accounting, also run the cold restart pair using the new DLL. Add explicit assertions to `verify-mod.ps1` when new scenarios pass. Use the existing pilot economy. This test directly addresses billing isolation on a shared plant and requires no decision about pooling multiple sources.

## Next decisions

Keep the currency, billing clock, automated disconnection, pooled generation and restoration rights open. Ask the owner before introducing irreversible economy or world changes. Leave HVAC room and temperature rules undecided. The next live test should use a separate playable disposable world with only the packaged mod and stock dependencies. Follow the checklist in DEVELOPMENT.md for a clean client, then two distinct users. Verify actual placement ownership, private messages, a capped agreement, leaving the area, disconnect, cold restart and a real Restore Power quest.
