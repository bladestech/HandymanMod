# Development and test notes

Use the project root as the working directory. The mod targets the PC game on Windows. The standard test paths assume Steam on D. Adapt the game path if needed. These scripts require Windows PowerShell tooling and the stock Harmony assemblies that ship with the game. PowerShell 7 is used for testing.

## Fast checks

```powershell
.\unit-tests.ps1
.\build-mod.ps1
.\package.ps1
```

The standalone suite uses a scratch directory under run. It tests virtual balances, lifecycle, service agreements, authorization, statement privacy, meter file recovery, plant registration, spatial boundaries and dispatch planning. The comparison tests use an exhaustive solver on small random dispatch problems. The production planner searches subsets of at most nine new circuits. It maximizes the count served in each priority class, and breaks ties by minimizing changes and squared remaining capacity.

## Isolated server tests

Run one at a time. Use fresh trial names. Each trial writes a private, unlisted, EAC-disabled server configuration under run with a random password. The installed executable still connects to its normal game services and writes diagnostic logs under AppData. No client should connect to automated tests. Each process exits on completion. The timeout stops only the disposable test process.

```powershell
.\test-mod.ps1 -Trial integration01
.\test-mod.ps1 -Trial integration01 -Restart
.\test-mod.ps1 -Trial dynamic01 -Suite Dynamic
.\test-mod.ps1 -Trial sites01 -Suite Survey
.\test-mod.ps1 -Trial reset01 -Suite Reset
.\test-mod.ps1 -Trial reset01 -Restart
.\verify-mod.ps1 -Integration integration01 -Dynamic dynamic01 -Survey sites01 -Reset reset01
```

Restart uses the original trial files. Never copy a lab DLL into a playable world. Reset intentionally rebuilds a Navezgane quest site in the temporary world. Laboratory tests call the game power update method explicitly while nobody is connected. The earlier multiplayer relay trial with a real player used the game scheduler. Results and known limitations live in research. A packaging build does not launch a server.

## Next manual check

- Join a disposable alpha server from a clean PC client. Check all three recipes, names and icons. Test stock and transmission tools at 8, 50 and 100 m with different view distances. Verify meshes, server state and the cut wire after breaking a relay.
- Use two actual accounts to run the seller and customer steps in the README. Check that the installer can offer, only the customer can accept, an observer sees no private messages and a reconnect retains the account.
- Run a real Restore Power quest. Verify inspection before and after the activation and observe another player starting a quest at the same site. The automated test sets final activation metadata on an actual block.
- Back up a trial world and its Handyman subfolder together. Test joining, disconnecting, fuel depletion and restarting with the company owner offline.

## Project layout

- Handyman contains the manifest, XML patches, English localization and a locally compiled DLL.
- src contains the shipping C# code. tests contains isolated fixtures and the standalone suite.
- Probe.cs, RelayProbe.cs, LimitsProbe.cs and their scripts are earlier research tools, separate from the shipping package.
- run contains generated test worlds, server credentials, player data and diagnostic logs. Keep it private and excluded from Git.

## Continuing in another session

Start with the [agent handoff](AGENT_HANDOFF.md). It distinguishes live-player evidence from scripted power updates and includes a complete set of fresh trial commands.
