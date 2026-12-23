# HM-07 service meter

![HM-07 Sculta preview](HM07.png)

This is the original model source for the future client pack. The current server prototype uses a stock block visual. The needle and amber indicator are static in this preview.

Use the native [Sculta 0.4.7 CLI](https://github.com/wrong-nebula/sculta/releases/tag/v0.4.7) and PowerShell 7. From the repository root, run `.\art\build.ps1 -Sculta C:\tools\sculta.exe`. The default path is `run\sculta\sculta.exe`. This builds the GLB and PNG directly from the Sculta scene, reimports the mesh, and verifies geometry, size and terminal locations.

The case uses faded olive-gray paint, dark steel, dull fittings, an aged ivory dial and a red overload band. The scale matches a single prototype 3 kW bank. A larger plant can exceed that rating. The needle should stop at the limit if used on a higher-capacity line.

## Placement reference

Source coordinates in millimetres, Z up. The flat wall mount is at Y = 0. The dial faces negative Y. GLB dimensions in metres are 0.320 wide, 0.179 deep and 0.499 high. The inlet and outlet terminate at (−82, −72, −275) and (82, −72, −275). The pointer rotates about the Y axis through (0, −168, 48). Its displayed angle is 26 degrees from upright.

Before shipping, verify orientation in Unity, add attachment transforms and a simple collider, and compare the display at interaction distance and across a street. The model uses separate geometry for the lettering, trim and paint wear. Bake small details or simplify them for distance if needed. The inspection checks each mesh for defects. It permits overlapping assembled parts.
