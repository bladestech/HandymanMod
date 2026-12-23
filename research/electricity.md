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
