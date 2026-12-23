using Handyman;
using System;
public static class DispatchCases
{
    public static void Run()
    {
        Check(new[] { 100, 100 }, new[] { 60, 60, 60 }, new[] { 2, 0, 1 }, new[] { 0, -1, -1 }, "prio", true);
        Check(new[] { 100, 100 }, new[] { 60, 60 }, new[] { 1, 1 }, new[] { 1, 0 }, "keep", true);
        Check(new[] { 0, 50 }, new[] { 50, 50 }, new[] { 0, 0 }, new[] { 0, -1 }, "offline", true);
        Check(new[] { 100, 100 }, new[] { 200 }, new[] { 0 }, new[] { 0 }, "nosplit", true);
        Check(new[] { 100, 100 }, new[] { 50, 50, 60, 40 }, new[] { 1, 1, 0, 0 }, new[] { 0, 0, -1, -1 }, "repack", true);
        Check(new int[0], new[] { 10 }, new[] { 0 }, new[] { -1 }, "nobanks", true);
        Check(new[] { 3000 }, new int[0], new int[0], new int[0], "noloads", true);
        Check(new[] { 3000, 3000, 3000, 3000, 3000, 3000 }, new[] { 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000, 1000 }, new[] { 0, 0, 0, 1, 1, 1, 2, 2, 2 }, new[] { -1, -1, -1, -1, -1, -1, -1, -1, -1 }, "max", false);
        Random rng = new Random(42);
        for (int t = 0; t < 400; t++)
        {
            int nb = rng.Next(1, 5), nl = rng.Next(1, 7);
            int[] cap = new int[nb], load = new int[nl], prio = new int[nl], cur = new int[nl];
            for (int b = 0; b < nb; b++) cap[b] = rng.Next(5) == 0 ? 0 : rng.Next(1, 3001);
            for (int i = 0; i < nl; i++)
            {
                load[i] = rng.Next(1, 1500);
                prio[i] = rng.Next(3);
                cur[i] = rng.Next(nb + 1) - 1;
            }
            Check(cap, load, prio, cur, "rnd" + t, true);
        }
    }
    static void Check(int[] cap, int[] load, int[] prio, int[] cur, string name, bool exact)
    {
        int[] got = Dispatch.Plan((int[])cap.Clone(), (int[])load.Clone(), (int[])prio.Clone(), (int[])cur.Clone());
        if (got == null || got.Length != load.Length) Fail(name, "length");
        int[] gs = Score(cap, load, prio, cur, got, name);
        if (!exact) { if (gs[0] != 3 || gs[1] != 3 || gs[2] != 3) Fail(name, "max"); return; }
        int[] best = { -1, -1, -1, int.MinValue };
        Solve(0, (int[])cap.Clone(), load, prio, cur, new int[load.Length], best);
        if (Compare(gs, best) != 0) Fail(name, "subopt " + Fmt(gs) + " vs " + Fmt(best));
    }
    static int[] Score(int[] cap, int[] load, int[] prio, int[] cur, int[] plan, string name)
    {
        int[] used = new int[cap.Length], s = new int[4];
        for (int i = 0; i < plan.Length; i++)
        {
            int b = plan[i];
            if (b < -1 || b >= cap.Length) Fail(name, "range");
            if (b != cur[i]) s[3]--;
            if (b == -1) continue;
            if (cap[b] == 0) Fail(name, "offline");
            used[b] += load[i];
            if (used[b] > cap[b]) Fail(name, "overdraw");
            s[prio[i]]++;
        }
        return s;
    }
    static void Solve(int idx, int[] rem, int[] load, int[] prio, int[] cur, int[] plan, int[] best)
    {
        if (idx == load.Length)
        {
            int[] s = new int[4];
            for (int i = 0; i < load.Length; i++)
            {
                if (plan[i] != cur[i]) s[3]--;
                if (plan[i] != -1) s[prio[i]]++;
            }
            if (Compare(s, best) > 0) Array.Copy(s, best, 4);
            return;
        }
        for (int b = 0; b < rem.Length; b++)
            if (rem[b] >= load[idx]) { rem[b] -= load[idx]; plan[idx] = b; Solve(idx + 1, rem, load, prio, cur, plan, best); rem[b] += load[idx]; }
        plan[idx] = -1; Solve(idx + 1, rem, load, prio, cur, plan, best);
    }
    static int Compare(int[] a, int[] b) { for (int i = 0; i < 4; i++) if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1; return 0; }
    static string Fmt(int[] s) { return s[0] + "," + s[1] + "," + s[2] + "," + s[3]; }
    static void Fail(string name, string msg) { throw new Exception(name + ": " + msg); }
}
