# Handyman Mod 0.1.0

A dedicated-server electricity prototype for 7 Days to Die PC V3.5.0 b16. Use a disposable world. The economy uses test credits. No Dukes or inventory items change hands during billing.

## Build from source

On Windows with PowerShell 7 and .NET Framework 4.x, run the following from the repository root. Supply your own game installation. Game assemblies are never redistributed.

```powershell
.\package.ps1 -Game "D:\SteamLibrary\steamapps\common\7 Days To Die"
```

The build produces `dist/Handyman-0.1.0.zip` and verifies it by extracting and comparing each packaged mod file. Only the Handyman folder inside the archive belongs in Mods. See [development and tests](DEVELOPMENT.md), [electricity research](research/electricity.md), [restoration trials](research/restoration.md) and [roadmap](ROADMAP.md).

## Install on a test server

1. Stop the server. Keep an independent backup of the world before experimenting with new block IDs.
2. Extract the Handyman folder into the dedicated server Mods directory, next to the stock 0_TFP_Harmony folder. Check for Mods/Handyman/ModInfo.xml and Mods/Handyman/Handyman.dll. Leave the experiment folders outside Mods.
3. For the tested setup use a private, password-protected server with EACEnabled set to false. Check for `[Handyman] Meters ready` in the server log.
4. Join with the matching PC build. The current XML refers only to built-in assets. A clean client joining this specific alpha still needs verification. Future original meshes and icons will require a matching client asset pack.

Remove the mod only with the server stopped. Restore the pre-mod save if you need to return a world to vanilla. Do not delete the utility files to clear a bill.

## Build a circuit

Craft a bank, tool and meter at a workbench. The upgrade recipes consume a vanilla generator bank, wire tool and relay respectively plus parts. The equipment uses placeholder models. Check the names and icon tints.

| Device | Use |
|---|---|
| Industrial Generator Bank | Add up to six engines and fuel. Each engine supplies 500 W. Peak output is 3,000 W with all slots filled. |
| Transmission Wire Tool | Start at the generator and connect to a relay or service meter. Try a short span before a 100 m run. Both endpoints must be available to the player during placement. |
| Electricity Service Meter | Have the future supplier place it. Connect supply to the meter and then wire the customer's loads downstream. Meter overhead is 1 W. |

For a multi-bank station, register each bank under one plant name. Each bank supplies its own circuit. For instance, a workshop and a residential feeder can run from different banks at the same plant. The operator report sums the readings. Spare capacity cannot flow between lines.

The server measures downstream draw in W-updates. One 7 W light over 100 electrical updates produces 700 W-updates. This is a simulation counter. It does not represent real-world watt-hours. Vanilla can debit partial power on overloaded branches even when a device stays off. The meter tracks the raw draw and discounts partial allocations to unpowered ordinary loads from the test bill. Keep one meter per customer branch. Only the first meter on a path records usage. Downstream meters are ignored. For best results connect the meter directly to a generator or through ordinary relays.

## Restore service at an existing company

This pilot records a witnessed restart and an exterior circuit. It keeps the original quest machinery available for future quests. It grants no free energy, land ownership or exclusive concession.

1. Register a company. At the Electric Company use `/hm survey` to see the full rectangle of chunks touched by the site.
2. During a Restore Power quest restart the existing generator. Stand within five metres of the running machine and enter `/hm inspect`. The prototype checks the machine state. It does not award quest credit or verify who turned it on.
3. Build your industrial bank outside the reported chunk rectangle, within 100 m of the site boundary. Place the service meter and its load outside too. Avoid overlapping other quest areas. Register the bank with `/hm bind West`.
4. Wire the bank directly to your meter and then to a powered device. Supply fuel, fit an engine and turn it on. Use `/hm commission` beside the bank.
5. Check `/hm site 1` from anywhere. A disconnected load or stopped bank takes the service offline. Unbinding releases the association.

The initial survey found a quest generator at Electric Company in Navezgane. The substation contains decorative transformers and supports survey only. Commissioning checks the bank, one directly connected meter and its first powered downstream device. It cannot protect the rest of the circuit from quests.

## Sell power in a test world

Player commands use in-game chat. Use `!hm` as an alternate prefix if the chat interface reserves slash commands. Check that the installer can see the meter within four blocks. Confirm the location before accepting a quote. Billing is based on the entire downstream circuit, so place a meter on a dedicated branch and protect wiring from third parties. Accounts start with 1,000 test credits. The current pilot has one company per owner.

| Command | Purpose |
|---|---|
| `/hm account` | Read your current player number and balance. Give the number to the supplier. |
| `/hm statement` | Read total sales, purchases, balance and active customer and supplier counts. |
| `/hm company NorthGrid` | Register a company using a unique 2–24 character name. |
| `/hm bind East` | Register the nearest industrial bank you own under the plant East. Repeat beside each bank. |
| `/hm plants` | List your first ten plant names. |
| `/hm plant East` | Check generation, fuel and availability, including remote banks. |
| `/hm bank East 1` | Read position, fuel, remaining updates at the current load, wires and spare capacity. |
| `/hm plan East 1200! 600 80?` | Preview three new feeder loads in watts. Priority goes to critical loads marked !, then ordinary loads, then optional loads marked ?. |
| `/hm unbind` | Remove the nearest bank from your records without breaking the circuit. |
| `/hm meter` | Read current draw, delivered watts, and lifetime totals for the nearest meter. |
| `/hm trace` | Trace upstream links and check for a disconnected line, empty tank or missing generation capacity. |
| `/hm survey` | Identify a known utility POI and its reset bounds. This leaves quest machinery untouched. |
| `/hm offer 171 5` | Offer player 171 a rate of five test credits per million W-updates. Both players must be online for an offer. |
| `/hm list` | List recent agreements. Use `/hm list 2` for the next page. |
| `/hm show 1` | Inspect agreement 1, its rate, usage and total paid. |
| `/hm usage 1` | Preview the current load and projected cost for 1,000 updates on a pending or accepted agreement. |
| `/hm accept 1` | Customer accepts agreement 1. Only subsequent consumption counts. Use `/hm accept 1 25` to cap total spending on it at 25 test credits. |
| `/hm cancel 1` | Either party ends agreement 1. |

The planning command makes no wiring changes. It fits up to nine proposed circuits across up to six registered banks. It reserves current measured draw and existing wire slots, ignores offline banks and keeps each proposed feeder on a single bank. Include all relay and meter overhead in your proposed wattage. Variable loads can change after the preview. Bank numbers follow registration order and can change on removal.

Only the seller and customer can preview an agreement. A 7 W lamp at seven credits per million W-updates would cost 0.049 credits over 1,000 updates. The preview uses the last measured load and excludes partial draws that left devices off. It does not reserve a price or limit consumption. A cancelled contract no longer gives access to remote readings.

When an accepted contract draws power, the server transfers exact millionths of test credits from the buyer to the seller. The pilot permits free delivery before acceptance or after cancellation. If the next update would exceed the chosen spending limit or overdraw the account, the contract ends and the circuit stays live. A meter removed by normal block destruction closes the contract. The cumulative location counter survives replacement. A new customer starts a new agreement with zero billed usage.

The vanilla grid runs while a player is present anywhere on the server. Expect electricity usage to continue if the customer leaves and somebody else is still playing. The server stores test balances and agreements under the world save in Handyman/companies.xml and location counters in Handyman/meters.bin. Files include player identifiers and belong on the server. They use independent replacements with backups. Save both together with the world. The server periodically checkpoints changes and flushes on shutdown. A crash can lose recent readings.

## Test status

Server-side tests simulate placement and invoke the game's electrical methods. They do not prove the real client user interface, mesh rendering, private reply display, installer assignment during networked placement or two-player trading. Do not use this pilot for a public economy. Shared generation between independent banks, direct operation of existing machinery, custom models and HVAC remain in development.

## Original model preview

The [HM-07 service meter](https://github.com/bladestech/HandymanMod/blob/main/art/README.md) is a Sculta prototype for the future client pack. The downloadable server build still uses the stock visual.
