# Handyman Mod roadmap

Target PC V3.5.0 b16. Electricity comes first. The client asset pack for original models is part of the planned release. Functional tests currently reuse built-in models.

## Verified baseline
- [x] Local server with a real player, unloaded fuel use, relay interruption and cold restart. See relay-results.csv.
- [x] Measure generator capacity, long spans and branching. See research/electricity.md.
- [x] Separate industrial bank, wire tool and meter with provisional workbench recipes.
- [x] Demonstrate branch metering and virtual payments across cold restart in a controlled world.
- [x] Inspect Electric Company and Hybrid Energy Substation in Navezgane without modifying their quest infrastructure.
- [x] Run a real prefab reset in a disposable world. Equipment sharing an edge chunk disappeared on restart. A separate exterior chunk passed.
- [x] Test virtual customer offers, privacy, overload discounts, removal, named plant reporting and account persistence.
- [x] Verify series switches, charging in both update orders, battery depletion with cached and refreshed demand, and generator fuel forecasts at 48 operating points.
- [x] Create and inspect an original HM-07 model with Sculta. Integration into the client pack remains open.
- [x] Verify metering on 100 pairs of trigger states and give both parties a private cost preview before acceptance.

- [x] Verify two simulated paying customers share one bank without cross-billing during overload or reconnection.

## Development priorities

1. Verify timed activation and actual sensor detection with a player. Compare battery discharge and upstream charging with the normal scheduler.
2. Validate dedicated-server chat, account ownership, crafting, long-wire placement and visibility with a stock client. Test two distinct connected players before treating the economy as multiplayer-ready.
3. Confirm inspection during an actual player quest. The simulator used the running state on the original generator. Extend commissioning to other verified sites.
4. Named plants group independent generator banks for operations reporting. Determine how independent generators should share a load, then test isolation and failures. Avoid direct multi-parent wiring in vanilla.
5. Connect payments to a player economy once currency, pricing and disconnection behavior are decided. Test credits are disposable. No Dukes move in the prototype.
6. Build original models and their matching client asset pack. First targets are the service meter, transmission support and generation equipment. Keep save IDs stable, test collisions, attachment points, wire offsets and distant visibility, then test joining with an absent or outdated pack.
7. HVAC design follows the electricity milestones. Agree on the room and temperature model before implementing it.

## Open choices

- Player companies are in scope. Wholesale markets and competing interconnected grids have no agreed rules yet.
- A quest reset can erase an installation. Decide whether sites become protected concessions or rely on service equipment outside the reset area.
- Provisional rates use server power updates. Choose an in-world billing unit after measuring time scaling.
- Decide how rental, permission and customer disconnection should work before allowing costly transactions.
