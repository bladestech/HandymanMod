# What happens when a quest resets the Electric Company?

Tested in the stock Navezgane world in V3.5.0 b16. A diagnostic mod called PrefabInstance.ResetBlocksAndRebuild on utility_electric_co_01 using the restore_power tag. This reproduces the prefab rebuild. Starting or finishing a trader quest as a player was outside the test.

## Trial 1

The building footprint runs from X −547 to −506 and Z −474 to −433. The circuit used a bank at X −578, a meter at −548, a light at −548 and an unrelated interior control at −545. The reset removed the interior control. The exterior light still worked immediately afterward. After restart the game removed both the meter and light from the power network because their chunk data no longer existed. Those blocks were one block outside the prefab but still in its chunk. See reset-edge.txt.

## Trial 2

The meter and light moved to X −564. The operator recorded the quest generator in its running state and registered an independently fueled service bank. The circuit ran before and after the prefab reset and delivered power immediately on a cold restart. Switching off the generator was reflected in the site status. See reset-exterior.txt. The lab simulated the final generator metadata on a real quest block, without changing production quest behavior.

## Placement

The conservative rectangle for this site covers X −560 through −497 and Z −480 through −433. A player building west of the station should place all permanent equipment at X −561 or farther west. The service bank must also be within 100 m of the site boundary to qualify for commissioning. This policy uses the observed failure to protect equipment. Other nearby quest zones, administrative resets, server chunk policies and terrain changes can still affect it.

No permanent block needs to be placed inside the site. The restoration record is evidence of an inspection. The quest is reusable and does not provide free electrical output. A project can be recorded by another operator after observing an active generator. This prototype does not grant exclusive ownership of the original site.
