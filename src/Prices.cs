using System;

namespace Handyman {
    // What a seller may charge, and how a price changes while a customer is connected.
    // An agreement stores millionths of a Duke per watt-update, from 1 to 100. Screens and commands show Dukes per kWh.
    public sealed partial class UtilityBook {
        public const double PerKwh=22.5; // One kWh is 22.5 million watt-updates of 0.16 seconds.
        public static int Rate(double perKwh){
            Require(perKwh>=PerKwh && perKwh<=100*PerKwh,"Use a price from 23 to 2250 Dukes per kWh.");
            return (int)Math.Round(perKwh/PerKwh,MidpointRounding.AwayFromZero);
        }
        // A lower price starts at once. A higher one waits for the customer, and power keeps flowing at the old price.
        public bool Reprice(string actor,int number,int rate){
            var c=Get(actor,number);
            Require(c.OwnerId==actor,"Only the supplier can change the price.");
            Require(c.Status==ServiceAgreementStatus.Accepted,"Nobody is signed up here. Take the offer down and put it up again at the new price.");
            Require(rate>=1 && rate<=100,"Use a price from 23 to 2250 Dukes per kWh.");
            if(rate==c.MicroCreditsPerWattTick){
                Require(c.NewRate!=0,"That is already the price.");
                c.NewRate=0;
                Notify(c.CustomerId,"Your supplier at "+c.MeterId+" took back the new price. You keep paying "+Priced(rate)+".");
                return true;
            }
            Require(rate!=c.NewRate,"The customer has not answered that price yet.");
            if(rate<c.MicroCreditsPerWattTick){
                Charge(c,rate);
                Notify(c.CustomerId,"Your power at "+c.MeterId+" is cheaper now, "+Priced(rate)+".");
                return true;
            }
            c.NewRate=rate;
            Notify(c.CustomerId,"Your supplier asks for "+Priced(rate)+" at "+c.MeterId+". You keep paying "+Priced(c.MicroCreditsPerWattTick)+" unless you agree at the meter.");
            return false;
        }
        // The customer names the price they saw, so it cannot change under their finger.
        public void Answer(string actor,int number,int rate,bool yes){
            var c=Get(actor,number);
            Require(c.CustomerId==actor,"Only the customer can answer.");
            Require(c.Status==ServiceAgreementStatus.Accepted && c.NewRate!=0 && c.NewRate==rate,"That price is no longer on offer.");
            if(yes)Charge(c,rate);else c.NewRate=0;
            Notify(c.OwnerId,yes?"The customer at "+c.MeterId+" agreed to "+Priced(rate)+".":"The customer at "+c.MeterId+" said no to "+Priced(rate)+". The old price stays.");
        }
        static void Charge(ServiceAgreement c,long rate){
            c.OldWattTicks=c.TotalDeliveredWattTicks;c.OldMicroCredits=c.TotalMicroCredits;
            c.Due=c.Due/c.MicroCreditsPerWattTick*rate; // What an unpaid line needs before it restarts follows the price.
            c.MicroCreditsPerWattTick=rate;c.NewRate=0;
        }
        public static string Priced(long rate){return (rate*PerKwh).ToString("#,0.#",System.Globalization.CultureInfo.InvariantCulture)+" Dukes per kWh";}
    }
}
