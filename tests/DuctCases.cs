using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Handyman;

public static class DuctCases {
    static int checks;

    static void Check(bool ok, string message) {
        checks++;
        if (!ok) throw new Exception(message);
    }

    static bool Refused(Action action) {
        try {
            action();
            return false;
        } catch (InvalidOperationException) {
            return true;
        }
    }

    static Cell At(int x, int y, int z) {
        return new Cell(x, y, z);
    }

    // Number of single-cell moves between two cells, without the diagonal.
    static int Apart(Cell a, Cell b) {
        return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z);
    }

    static string Text(List<Cell> cells) {
        return "[" + String.Join(" ", cells.Select(c => "(" + c.ToString() + ")").ToArray()) + "]";
    }

    static bool Same(List<Cell> a, List<Cell> b) {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (!a[i].Equals(b[i])) return false;
        return true;
    }

    // Corners are the two ends plus one per bend.
    static int Bends(List<Cell> path) {
        return DuctRoute.Corners(path).Count - 2;
    }

    static Func<Cell, double> Open() {
        return c => 1.0;
    }

    static void CheckWalk(List<Cell> path, Cell from, Cell to, string what) {
        Check(path != null, what + ": no route from (" + from + ") to (" + to + ")");
        Check(path.Count > 0 && path[0].Equals(from), what + ": route must start at (" + from + "), got " + Text(path));
        Check(path[path.Count - 1].Equals(to), what + ": route must end at (" + to + "), got " + Text(path));
        for (int i = 1; i < path.Count; i++)
            Check(Apart(path[i - 1], path[i]) == 1, what + ": step " + i + " must move exactly one cell, got " + Text(path));
    }

    // Straight runs between corners, written out cell by cell.
    static List<Cell> Expand(List<Cell> corners) {
        var cells = new List<Cell> { corners[0] };
        for (int i = 1; i < corners.Count; i++) {
            Cell at = corners[i - 1];
            Cell goal = corners[i];
            while (!at.Equals(goal)) {
                at = new Cell(at.X + Math.Sign(goal.X - at.X), at.Y + Math.Sign(goal.Y - at.Y), at.Z + Math.Sign(goal.Z - at.Z));
                cells.Add(at);
            }
        }
        return cells;
    }

    // --- DuctRoute.Find ---

    static void Find_StartsAtFromEndsAtToAndStepsOneCell() {
        Cell[][] pairs = {
            new[] { At(0, 0, 0), At(4, 3, -2) },
            new[] { At(-5, 2, 7), At(1, -3, 0) },
            new[] { At(3, 3, 3), At(3, 3, 9) }
        };
        for (int i = 0; i < pairs.Length; i++) {
            List<Cell> path = DuctRoute.Find(pairs[i][0], pairs[i][1], -1, Open());
            CheckWalk(path, pairs[i][0], pairs[i][1], "pair " + i);
        }
    }

    static void Find_OpenSpaceIsShortestWithFewestBends() {
        // Bends a shortest route needs: one fewer than the number of axes that change.
        Cell[] starts = { At(0, 0, 0), At(0, 0, 0), At(1, 1, 1), At(-2, 5, 0) };
        Cell[] goals = { At(4, 3, -2), At(3, 3, 0), At(1, 6, 1), At(3, 5, -4) };
        int[] bends = { 2, 1, 0, 1 };
        for (int i = 0; i < starts.Length; i++) {
            List<Cell> path = DuctRoute.Find(starts[i], goals[i], -1, Open());
            CheckWalk(path, starts[i], goals[i], "open pair " + i);
            int length = Apart(starts[i], goals[i]) + 1;
            Check(path.Count == length, "open route from (" + starts[i] + ") to (" + goals[i] + ") must use " + length + " cells, got " + path.Count);
            Check(Bends(path) == bends[i], "open route from (" + starts[i] + ") to (" + goals[i] + ") must bend " + bends[i] + " times, got " + Bends(path) + " in " + Text(path));
        }
    }

    static void Find_BlockedCellsAreNeverUsedExceptTheGoal() {
        Cell from = At(-3, 1, 0);
        Cell to = At(6, -2, 4);
        // A scatter of blocked cells (about one in four, hashed so they cannot wall off the space), and the goal itself is blocked too.
        Func<Cell, double> price = c => ((((c.X * 73856093) ^ (c.Y * 19349663) ^ (c.Z * 83492791)) & 3) == 0 || c.Equals(to)) ? -1.0 : 1.0;
        Check(price(to) < 0, "setup: goal must be blocked for this test");
        List<Cell> path = DuctRoute.Find(from, to, -1, price);
        CheckWalk(path, from, to, "blocked lattice");
        for (int i = 0; i < path.Count - 1; i++)
            Check(price(path[i]) >= 0, "route used a blocked cell (" + path[i] + ") at step " + i + ": " + Text(path));
    }

    static void Find_WallIsRoutedThroughItsOpening() {
        Cell from = At(0, 0, 0);
        Cell to = At(10, 0, 0);
        Cell gap = At(5, 2, 0);
        // Every cell of the plane x = 5 is blocked except one.
        Func<Cell, double> price = c => (c.X == 5 && !c.Equals(gap)) ? -1.0 : 1.0;
        List<Cell> path = DuctRoute.Find(from, to, -1, price);
        CheckWalk(path, from, to, "walled");
        Check(path.Contains(gap), "route must pass through the opening (" + gap + "), got " + Text(path));
        for (int i = 0; i < path.Count - 1; i++)
            Check(price(path[i]) >= 0, "route used a wall cell (" + path[i] + ")");
    }

    static void Find_EnclosedGoalHasNoRoute() {
        Cell to = At(5, 5, 5);
        // All six neighbours of the goal are blocked.
        Func<Cell, double> price = c => Apart(c, to) == 1 ? -1.0 : 1.0;
        Check(DuctRoute.Find(At(0, 0, 0), to, -1, price) == null, "a fully enclosed goal must return null");
    }

    static void Find_FirstArgumentForcesTheFirstWay() {
        Cell from = At(0, 0, 0);
        Cell to = At(3, 0, 0);
        for (int w = 0; w < 6; w++) {
            List<Cell> path = DuctRoute.Find(from, to, w, Open());
            CheckWalk(path, from, to, "forced way " + w);
            Check(path[1].Equals(from.Step(w)), "first way " + w + " must lead to (" + from.Step(w) + "), got " + Text(path));
        }
        List<Cell> up = DuctRoute.Find(from, to, 0, Open());
        Check(up[1].Equals(At(0, 1, 0)), "way 0 must be up (+Y), got " + Text(up));
    }

    // A two-storey house, 10 by 8 inside, with one-block walls, a floor between the storeys and a stairwell through it.
    static double House(Cell c, bool stairwell) {
        bool inX = c.X >= 0 && c.X <= 11, inZ = c.Z >= 0 && c.Z <= 9, inY = c.Y >= 0 && c.Y <= 8;
        if (!inX || !inZ || !inY) return c.Y < 0 ? DuctRoute.Soil : DuctRoute.Open(true, false, false, c.Y == 0);
        bool well = stairwell && c.Y == 4 && c.X >= 4 && c.X <= 6 && c.Z >= 2 && c.Z <= 7;
        if ((c.X == 0 || c.X == 11 || c.Z == 0 || c.Z == 9 || c.Y == 0 || c.Y == 4 || c.Y == 8) && !well) return DuctRoute.Hidden;
        bool ceiling = (c.Y == 3 || c.Y == 7) && !(stairwell && c.Y == 3 && c.X >= 4 && c.X <= 6 && c.Z >= 2 && c.Z <= 7);
        return DuctRoute.Open(false, ceiling, c.X == 1 || c.X == 10 || c.Z == 1 || c.Z == 8, c.Y == 1 || c.Y == 5);
    }

    static void Find_StaysInWallsAroundAStairwell() {
        foreach (bool well in new[] { false, true })
            foreach (int floor in new[] { 2, 6 }) {
                // From a unit outside one end to a vent in the far wall.
                Cell from = At(-2, 0, 4), to = At(11, floor, 5);
                List<Cell> path = DuctRoute.Find(from, to, -1, c => House(c, well));
                CheckWalk(path, from, to, "house");
                foreach (Cell c in path)
                    Check(c.X <= 0 || House(c, well) == DuctRoute.Hidden || c.Equals(to), "a duct shows in the room at (" + c + "): " + Text(path));
            }
    }

    static void Find_CrossesARoomOnlyWhenTheWallsAreTooFar() {
        // Two walls joined by one far away: straight across costs 4.5 a metre, and the way round is all hidden.
        Func<int, Func<Cell, double>> gap = around => c => c.Y != 0 ? -1 : c.X == 0 || c.X == 6 || c.Z == around ? DuctRoute.Hidden : c.X > 0 && c.X < 6 && c.Z < around ? DuctRoute.Open(false, true, false, false) : -1;
        List<Cell> near = DuctRoute.Find(At(0, 0, 0), At(6, 0, 0), -1, gap(4));
        Check(near.Any(c => c.Z == 4), "a short detour is taken: " + Text(near));
        List<Cell> far = DuctRoute.Find(At(0, 0, 0), At(6, 0, 0), -1, gap(30));
        Check(far.Count == 7, "a long detour is not: " + Text(far));
    }

    static void Open_CeilingCornerIsTheBestPlaceInView() {
        double corner = DuctRoute.Open(false, true, true, false), middle = DuctRoute.Open(false, true, false, false), wall = DuctRoute.Open(false, false, true, false), hanging = DuctRoute.Open(false, false, false, false);
        Check(DuctRoute.Hidden < corner && corner < middle && middle < wall && wall < hanging, "order of places");
        Check(DuctRoute.Partly > wall && DuctRoute.Soil > DuctRoute.Hidden, "a window is no place for a duct");
    }

    static void Find_SameCellGivesOneCell() {
        Cell here = At(2, -1, 4);
        List<Cell> path = DuctRoute.Find(here, here, 0, Open());
        Check(path != null && path.Count == 1 && path[0].Equals(here), "same from and to must give one cell, got " + (path == null ? "null" : Text(path)));
    }

    // --- Corners, Write, Read ---

    static void Corners_WriteAndReadRoundTripWithNegativeCoordinates() {
        var cells = new List<Cell> { At(-3, -4, 5), At(0, 0, -1), At(12, -7, 0), At(-100, 2, -30) };
        List<Cell> back = DuctRoute.Read(DuctRoute.Write(cells));
        Check(Same(back, cells), "write then read must give the same cells, wrote " + DuctRoute.Write(cells) + ", read " + Text(back));
        var single = new List<Cell> { At(0, 0, 0) };
        Check(Same(DuctRoute.Read(DuctRoute.Write(single)), single), "single cell must round trip");
    }

    static void Corners_ExpandedStraightRunsGiveBackTheOriginalPath() {
        var paths = new List<List<Cell>>();
        paths.Add(DuctRoute.Find(At(-2, 0, 1), At(3, 4, -1), -1, Open()));
        paths.Add(DuctRoute.Find(At(0, 0, 0), At(10, 0, 0), 0, Open()));
        paths.Add(DuctRoute.Find(At(1, 1, 1), At(1, 6, 1), -1, Open()));
        for (int i = 0; i < paths.Count; i++) {
            List<Cell> path = paths[i];
            CheckWalk(path, path[0], path[path.Count - 1], "corner source " + i);
            List<Cell> corners = DuctRoute.Corners(path);
            Check(corners[0].Equals(path[0]) && corners[corners.Count - 1].Equals(path[path.Count - 1]), "corners must keep both ends, path " + i);
            Check(corners.Count <= path.Count, "corners cannot outnumber cells, path " + i);
            List<Cell> back = DuctRoute.Read(DuctRoute.Write(corners));
            List<Cell> expanded = Expand(back);
            Check(Same(expanded, path), "expanding corners must give back path " + i + ", expected " + Text(path) + ", got " + Text(expanded));
        }
    }

    static void Read_MalformedTextGivesEmptyList() {
        string[] bad = { "1,2", "1,2,3;4,5", "1,2,three", "1,2,3;;4,5,6", "1,2,3,4", "1,2,3;4,5,6;4" };
        for (int i = 0; i < bad.Length; i++)
            Check(DuctRoute.Read(bad[i]).Count == 0, "malformed text \"" + bad[i] + "\" must give an empty list");
        Check(DuctRoute.Read(null).Count == 0 && DuctRoute.Read("").Count == 0, "empty text must give an empty list");
    }

    // --- ClimateMath.DuctLoss ---

    static void DuctLoss_ZeroAtZeroLengthRisesAndStaysBelowOne() {
        Check(ClimateMath.DuctLoss(0, 0) == 0, "no duct must lose nothing, got " + ClimateMath.DuctLoss(0, 0));
        double prevIn = 0, prevOut = 0;
        for (int n = 1; n <= 200; n++) {
            double lossIn = ClimateMath.DuctLoss(n, 0);
            double lossOut = ClimateMath.DuctLoss(0, n);
            Check(lossIn > prevIn, "loss must rise with indoor length at " + n + " m, got " + lossIn + " after " + prevIn);
            Check(lossOut > prevOut, "loss must rise with outdoor length at " + n + " m, got " + lossOut + " after " + prevOut);
            prevIn = lossIn;
            prevOut = lossOut;
        }
        int[] sizes = { 0, 1, 10, 100, 1000 };
        foreach (int a in sizes) foreach (int b in sizes) {
            double loss = ClimateMath.DuctLoss(a, b);
            Check(loss >= 0 && loss < 1, "loss must stay in [0,1) for " + a + " m inside and " + b + " m outdoors, got " + loss);
        }
    }

    static void DuctLoss_OutdoorsLosesMoreThanIndoors() {
        foreach (int n in new[] { 1, 5, 20, 100 }) {
            Check(ClimateMath.DuctLoss(0, n) > ClimateMath.DuctLoss(n, 0),
                "" + n + " m outdoors must lose more than " + n + " m indoors, got " + ClimateMath.DuctLoss(0, n) + " vs " + ClimateMath.DuctLoss(n, 0));
        }
    }

    // --- ClimateMath.Natural ---

    static void Natural_SwingsLessThanTheOutside() {
        double[] usuals = { 40, 55, 70 };
        double[] depths = { 0, 1, 3, 10, 40 };
        foreach (double usual in usuals) foreach (double depth in depths) {
            double cold = ClimateMath.Natural(-10, usual, depth);
            double warm = ClimateMath.Natural(100, usual, depth);
            Check(Math.Abs(warm - cold) < 110, "ground must swing less than the 110 F outside swing, usual " + usual + ", depth " + depth + ", got " + Math.Abs(warm - cold));
        }
    }

    static void Natural_DeeperIsMonotonicallyCloserToFiftyEight() {
        double[] outsides = { -20, 12, 45, 100 };
        foreach (double outside in outsides) {
            double previous = Math.Abs(ClimateMath.Natural(outside, 60, 0) - 58);
            for (int d = 1; d <= 60; d++) {
                double distance = Math.Abs(ClimateMath.Natural(outside, 60, d) - 58);
                Check(distance <= previous + 1e-12, "deeper ground must sit closer to 58 F, outside " + outside + ", depth " + d + ": " + distance + " after " + previous);
                previous = distance;
            }
        }
    }

    static void Natural_VeryDeepIsAboutFiftyEight() {
        double[] outsides = { -20, 12, 45, 100 };
        foreach (double outside in outsides) {
            double deep = ClimateMath.Natural(outside, 60, 500);
            Check(Math.Abs(deep - 58) < 1e-6, "ground 500 m down must be about 58 F, outside " + outside + ", got " + deep);
        }
    }

    // --- ClimateMath.Rest ---

    static void Rest_WithShellNaNEqualsOutside() {
        var room = new Room { Walls = 120, Gaps = 3, Outside = 21.5, Shell = Double.NaN };
        Check(ClimateMath.Rest(room) == 21.5, "with no shell reading a room must rest at outside, got " + ClimateMath.Rest(room));
        var closed = new Room { Walls = 0, Gaps = 0, Outside = 21.5, Shell = Double.NaN };
        Check(ClimateMath.Rest(closed) == 21.5, "with no shell and no leaks a room must rest at outside, got " + ClimateMath.Rest(closed));
    }

    static void Rest_WithNoGapsEqualsShell() {
        int[] walls = { 1, 120, 2000 };
        foreach (int w in walls) {
            var room = new Room { Walls = w, Gaps = 0, Outside = 21.5, Shell = 48.25 };
            Check(Math.Abs(ClimateMath.Rest(room) - 48.25) < 1e-9, "with no gaps a room must rest at its shell, walls " + w + ", got " + ClimateMath.Rest(room));
        }
    }

    static void Rest_MoreGapsMovesTowardOutside() {
        double previous = 48.25;
        int[] gaps = { 0, 1, 2, 5, 20, 200 };
        foreach (int g in gaps) {
            var room = new Room { Walls = 120, Gaps = g, Outside = 21.5, Shell = 48.25 };
            double rest = ClimateMath.Rest(room);
            Check(rest <= previous + 1e-12, "more gaps must move the rest toward outside, gaps " + g + ", got " + rest + " after " + previous);
            Check(rest > 21.5, "rest must stay above outside, gaps " + g + ", got " + rest);
            previous = rest;
        }
    }

    // --- UtilityBook links ---

    static void Pair(UtilityBook book, string who, ClimatePart a, ClimatePart c, int inside, int outdoors) {
        ClimatePart source, child;
        book.Match(who, a, c, out source, out child);
        book.Join(source, child, "", inside, outdoors);
    }

    static void MatchOnly(UtilityBook book, string who, ClimatePart a, ClimatePart c) {
        ClimatePart source, child;
        book.Match(who, a, c, out source, out child);
    }

    static void Links_UnitToThermostat() {
        var book = new UtilityBook();
        var thermostat = book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var unit = book.PlaceClimate(2, 0, 0, ClimateMath.Aircon, "me");
        Check(book.ThermostatFor(unit) == null, "an unlinked unit must have no thermostat");
        ClimatePart source, child;
        book.Match("me", unit, thermostat, out source, out child);
        Check(source == thermostat && child == unit, "unit then thermostat: thermostat must be the source");
        book.Match("me", thermostat, unit, out source, out child);
        Check(source == thermostat && child == unit, "thermostat then unit: thermostat must be the source");
        book.Join(source, child, "", 0, 0);
        Check(book.ThermostatFor(unit) == thermostat, "linked unit must follow to its thermostat");
    }

    static void Links_VentToUnitAndVentChainedToVent() {
        var book = new UtilityBook();
        var thermostat = book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var unit = book.PlaceClimate(2, 0, 0, ClimateMath.Aircon, "me");
        Pair(book, "me", unit, thermostat, 0, 0);
        var vent1 = book.PlaceClimate(4, 0, 0, ClimateMath.Vent, "me");
        ClimatePart source, child;
        book.Match("me", vent1, unit, out source, out child);
        Check(source == unit && child == vent1, "vent then unit: unit must be the source");
        Pair(book, "me", vent1, unit, 5, 2);
        Check(book.ThermostatFor(vent1) == thermostat, "vent must follow its unit to the thermostat");

        var vent2 = book.PlaceClimate(6, 0, 0, ClimateMath.Vent, "me");
        book.Match("me", vent2, vent1, out source, out child);
        Check(source == vent1 && child == vent2, "vent chained to vent: the fed vent must be the source");
        book.Match("me", vent1, vent2, out source, out child);
        Check(source == vent1 && child == vent2, "vent chained to vent, other order: the fed vent must be the source");
        Pair(book, "me", vent2, vent1, 3, 0);
        Check(book.ThermostatFor(vent2) == thermostat, "chained vent must reach the thermostat");
        Check(Math.Abs(book.LossTo(vent2) - ClimateMath.DuctLoss(8, 2)) < 1e-12,
            "loss to the far vent must add every duct on the way, expected " + ClimateMath.DuctLoss(8, 2) + ", got " + book.LossTo(vent2));
        Check(Math.Abs(book.LossTo(vent1) - ClimateMath.DuctLoss(5, 2)) < 1e-12,
            "loss to the near vent must count only its own duct, expected " + ClimateMath.DuctLoss(5, 2) + ", got " + book.LossTo(vent1));
    }

    static void Links_ThermostatThenVentPicksNearestLinkedUnit() {
        var book = new UtilityBook();
        var thermostat = book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var far = book.PlaceClimate(10, 0, 0, ClimateMath.Aircon, "me");
        var near = book.PlaceClimate(3, 0, 0, ClimateMath.Pump, "me");
        book.PlaceClimate(1, 0, 0, ClimateMath.Furnace, "me"); // Nearest of all, but not linked to anything.
        Pair(book, "me", far, thermostat, 0, 0);
        Pair(book, "me", near, thermostat, 0, 0);
        var vent = book.PlaceClimate(4, 0, 0, ClimateMath.Vent, "me");
        ClimatePart source, child;
        book.Match("me", thermostat, vent, out source, out child);
        Check(source == near && child == vent, "thermostat then vent must pick the nearest linked unit, got a different one");
        book.Match("me", vent, thermostat, out source, out child);
        Check(source == near && child == vent, "vent then thermostat must pick the nearest linked unit, got a different one");
    }

    static void Links_TwoThermostatsRefused() {
        var book = new UtilityBook();
        var one = book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var two = book.PlaceClimate(5, 0, 0, ClimateMath.Thermostat, "me");
        Check(Refused(() => MatchOnly(book, "me", one, two)), "two thermostats must be refused");
    }

    static void Links_TwoUnitsRefused() {
        var book = new UtilityBook();
        book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var first = book.PlaceClimate(2, 0, 0, ClimateMath.Aircon, "me");
        var second = book.PlaceClimate(4, 0, 0, ClimateMath.Pump, "me");
        Check(Refused(() => MatchOnly(book, "me", first, second)), "two units must be refused");
    }

    static void Links_OtherOwnerRefused() {
        var book = new UtilityBook();
        var thermostat = book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var theirs = book.PlaceClimate(2, 0, 0, ClimateMath.Aircon, "other");
        Check(Refused(() => MatchOnly(book, "me", theirs, thermostat)), "linking someone else's unit must be refused");
        var theirVent = book.PlaceClimate(3, 0, 0, ClimateMath.Vent, "other");
        Check(Refused(() => MatchOnly(book, "me", theirVent, thermostat)), "linking someone else's vent must be refused");
    }

    static void Links_ReachIsThirtyMetres() {
        var book = new UtilityBook();
        var thermostat = book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var edge = book.PlaceClimate(30, 0, 0, ClimateMath.Aircon, "me");
        Check(!Refused(() => MatchOnly(book, "me", edge, thermostat)), "30 m must still be within reach");
        var beyond = book.PlaceClimate(31, 0, 0, ClimateMath.Aircon, "me");
        Check(Refused(() => MatchOnly(book, "me", beyond, thermostat)), "31 m must be refused");
        var diagonal = book.PlaceClimate(18, 18, 18, ClimateMath.Vent, "me");
        Check(Refused(() => MatchOnly(book, "me", diagonal, thermostat)), "(18,18,18), about 31.2 m, must be refused");
    }

    static void Links_LoopRefused() {
        var book = new UtilityBook();
        var thermostat = book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var unit = book.PlaceClimate(2, 0, 0, ClimateMath.Aircon, "me");
        Pair(book, "me", unit, thermostat, 0, 0);
        var vent1 = book.PlaceClimate(4, 0, 0, ClimateMath.Vent, "me");
        Pair(book, "me", vent1, unit, 5, 2);
        var vent2 = book.PlaceClimate(6, 0, 0, ClimateMath.Vent, "me");
        Pair(book, "me", vent2, vent1, 3, 0);
        // vent1 is fed by vent2 through the chain, so feeding vent1 from vent2 closes a loop.
        Check(Refused(() => MatchOnly(book, "me", vent2, vent1)), "a duct that loops back into itself must be refused");
    }

    static void Links_RemovingUnitClearsLinksToIt() {
        var book = new UtilityBook();
        var thermostat = book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var unit = book.PlaceClimate(2, 0, 0, ClimateMath.Aircon, "me");
        Pair(book, "me", unit, thermostat, 0, 0);
        var vent = book.PlaceClimate(4, 0, 0, ClimateMath.Vent, "me");
        Pair(book, "me", vent, unit, 5, 2);
        Check(book.ThermostatFor(vent) == thermostat, "setup: vent must reach the thermostat before removal");
        Check(book.RemoveClimate(2, 0, 0), "removing the unit must report success");
        Check(book.ClimateAt(2, 0, 0) == null, "removed unit must be gone");
        Check(vent.Link == null && vent.Path == null && vent.Inside == 0 && vent.Outdoors == 0,
            "vent must lose its link and duct when its unit is removed");
        Check(book.ThermostatFor(vent) == null, "vent must no longer reach a thermostat");
        Check(book.LossTo(vent) == 0, "vent with no duct must lose nothing, got " + book.LossTo(vent));
        Check(book.ThermostatFor(thermostat) == thermostat, "the thermostat itself must survive");
    }

    static void Links_IndexDropsDanglingAndLoopingLinks() {
        var book = new UtilityBook();
        book.PlaceClimate(0, 0, 0, ClimateMath.Thermostat, "me");
        var good = book.PlaceClimate(-2, 0, 0, ClimateMath.Aircon, "me");
        good.Link = "0,0,0";
        var dangling = book.PlaceClimate(2, 0, 0, ClimateMath.Aircon, "me");
        dangling.Link = "9,9,9";
        var vent1 = book.PlaceClimate(4, 0, 0, ClimateMath.Vent, "me");
        var vent2 = book.PlaceClimate(6, 0, 0, ClimateMath.Vent, "me");
        vent1.Link = "6,0,0";
        vent2.Link = "4,0,0";
        string path = Path.Combine(Path.GetTempPath(), "duct-cases-" + Guid.NewGuid().ToString("N") + ".xml");
        try {
            book.Save(path);
            UtilityBook loaded = UtilityBook.Load(path);
            Check(loaded.ClimateAt(2, 0, 0).Link == null, "a link to nothing must be dropped on load");
            Check(loaded.ClimateAt(-2, 0, 0).Link == "0,0,0", "a valid link must survive load");
            Check(loaded.ThermostatFor(loaded.ClimateAt(-2, 0, 0)) == loaded.ClimateAt(0, 0, 0), "valid link must still reach the thermostat");
            Check(loaded.ClimateAt(4, 0, 0).Link == null, "a link that forms a loop must be dropped on load");
            Check(loaded.ThermostatFor(loaded.ClimateAt(6, 0, 0)) == null, "a vent fed by a looped duct must reach no thermostat");
        } finally {
            foreach (string f in new[] { path, path + ".new", path + ".bak" })
                if (File.Exists(f)) File.Delete(f);
        }
    }

    public static int Run() {
        KeyValuePair<string, Action>[] cases = new[] {
            new KeyValuePair<string, Action>("Find_StartsAtFromEndsAtToAndStepsOneCell", Find_StartsAtFromEndsAtToAndStepsOneCell),
            new KeyValuePair<string, Action>("Find_OpenSpaceIsShortestWithFewestBends", Find_OpenSpaceIsShortestWithFewestBends),
            new KeyValuePair<string, Action>("Find_BlockedCellsAreNeverUsedExceptTheGoal", Find_BlockedCellsAreNeverUsedExceptTheGoal),
            new KeyValuePair<string, Action>("Find_WallIsRoutedThroughItsOpening", Find_WallIsRoutedThroughItsOpening),
            new KeyValuePair<string, Action>("Find_EnclosedGoalHasNoRoute", Find_EnclosedGoalHasNoRoute),
            new KeyValuePair<string, Action>("Find_FirstArgumentForcesTheFirstWay", Find_FirstArgumentForcesTheFirstWay),
            new KeyValuePair<string, Action>("Find_StaysInWallsAroundAStairwell", Find_StaysInWallsAroundAStairwell),
            new KeyValuePair<string, Action>("Find_CrossesARoomOnlyWhenTheWallsAreTooFar", Find_CrossesARoomOnlyWhenTheWallsAreTooFar),
            new KeyValuePair<string, Action>("Open_CeilingCornerIsTheBestPlaceInView", Open_CeilingCornerIsTheBestPlaceInView),
            new KeyValuePair<string, Action>("Find_SameCellGivesOneCell", Find_SameCellGivesOneCell),
            new KeyValuePair<string, Action>("Corners_WriteAndReadRoundTripWithNegativeCoordinates", Corners_WriteAndReadRoundTripWithNegativeCoordinates),
            new KeyValuePair<string, Action>("Corners_ExpandedStraightRunsGiveBackTheOriginalPath", Corners_ExpandedStraightRunsGiveBackTheOriginalPath),
            new KeyValuePair<string, Action>("Read_MalformedTextGivesEmptyList", Read_MalformedTextGivesEmptyList),
            new KeyValuePair<string, Action>("DuctLoss_ZeroAtZeroLengthRisesAndStaysBelowOne", DuctLoss_ZeroAtZeroLengthRisesAndStaysBelowOne),
            new KeyValuePair<string, Action>("DuctLoss_OutdoorsLosesMoreThanIndoors", DuctLoss_OutdoorsLosesMoreThanIndoors),
            new KeyValuePair<string, Action>("Natural_SwingsLessThanTheOutside", Natural_SwingsLessThanTheOutside),
            new KeyValuePair<string, Action>("Natural_DeeperIsMonotonicallyCloserToFiftyEight", Natural_DeeperIsMonotonicallyCloserToFiftyEight),
            new KeyValuePair<string, Action>("Natural_VeryDeepIsAboutFiftyEight", Natural_VeryDeepIsAboutFiftyEight),
            new KeyValuePair<string, Action>("Rest_WithShellNaNEqualsOutside", Rest_WithShellNaNEqualsOutside),
            new KeyValuePair<string, Action>("Rest_WithNoGapsEqualsShell", Rest_WithNoGapsEqualsShell),
            new KeyValuePair<string, Action>("Rest_MoreGapsMovesTowardOutside", Rest_MoreGapsMovesTowardOutside),
            new KeyValuePair<string, Action>("Links_UnitToThermostat", Links_UnitToThermostat),
            new KeyValuePair<string, Action>("Links_VentToUnitAndVentChainedToVent", Links_VentToUnitAndVentChainedToVent),
            new KeyValuePair<string, Action>("Links_ThermostatThenVentPicksNearestLinkedUnit", Links_ThermostatThenVentPicksNearestLinkedUnit),
            new KeyValuePair<string, Action>("Links_TwoThermostatsRefused", Links_TwoThermostatsRefused),
            new KeyValuePair<string, Action>("Links_TwoUnitsRefused", Links_TwoUnitsRefused),
            new KeyValuePair<string, Action>("Links_OtherOwnerRefused", Links_OtherOwnerRefused),
            new KeyValuePair<string, Action>("Links_ReachIsThirtyMetres", Links_ReachIsThirtyMetres),
            new KeyValuePair<string, Action>("Links_LoopRefused", Links_LoopRefused),
            new KeyValuePair<string, Action>("Links_RemovingUnitClearsLinksToIt", Links_RemovingUnitClearsLinksToIt),
            new KeyValuePair<string, Action>("Links_IndexDropsDanglingAndLoopingLinks", Links_IndexDropsDanglingAndLoopingLinks)
        };

        checks = 0;
        List<string> failures = new List<string>();
        for (int i = 0; i < cases.Length; i++) {
            try {
                cases[i].Value();
            } catch (Exception e) {
                failures.Add(cases[i].Key + ": " + e.Message);
            }
        }
        if (failures.Count > 0) {
            throw new Exception("DuctCases failed (" + failures.Count + " of " + cases.Length + "):\n"
                + String.Join("\n", failures.ToArray()));
        }
        return checks;
    }
}
