using System;
using System.Collections.Generic;
using System.Linq;
using Handyman;

public static class ClimateEdgeCases {
    static void Check(bool ok, string message) {
        if (!ok) throw new Exception(message);
    }

    static bool Finite(double v) {
        return !Double.IsNaN(v) && !Double.IsInfinity(v);
    }

    static Room Box(int x, int y, int z, double outside, double heat, int gaps, int vents) {
        return new Room {
            Cells = x * y * z,
            Walls = 2 * (x * y + y * z + x * z),
            Gaps = gaps,
            Outside = outside,
            Heat = heat,
            Vents = vents
        };
    }

    static ClimateUnit Unit(string kind, bool ready) {
        return new ClimateUnit { Kind = kind, Ready = ready };
    }

    static int StepAll(int mode, double target, int now, Room[] rooms, ClimateUnit[] units, int seconds) {
        for (int t = 0; t < seconds; t++) {
            now = ClimateMath.Plan(mode, target, now, rooms, units);
            double output = 0;
            for (int i = 0; i < units.Length; i++) output += units[i].Output;
            double[] share = ClimateMath.Share(output, target, rooms);
            for (int i = 0; i < rooms.Length; i++) ClimateMath.Drift(rooms[i], share[i], 1);
        }
        return now;
    }

    // --- Zero vents ---

    static void ZeroVents_NoOutputAndNoActiveState() {
        Room room = Box(5, 3, 5, 20, 50, 0, 0);
        ClimateUnit unit = Unit(ClimateMath.Pump, true);
        int way = ClimateMath.Plan(0, 70, 0, new[] { room }, new[] { unit });
        Check(unit.Level == 0 && unit.Output == 0 && unit.Watts == ClimateMath.Idle,
            "zero-vent room must draw idle power and zero output");
        Check(way == 0,
            "Plan must return 0 (resting) when zero vents leave no deliverable need, got " + way);
    }

    static void ZeroVents_ShareNeverProducesNaN() {
        Room room = Box(5, 3, 5, 20, 50, 0, 0);
        double[] heatShare = ClimateMath.Share(50, 70, new[] { room });
        double[] coolShare = ClimateMath.Share(-50, 70, new[] { room });
        double[] idleShare = ClimateMath.Share(0, 70, new[] { room });
        Check(heatShare.Length == 1 && Finite(heatShare[0]) && heatShare[0] == 0, "heating share with zero vents");
        Check(coolShare.Length == 1 && Finite(coolShare[0]) && coolShare[0] == 0, "cooling share with zero vents");
        Check(idleShare.Length == 1 && Finite(idleShare[0]) && idleShare[0] == 0, "idle share with zero vents");
    }

    static void ZeroVents_MixedWithVentedRoom() {
        Room unvented = Box(5, 3, 5, 20, 50, 0, 0);
        Room vented = Box(5, 3, 5, 20, 65, 0, 1);
        double[] share = ClimateMath.Share(30, 70, new[] { unvented, vented });
        Check(share.Length == 2 && share[0] == 0 && Math.Abs(share[1] - 30) < 1e-6,
            "all air must go to the vented room, got " + share[0] + ", " + share[1]);
    }

    // --- Huge and tiny rooms ---

    // Whole minutes until the room is pleasant, or 999.
    static int Minutes(Room r, int furnaces) {
        var units = new ClimateUnit[furnaces];
        for (int i = 0; i < furnaces; i++) units[i] = Unit(ClimateMath.Furnace, true);
        int now = 0;
        for (int t = 0; t < 7200; t++) {
            now = ClimateMath.Plan(0, 70, now, new[] { r }, units);
            double sum = 0; foreach (var u in units) sum += u.Output;
            ClimateMath.Drift(r, ClimateMath.Share(sum, 70, new[] { r })[0], 1);
            if (ClimateMath.Pleasant(r.Heat)) return (t + 59) / 60;
        }
        return 999;
    }
    static void HugeRoom_AtLimitHoldsWithEnoughVents() {
        // One furnace carries the standard 4,000 cubic metres, even in hard frost.
        Room big = Box(40, 5, 20, 12, 22, 0, 2);
        Check(big.Cells == ClimateMath.Large, "standard size");
        int warm = Minutes(big, 1);
        Check(warm > 2 && warm <= 15, "4,000 cubic metres, one furnace, hard frost: " + warm + " min");
        Console.WriteLine("4,000 m3 at 12 F: pleasant after " + warm + " min with one furnace");
        // Past that the time follows the size, and more units win it back.
        int mild = Minutes(Box(40, 5, 20, 45, 45, 0, 6), 1), slow = Minutes(Box(80, 5, 20, 45, 45, 0, 6), 1), helped = Minutes(Box(80, 5, 20, 45, 45, 0, 6), 2);
        Console.WriteLine("At 45 F: 4,000 m3 " + mild + " min, 8,000 m3 " + slow + " min, with a second furnace " + helped + " min");
        Check(slow >= mild * 1.8 && helped <= mild * 1.3, "bigger is slower, units make up for it");
        double last = 0;
        for (int n = 1; n <= ClimateMath.RoomLimit; n += 7) { double m = ClimateMath.Mass(Box(n, 1, 1, 0, 0, 0, 1)); Check(m >= last - 1e-9, "more room never gets easier"); last = m; }
        Room hall = Box(25, 4, 15, 12, 22, 0, 2);
        int needed = ClimateMath.VentsNeeded(hall.Walls, hall.Gaps, hall.Outside, 70, hall.Cells);
        Check(needed == 1, "expected 1 vent for 1500-cell hall in hard frost, got " + needed);
        ClimateUnit[] units = new[] { Unit(ClimateMath.Furnace, true), Unit(ClimateMath.Furnace, true) };
        StepAll(0, 70, 0, new[] { hall }, units, 3600);
        Check(Finite(hall.Heat) && Math.Abs(hall.Heat - 70) < 2.5,
            "1500-cell hall with 2 vents and 2 furnaces should hold 70 F, got " + hall.Heat);
    }

    static void HugeRoom_SingleVentCapped() {
        Room hall = Box(80, 5, 20, 12, 22, 0, 1);
        ClimateUnit[] units = new[] { Unit(ClimateMath.Furnace, true), Unit(ClimateMath.Furnace, true) };
        int now = 0;
        for (int t = 0; t < 2400; t++) {
            now = ClimateMath.Plan(0, 70, now, new[] { hall }, units);
            Check(units[0].Output <= ClimateMath.PerVent + 1e-6,
                "single vent must cap unit output at PerVent, got " + units[0].Output);
            Check(units[1].Output == 0,
                "second furnace must stay idle when one furnace covers the single vent cap");
            double[] share = ClimateMath.Share(units[0].Output + units[1].Output, 70, new[] { hall });
            ClimateMath.Drift(hall, share[0], 1);
        }
        Check(Finite(hall.Heat) && hall.Heat < 55,
            "8000-cell hall with 1 vent should not reach 70 F in hard frost, got " + hall.Heat);
    }

    static void TinyRoom_AutoModeDoesNotFightItself() {
        Room closet = Box(1, 1, 1, 70, 68, 0, 1);
        ClimateUnit[] units = new[] { Unit(ClimateMath.Pump, true) };
        int now = 0;
        int lastActive = 0;
        int flips = 0;
        for (int t = 0; t < 600; t++) {
            now = ClimateMath.Plan(0, 70, now, new[] { closet }, units);
            if (now != 0 && lastActive != 0 && now != lastActive) flips++;
            if (now != 0) lastActive = now;
            double[] share = ClimateMath.Share(units[0].Output, 70, new[] { closet });
            ClimateMath.Drift(closet, share[0], 1);
            Check(Finite(closet.Heat), "tiny room heat must remain finite");
        }
        Check(flips == 0,
            "auto mode in a tiny room must not flip between heating and cooling, flipped " + flips + " times");
    }

    static void TinyRoom_HeatingOnlyStaysBounded() {
        Room closet = Box(1, 2, 1, 20, 40, 0, 1);
        ClimateUnit[] units = new[] { Unit(ClimateMath.Pump, true) };
        int now = StepAll(1, 70, 0, new[] { closet }, units, 300);
        for (int t = 0; t < 300; t++) {
            now = ClimateMath.Plan(1, 70, now, new[] { closet }, units);
            double[] share = ClimateMath.Share(units[0].Output, 70, new[] { closet });
            ClimateMath.Drift(closet, share[0], 1);
            Check(Finite(closet.Heat) && closet.Heat >= 67 && closet.Heat <= 73,
                "tiny heated room should stay bounded near 70 F, got " + closet.Heat);
        }
    }

    static void ZeroCellRoom_DriftIsNoOp() {
        Room empty = new Room { Cells = 0, Walls = 10, Gaps = 1, Outside = 20, Heat = 65, Vents = 1 };
        ClimateMath.Drift(empty, 50, 100);
        Check(Finite(empty.Heat) && empty.Heat == 65,
            "zero-cell room drift must be a no-op, got " + empty.Heat);
    }

    // --- Several rooms sharing units ---

    static void MultiRoom_SharedUnitsLoadBalance() {
        Room[] rooms = new[] {
            Box(6, 3, 6, 12, 25, 0, 1),
            Box(6, 3, 6, 12, 45, 0, 1),
            Box(6, 3, 6, 12, 60, 0, 1),
            Box(6, 3, 6, 12, 68, 0, 1)
        };
        ClimateUnit[] units = new[] { Unit(ClimateMath.Pump, true), Unit(ClimateMath.Furnace, true) };
        int way = ClimateMath.Plan(0, 70, 0, rooms, units);
        Check(way == 1, "cold multi-room house must heat");
        Check(units[1].Level == 1.0 && units[0].Level > 0,
            "furnace should run at full load first and heat pump should help when demand exceeds one furnace");
        double total = units[0].Output + units[1].Output;
        double[] share = ClimateMath.Share(total, 70, rooms);
        Check(share[0] > share[1] && share[1] > share[2] && share[2] > share[3] && share[3] > 0,
            "colder rooms must receive strictly larger shares");
        Check(Math.Abs(share.Sum() - total) < 1e-6, "shared air must equal total output");

        StepAll(0, 70, way, rooms, units, 2400);
        for (int i = 0; i < rooms.Length; i++) {
            Check(Finite(rooms[i].Heat) && Math.Abs(rooms[i].Heat - 70) < 2.5,
                "room " + i + " should settle near 70 F, got " + rooms[i].Heat);
        }
    }

    static void MultiRoom_LeakyRoomDoesNotOverheatSealedRoom() {
        Room sealedRoom = Box(5, 3, 5, 20, 70, 0, 1);
        Room leakyRoom = Box(5, 3, 5, 20, 40, 8, 1);
        Room[] rooms = new[] { sealedRoom, leakyRoom };
        ClimateUnit[] units = new[] { Unit(ClimateMath.Furnace, true) };
        int now = 0;
        for (int t = 0; t < 1800; t++) {
            now = ClimateMath.Plan(0, 70, now, rooms, units);
            double[] share = ClimateMath.Share(units[0].Output, 70, rooms);
            ClimateMath.Drift(sealedRoom, share[0], 1);
            ClimateMath.Drift(leakyRoom, share[1], 1);
            Check(sealedRoom.Heat >= 67 && sealedRoom.Heat <= 73,
                "sealed room must not overheat while leaky room calls for heat, got " + sealedRoom.Heat);
        }
        Check(leakyRoom.Heat < 50, "heavily leaking room should remain cold, got " + leakyRoom.Heat);
    }

    static void MultiRoom_DifferentOutsideTemperatures() {
        Room[] mildAvg = new[] { Box(5, 3, 5, 20, 66, 0, 1), Box(5, 3, 5, 36, 66, 0, 1) }; // avg 28 >= 25
        ClimateUnit[] duo1 = new[] { Unit(ClimateMath.Pump, true), Unit(ClimateMath.Furnace, true) };
        ClimateMath.Plan(0, 70, 0, mildAvg, duo1);
        Check(duo1[0].Level > 0 && duo1[1].Level == 0,
            "heat pump should lead when average outside temperature is >= 25 F");

        Room[] coldAvg = new[] { Box(5, 3, 5, 18, 66, 0, 1), Box(5, 3, 5, 28, 66, 0, 1) }; // avg 23 < 25
        ClimateUnit[] duo2 = new[] { Unit(ClimateMath.Pump, true), Unit(ClimateMath.Furnace, true) };
        ClimateMath.Plan(0, 70, 0, coldAvg, duo2);
        Check(duo2[1].Level > 0 && duo2[0].Level == 0,
            "furnace should lead when average outside temperature is < 25 F");
    }

    // --- Units that stop being ready midway ---

    static void Units_StopReadyMidway_BackupTakesOver() {
        Room room = Box(6, 3, 6, 35, 55, 0, 1);
        ClimateUnit pump = Unit(ClimateMath.Pump, true);
        ClimateUnit furnace = Unit(ClimateMath.Furnace, true);
        ClimateUnit[] units = new[] { pump, furnace };
        Room[] rooms = new[] { room };

        int now = ClimateMath.Plan(0, 70, 0, rooms, units);
        Check(now == 1 && pump.Level > 0 && furnace.Level == 0, "heat pump should start alone at 35 F");
        now = StepAll(0, 70, now, rooms, units, 10);

        pump.Ready = false;
        now = ClimateMath.Plan(0, 70, now, rooms, units);
        Check(now == 1 && pump.Level == 0 && pump.Output == 0 && pump.Watts == ClimateMath.Idle,
            "unready heat pump must immediately drop to idle");
        Check(furnace.Level > 0 && furnace.Output > 0,
            "furnace must immediately take over when heat pump stops being ready");

        now = StepAll(0, 70, now, rooms, units, 1200);
        Check(Math.Abs(room.Heat - 70) < 2.5,
            "backup furnace should bring room to target, got " + room.Heat);

        pump.Ready = true;
        furnace.Ready = false;
        now = StepAll(0, 70, now, rooms, units, 600);
        Check(furnace.Level == 0 && furnace.Output == 0 && furnace.Watts == ClimateMath.Idle,
            "unready furnace must stay idle");
        Check(Math.Abs(room.Heat - 70) < 2.5,
            "restored heat pump should keep room at target, got " + room.Heat);
    }

    static void Units_AllStopReadyMidway_StopsCleanlyAndRecovers() {
        Room room = Box(5, 3, 5, 25, 55, 0, 1);
        ClimateUnit pump = Unit(ClimateMath.Pump, true);
        Room[] rooms = new[] { room };
        ClimateUnit[] units = new[] { pump };

        int now = StepAll(0, 70, 0, rooms, units, 10);
        double warmed = room.Heat;
        Check(now == 1 && warmed > 55, "unit should be warming room before outage");

        pump.Ready = false;
        now = ClimateMath.Plan(0, 70, now, rooms, units);
        Check(now == 0 && pump.Level == 0 && pump.Output == 0 && pump.Watts == ClimateMath.Idle,
            "losing the last ready unit must return 0 and zero output");

        now = StepAll(0, 70, now, rooms, units, 300);
        Check(now == 0 && room.Heat < warmed, "room should drift colder while unit is unready");

        pump.Ready = true;
        StepAll(0, 70, now, rooms, units, 1200);
        Check(Math.Abs(room.Heat - 70) < 2.5,
            "room should recover to 70 F after unit becomes ready again, got " + room.Heat);
    }

    static void Units_EmptyRoomsOrUnits_ReturnsIdle() {
        ClimateUnit pump = Unit(ClimateMath.Pump, true);
        int noRooms = ClimateMath.Plan(0, 70, 1, new Room[0], new[] { pump });
        Check(noRooms == 0 && pump.Level == 0 && pump.Output == 0 && pump.Watts == ClimateMath.Idle,
            "empty room list must return 0 and leave units idle");

        Room cold = Box(5, 3, 5, 20, 50, 0, 1);
        Room hot = Box(5, 3, 5, 110, 95, 0, 1);
        Check(ClimateMath.Plan(0, 70, 1, new[] { cold }, new ClimateUnit[0]) == 0,
            "empty unit list must stop heating");
        Check(ClimateMath.Plan(0, 70, -1, new[] { hot }, new ClimateUnit[0]) == 0,
            "empty unit list must stop cooling");
        Check(ClimateMath.Share(50, 70, new Room[0]).Length == 0,
            "share over empty room list must be empty");
    }

    // --- Target limits ---

    static void TargetLimits_ColdestInDesertAndHottestInSnow() {
        Room desert = Box(5, 3, 5, 110, 95, 0, 1);
        ClimateUnit ac = Unit(ClimateMath.Aircon, true);
        int now = 0;
        int maxAcWatts = 0;
        for (int t = 0; t < 2400; t++) {
            now = ClimateMath.Plan(0, ClimateMath.Coldest, now, new[] { desert }, new[] { ac });
            if (ac.Watts > maxAcWatts) maxAcWatts = ac.Watts;
            double[] share = ClimateMath.Share(ac.Output, ClimateMath.Coldest, new[] { desert });
            ClimateMath.Drift(desert, share[0], 1);
        }
        Check(Math.Abs(desert.Heat - ClimateMath.Coldest) < 2.5,
            "AC should hold Coldest target (50 F) in desert, got " + desert.Heat);
        Check(maxAcWatts >= ClimateMath.Idle && maxAcWatts <= 1005,
            "AC watts at 110 F should stay within expected peak, got " + maxAcWatts);

        Room snow = Box(5, 3, 5, 12, 30, 0, 1);
        ClimateUnit hp = Unit(ClimateMath.Pump, true);
        StepAll(0, ClimateMath.Hottest, 0, new[] { snow }, new[] { hp }, 2400);
        Check(Math.Abs(snow.Heat - ClimateMath.Hottest) < 2.5,
            "Heat pump should hold Hottest target (90 F) in hard frost, got " + snow.Heat);
    }

    static void TargetLimits_DeadbandAndPleasantBoundaries() {
        ClimateUnit[] hp = new[] { Unit(ClimateMath.Pump, true) };
        Check(ClimateMath.Plan(0, 70, 0, new[] { Box(5, 3, 5, 30, 68.1, 0, 1) }, hp) == 0,
            "1.9 F below target should not start heating");
        Check(ClimateMath.Plan(0, 70, 0, new[] { Box(5, 3, 5, 30, 68.0, 0, 1) }, hp) == 1,
            "2.0 F below target must start heating");
        Check(ClimateMath.Plan(0, 70, 0, new[] { Box(5, 3, 5, 100, 71.9, 0, 1) }, hp) == 0,
            "1.9 F above target should not start cooling");
        Check(ClimateMath.Plan(0, 70, 0, new[] { Box(5, 3, 5, 100, 72.0, 0, 1) }, hp) == -1,
            "2.0 F above target must start cooling");

        Check(ClimateMath.Plan(0, 70, 1, new[] { Box(5, 3, 5, 30, 70.59, 0, 1) }, hp) == 1,
            "heating should continue until 0.6 F past target");
        Check(ClimateMath.Plan(0, 70, 1, new[] { Box(5, 3, 5, 30, 70.61, 0, 1) }, hp) == 0,
            "heating must stop once more than 0.6 F past target");
        Check(ClimateMath.Plan(0, 70, -1, new[] { Box(5, 3, 5, 100, 69.41, 0, 1) }, hp) == -1,
            "cooling should continue until 0.6 F past target");
        Check(ClimateMath.Plan(0, 70, -1, new[] { Box(5, 3, 5, 100, 69.39, 0, 1) }, hp) == 0,
            "cooling must stop once more than 0.6 F past target");

        Check(ClimateMath.Pleasant(64) && ClimateMath.Pleasant(76), "64 and 76 F must be pleasant");
        Check(!ClimateMath.Pleasant(63.99) && !ClimateMath.Pleasant(76.01), "outside 64..76 F must not be pleasant");
    }

    // --- Very long time steps ---

    static void LongTimeStep_MatchesEquilibrium() {
        Room r = Box(6, 3, 6, 15, 70, 0, 1);
        double leak = ClimateMath.Leak(r);

        ClimateMath.Drift(r, 0, 1e6);
        Check(Finite(r.Heat) && Math.Abs(r.Heat - 15.0) < 1e-6,
            "million-second unpowered drift should settle at outside temperature, got " + r.Heat);

        ClimateMath.Drift(r, 20, 1e9);
        double warmEq = 15.0 + 20.0 / leak;
        Check(Finite(r.Heat) && Math.Abs(r.Heat - warmEq) < 1e-6,
            "billion-second heating drift should match equilibrium, got " + r.Heat);

        ClimateMath.Drift(r, -15, 1e12);
        double coolEq = 15.0 - 15.0 / leak;
        Check(Finite(r.Heat) && Math.Abs(r.Heat - coolEq) < 1e-6,
            "trillion-second cooling drift should match equilibrium without NaN, got " + r.Heat);
    }

    static void LongTimeStep_ZeroLeakAndZeroSeconds() {
        Room sealedZeroWalls = new Room { Cells = 50, Walls = 0, Gaps = 0, Outside = 20, Heat = 70, Vents = 1 };
        ClimateMath.Drift(sealedZeroWalls, 0, 1e9);
        Check(Finite(sealedZeroWalls.Heat) && sealedZeroWalls.Heat == 70,
            "zero-leak room with zero gain must keep heat over long step");
        ClimateMath.Drift(sealedZeroWalls, 10, 1000);
        Check(Finite(sealedZeroWalls.Heat) && Math.Abs(sealedZeroWalls.Heat - 270) < 1e-6,
            "zero-leak room linear heating mismatch, got " + sealedZeroWalls.Heat);

        Room normal = Box(5, 3, 5, 20, 65, 0, 1);
        ClimateMath.Drift(normal, 50, 0);
        Check(normal.Heat == 65, "zero-second drift must leave heat unchanged");
    }

    // --- Values staying finite ---

    static void ValuesStayFinite_ExtremeInputsAndShelter() {
        double savedShelter = ClimateMath.Shelter;
        try {
            double[] shelters = new[] { 0.0, 10.0, ClimateMath.StockShelter };
            double[] temps = new[] { -100.0, 0.0, 12.0, 40.0, 65.0, 70.0, 85.0, 110.0, 200.0 };
            for (int s = 0; s < shelters.Length; s++) {
                ClimateMath.Shelter = shelters[s];
                for (int i = 0; i < temps.Length; i++) {
                    double sh = ClimateMath.Sheltered(temps[i]);
                    Check(Finite(sh), "Sheltered must be finite");
                }
            }

            string[] kinds = new[] { ClimateMath.Aircon, ClimateMath.Pump, ClimateMath.Furnace, ClimateMath.Thermostat, ClimateMath.Vent };
            for (int k = 0; k < kinds.Length; k++) {
                Check(Finite(ClimateMath.Cooling(kinds[k])) && ClimateMath.Cooling(kinds[k]) >= 0,
                    "Cooling must be finite and non-negative");
                for (int i = 0; i < temps.Length; i++) {
                    double h = ClimateMath.Heating(kinds[k], temps[i]);
                    Check(Finite(h) && h >= 0, "Heating must be finite and non-negative");
                }
            }
            Check(ClimateMath.Heating(ClimateMath.Pump, -100) == 37.5, "heat pump heating floor is 50%");
            Check(ClimateMath.Heating(ClimateMath.Pump, 200) == 75.0, "heat pump heating cap is 100%");
            Check(ClimateMath.VentsNeeded(0, 0, 70, 70) == 1, "VentsNeeded floor is 1");
            Check(ClimateMath.VentsNeeded(10000, 100, -100, 200) >= 1, "VentsNeeded stays positive on large inputs");

            Room[] extremeRooms = new[] {
                new Room { Cells = 1, Walls = 0, Gaps = 0, Outside = -100, Heat = -100, Vents = 1 },
                new Room { Cells = 100000, Walls = 50000, Gaps = 500, Outside = 200, Heat = 200, Vents = 50 },
                new Room { Cells = 10, Walls = 30, Gaps = 0, Outside = 70, Heat = 70, Vents = 0 }
            };
            ClimateUnit[] extremeUnits = new[] {
                Unit(ClimateMath.Aircon, true),
                Unit(ClimateMath.Pump, true),
                Unit(ClimateMath.Furnace, true)
            };
            for (int mode = 0; mode <= 3; mode++) {
                int now = ClimateMath.Plan(mode, 70, 0, extremeRooms, extremeUnits);
                Check(now >= -1 && now <= 1, "Plan return value out of range");
                double sumOut = 0;
                for (int u = 0; u < extremeUnits.Length; u++) {
                    Check(Finite(extremeUnits[u].Level) && extremeUnits[u].Level >= 0 && extremeUnits[u].Level <= 1,
                        "unit level must stay finite in [0,1]");
                    Check(Finite(extremeUnits[u].Output), "unit output must stay finite");
                    Check(extremeUnits[u].Watts >= ClimateMath.Idle, "unit watts must be >= Idle");
                    sumOut += extremeUnits[u].Output;
                }
                double[] share = ClimateMath.Share(sumOut, 70, extremeRooms);
                for (int r = 0; r < extremeRooms.Length; r++) {
                    Check(Finite(share[r]), "share must stay finite");
                    ClimateMath.Drift(extremeRooms[r], share[r], 3600);
                    Check(Finite(extremeRooms[r].Heat), "room heat must stay finite after drift");
                }
            }
        } finally {
            ClimateMath.Shelter = savedShelter;
        }
    }

    public static void Run() {
        KeyValuePair<string, Action>[] cases = new[] {
            new KeyValuePair<string, Action>("ZeroVents_NoOutputAndNoActiveState", ZeroVents_NoOutputAndNoActiveState),
            new KeyValuePair<string, Action>("ZeroVents_ShareNeverProducesNaN", ZeroVents_ShareNeverProducesNaN),
            new KeyValuePair<string, Action>("ZeroVents_MixedWithVentedRoom", ZeroVents_MixedWithVentedRoom),
            new KeyValuePair<string, Action>("HugeRoom_AtLimitHoldsWithEnoughVents", HugeRoom_AtLimitHoldsWithEnoughVents),
            new KeyValuePair<string, Action>("HugeRoom_SingleVentCapped", HugeRoom_SingleVentCapped),
            new KeyValuePair<string, Action>("TinyRoom_AutoModeDoesNotFightItself", TinyRoom_AutoModeDoesNotFightItself),
            new KeyValuePair<string, Action>("TinyRoom_HeatingOnlyStaysBounded", TinyRoom_HeatingOnlyStaysBounded),
            new KeyValuePair<string, Action>("ZeroCellRoom_DriftIsNoOp", ZeroCellRoom_DriftIsNoOp),
            new KeyValuePair<string, Action>("MultiRoom_SharedUnitsLoadBalance", MultiRoom_SharedUnitsLoadBalance),
            new KeyValuePair<string, Action>("MultiRoom_LeakyRoomDoesNotOverheatSealedRoom", MultiRoom_LeakyRoomDoesNotOverheatSealedRoom),
            new KeyValuePair<string, Action>("MultiRoom_DifferentOutsideTemperatures", MultiRoom_DifferentOutsideTemperatures),
            new KeyValuePair<string, Action>("Units_StopReadyMidway_BackupTakesOver", Units_StopReadyMidway_BackupTakesOver),
            new KeyValuePair<string, Action>("Units_AllStopReadyMidway_StopsCleanlyAndRecovers", Units_AllStopReadyMidway_StopsCleanlyAndRecovers),
            new KeyValuePair<string, Action>("Units_EmptyRoomsOrUnits_ReturnsIdle", Units_EmptyRoomsOrUnits_ReturnsIdle),
            new KeyValuePair<string, Action>("TargetLimits_ColdestInDesertAndHottestInSnow", TargetLimits_ColdestInDesertAndHottestInSnow),
            new KeyValuePair<string, Action>("TargetLimits_DeadbandAndPleasantBoundaries", TargetLimits_DeadbandAndPleasantBoundaries),
            new KeyValuePair<string, Action>("LongTimeStep_MatchesEquilibrium", LongTimeStep_MatchesEquilibrium),
            new KeyValuePair<string, Action>("LongTimeStep_ZeroLeakAndZeroSeconds", LongTimeStep_ZeroLeakAndZeroSeconds),
            new KeyValuePair<string, Action>("ValuesStayFinite_ExtremeInputsAndShelter", ValuesStayFinite_ExtremeInputsAndShelter)
        };

        List<string> failures = new List<string>();
        for (int i = 0; i < cases.Length; i++) {
            try {
                cases[i].Value();
            } catch (Exception e) {
                failures.Add(cases[i].Key + ": " + e.Message);
            }
        }
        if (failures.Count > 0) {
            throw new Exception("ClimateEdgeCases failed (" + failures.Count + " of " + cases.Length + "):\n"
                + String.Join("\n", failures.ToArray()));
        }
    }
}
