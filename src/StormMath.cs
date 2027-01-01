using System;

namespace Handyman {
    // How hard a storm is, how its wind and fog breathe, and when lightning comes. No game code, so it can be tested alone.
    public static class StormMath {
        public const double Sound=343; // Metres a second.
        static double Smooth(double a,double b,double x){x=Math.Max(0,Math.Min(1,(x-a)/(b-a)));return x*x*(3-2*x);}
        // Rain and snowfall run from 0 to 1. Drizzle stays as the game draws it; a downpour is a storm.
        public static double Downpour(double rain){return Smooth(.55,.9,rain);}
        public static double Blizzard(double snow){return Smooth(.5,.9,snow);}
        // Wind between lull and full gust, 0 to 1. Sums of slow waves that never line up, so it never repeats by ear or eye.
        public static double Gust(double t){
            double w=.5+.27*Math.Sin(t*.61)+.19*Math.Sin(t*1.37+1.3)+.12*Math.Sin(t*2.93+4.1);
            return Math.Max(0,Math.Min(1,w));
        }
        // Whiteout comes in waves of about half a minute, a little behind the gusts that carry it.
        public static double Veil(double t){return .25+.75*Smooth(.25,.8,.5+.32*Math.Sin(t*.23)+.2*Math.Sin(t*.59+2)+.1*(Gust(t-1.5)-.5));}
        // What a storm adds to the game's own fog, which is about 0.37 in a storm already. Snow comes and goes, rain barely shows.
        public static double Haze(double rain,double snow,double t){return rain*.025+snow*(.03+.10*Veil(t));}
        // How far rain leans, as sideways speed over falling speed.
        public static double Lean(double gust){return .06+.26*gust*gust;}
        // Seconds until the next strike. Hard storms strike often, in clusters with pauses between.
        public static double Wait(double strength,double r1,double r2){
            double mean=26-17*Math.Max(0,Math.Min(1,strength));
            return r1<.3?1.5+3*r2:mean*(.5+1.1*r2);
        }
        // Most strikes are far off. One in six or so is close.
        public static double Distance(double r1,double r2){return r1<.16?90+170*r2:350+1500*r2*r2+300*r1;}
        public static double Delay(double metres){return metres/Sound;}
        public static double Loudness(double metres){return Math.Max(.12,Math.Min(1,Math.Pow(180/Math.Max(60,metres),.6)));}
    }
}
