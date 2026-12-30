# Electricity limits on V3.5.0 b16

The local Windows Steam build was 27246757. These tests use isolated Navezgane saves. The diagnostic DLLs and long-wire XML override belong only in disposable test worlds. They are excluded from the Handyman package.

## Output

Each standard small engine added 50 W. One through six engines gave 50, 100, 150, 200, 250 and 300 W. The game multiplies OutputPerStack by a quality factor. Standard engines have no quality bonus. A stock six-engine bank supplied precisely 300 of 301 consecutive 1 W relays. The last relay stayed off.

MaxOutput, CurrentPower, MaxPower and the internal distribution amount are unsigned 16-bit integers. 65,535 is the largest representable value. It is not a tested safe plant rating. If six engines are installed, keep the sum of their individual contributions within range.

A stock generator stores 12,250 internal units and adds 11,250 per fuel unit when there is enough room. It can refill once per power update. A 3,000 W override with that buffer failed to provide a full draw on 250 of 1,000 forced recalculations. With steady cached demand, the internal buffer instead wrapped around 137 times in 1,100 updates. Vanilla caches prior draw and can subtract it even if the buffer is smaller. Raising only the output setting risks invalid fuel accounting.

For the prototype, 15,000 units leave 3,750 units of refill headroom. This covers any remainder below a 3,000 W maximum draw. Both steady and recalculated loads passed 1,000 measured updates after 100 warmup updates. Keeping the stock refill means ten times stock full-load consumption at ten times the power. The fuel model is provisional.

## Distance

The installed ItemActionConnectPower uses a default MaxWireLength of 15. The target must be within that limit. The player's distance from the start turns the in-range flag on below limit minus five, off above it and leaves it unchanged at equality. Distance above the limit cancels the link. At the end, the original block must still be available to the client.

The lab XML set the tool value to 106. The mod instead defines a separate tool with this value, giving a little room to stand by a target 100 m away. A 50 m link followed by a 100 m link passed 8 W and reloaded intact. Connections were created with SetParentWithWireTool on the server. Test a real client at different view distances before promising a practical range. Mesh appearance, sag, aiming, collision and manual wire placement remain unverified.

## Circuit size

The standard wire tool rejects a new connection when the starting block already has more than eight children. Nine direct children worked after restart. Save data and network updates store the number of direct children in one byte. Do not treat 255 as a usable player limit. The tree as a whole has a different constraint. The game recursively visits descendants and recursively writes them during saves.

| Workload | Result |
|---|---|
| 301 physical relays in series | All links persisted, stock generation powered 300 |
| Nine branches | Nine live before and after restart |
| 512 one-watt nodes in a synthetic chain | Traversal and serialization passed |
| 1,000 nodes with up to eight children | 8.01 microseconds per forced traversal |
| 10,000 nodes with up to eight children | 114.09 microseconds |
| 50,000 nodes with up to eight children | 565.18 microseconds, 1,449,987 serialized bytes |

Synthetic measurements used plain PowerItem objects, preallocated with an incoming power budget of 65,535, a warmup batch and the median of seven batches. Timing excludes serialization, mesh work, network synchronization, chunk loading, players and mods. The game skips traversal on stable demand. These measurements establish tested lower bounds on traversal capacity. No hard world-wide maximum was established. Avoid deep lines where a branching distribution system can serve the same area.

## Reproduction

Use limits-server.ps1 on a fresh trial and repeat with -Restart. No player is required. The test drives native generator updates explicitly. See limits.txt for the corrected supply tests and restart.txt for the original physical circuits. An earlier synthetic supply test did not flag the initial load change and recorded zeroes. It was discarded and repeated with the flag set. The earlier multiplayer experiment in ../relay-results.csv used a real connected player and the native server scheduler.

## Real switch and battery classes in a controlled circuit

The dynamic suite drives vanilla classes on the dedicated server with no players connected. With two 1 W switches in series ahead of a 7 W load, the first switch drew 1 W when open regardless of the second. Closing only the first drew 2 W. Closing both drew 9 W. The service meter itself used an additional 1 W that never appeared on the bill. Motion sensors, pressure plates and mixed trigger rules need separate tests.

The test put a car battery eight charge steps below full into a stock battery bank behind a meter. Four available watts produced no charge. Five available watts restored all eight steps over the run and metered 40 W-updates. The reading then stayed at 40 for four more updates. With the generator updated first the initial refill also ran on the battery's own update, so the cell reached full one update before upstream demand settled. With the bank first the readings tracked the charge steps exactly. These results cover explicit calls in both orders. Player-driven scheduler timing and battery discharge under load remain separate checks.

## Fuel warning

A V3.5.0 b16 industrial bank refills its buffer by 11,250 when there is enough room. Consuming the final fuel unit switches the source off before that update delivers power. For a running bank under steady load the useful amount is the current buffer plus fuel times the refill size, less the full buffer capacity. Divide positive amounts by measured demand and round up to predict remaining powered updates. A zero or negative amount means refuel before the next update. An idle line has no time estimate.

The dedicated test compared this forecast to native shutdown for four loads (8, 499, 1,000 and 3,000 W), four initial buffers (0, 3,750, 3,751 and 15,000) and three initial fuel counts (1, 2 and 4). All 48 matched. Changes in consumption or a refill invalidate a previous forecast. See dynamic.txt.

## Trigger pairs and the price preview

The server tried all 25 ordered pairs of vanilla switch, timer, motion, pressure plate and tripwire types with four input combinations. Each case ran for four generator updates. The trigger classes received a 1 W test requirement and the end load used 7 W. Two sensors (motion, plate or tripwire) both consumed their control power and either active sensor could turn on the load. Other combinations required both active, and an inactive upstream control kept the downstream one from drawing. All 100 matched both the source draw and the meter after excluding its own overhead. The test sets sensed states directly and selects always-on or disabled timer schedules. It does not simulate a character crossing a plate or a time boundary.

The participant simulation also verified a 7 W price preview on a pending offer, denial to a third party, a reading for the seller after acceptance, and denial to the buyer after cancellation. None of the queries advance power or debit an account. They reuse the measurements used for the last billing update.

## Battery depletion and cached demand

A battery with two remaining charge steps supplied 180 units to a 1 W meter and a 7 W light. The bank had four units left after 22 updates. The last update depended on whether the game reused its previous demand calculation.

| On update 23 | Lamp powered | Cumulative downstream draw | Unbilled | Billable |
| --- | --- | --- | --- | --- |
| Unchanged circuit | Yes | 161 | 0 | 161 |
| Forced demand refresh | No | 157 | 3 | 154 |

In the first case vanilla still reported 8 W and the lamp remained powered for that last update. A forced refresh only sent the remaining 4 W, including 1 W to the meter. The last 3 W failed to power the lamp and were excluded. Both lamps were off by update 24. The test compares the running bill to the actual powered state on every update through 30. Billing follows powered service as simulated by the game. It does not attempt to correct vanilla energy conservation.

## One supplier serving two customers

Two branches each drew 1 W for a meter and 7 W for a lamp. Each buyer had a separate agreement at a different price. The test ran six updates in each phase.

| Phase | North draw after meter | South draw after meter |
| --- | ---: | ---: |
| 16 W available | 7 | 7 |
| 13 W available | 7 | 4 |
| 13 W with branch order reversed | 4 | 7 |
| South disconnected | 7 | 0 |
| Both reconnected at 16 W | 7 | 7 |

North drew 192 W-updates and South drew 150. Each had 24 unbilled W-updates. The buyers paid 504 and 1,386 microcredits respectively. Each update checked the two balances, seller revenue, individual draw and losses. The circuit uses actual vanilla power classes with simulated accounts. It also shows why the dispatch preview cannot guarantee fairness when overloaded. Vanilla allocation depended on branch order.

## Two customers across cold restarts

The Shared suite places one industrial bank, two service meters and two lamps in a Navezgane save, then boots the server three times. North pays 3 credits per million W-updates and South pays 11. Restarted boots leave every chunk unloaded.

| Point | North W-updates | South W-updates | North paid | South paid |
| --- | ---: | ---: | ---: | ---: |
| End of boot 1 | 700 | 700 | 2,100 | 7,700 |
| Boot 2 before any power update | 700 | 700 | 2,100 | 7,700 |
| Boot 2 after 50 updates | 1,050 | 1,050 | 3,150 | 11,550 |
| South wire cut, 40 updates | 1,330 | 1,050 | 3,990 | 11,550 |
| Boot 3 before any power update | 1,330 | 1,050 | 3,990 | 11,550 |
| Still cut, 30 updates | 1,540 | 1,050 | 4,620 | 11,550 |
| Reconnected, 60 updates | 1,960 | 1,470 | 5,880 | 16,170 |

Payments are in microcredits. Meter keys, agreement numbers and rates matched throughout. The cut survived the restart, South's agreement stayed open, and reconnecting added no catch-up charge. Supplier revenue equalled both purchases at every row.

The third boot then ran South to its one-credit limit. Billing ended on the first update that would have exceeded it. The lamp stayed on, North kept its agreement, and the supplier and South each received one notice. A low fuel forecast of 20 updates matched delivery, and the next update failed. Power updates were called directly and the notice recipient was simulated. See shared.txt.

## Pooled plants and battery energy

A stock battery bank takes 5 W-updates to add one charge step and returns 90 when it is spent. That is 18 times the input. Harmless for a private base, it would make a pooled plant a source of free power. Handyman equipment therefore uses its own bank and cell. A step costs 450 and returns 360, whether the bank is pooled or wired downstream like a stock one. Stock equipment is unchanged and cannot be registered.

The switchboard replaces the vanilla send step for itself and its sources. Each update it adds up what every source can give, forces a fresh demand traversal only when supply changes matter, then draws solar, battery and fuel in that order. Customer meters keep working because the switchboard is still an ordinary vanilla generator to them.

The Pool suite checked on every update that the switchboard load equalled the energy leaving the sources, with the update order rotated. Ratings were 600 W solar, 1,200 W battery and 3,000 W generation.

| Condition | Load | Solar | Battery | Generator |
| --- | ---: | ---: | ---: | ---: |
| Light load | 41 | 41 | 0 | 0 |
| Above solar | 651 | 600 | 51 | 0 |
| All sources | 2,301 | 600 | 1,200 | 501 |
| After sunset | 2,301 | 0 | 1,200 | 1,101 |
| Battery off | 2,301 | 0 | 0 | 2,301 |

At light load the remaining solar output charged the battery. Over 400 updates, 223,600 W-updates restored 497 steps worth 178,920, which is 80%. Loss of all supply, recovery, overload, a separately wired source and a cold restart also passed. Sunlight was set directly for the dispatch checks. See plant.txt.

One loophole remains by design. A newly crafted Grid Cell starts full, as stock batteries do, so its materials carry a little energy.
