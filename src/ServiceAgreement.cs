using System;

namespace Handyman
{
    public enum ServiceAgreementStatus { Pending = 0, Accepted = 1, Cancelled = 2 }

    public class ServiceAgreement
    {
        public int Number;
        public string OwnerId;
        public string CustomerId;
        public string MeterId;
        public long MicroCreditsPerWattTick;
        public long TotalDeliveredWattTicks;
        public long TotalMicroCredits;
        // Zero retains compatibility with agreements created before spending limits.
        public long LimitMicroCredits;
        public long NewRate; // A higher price the customer has not answered yet. Zero when there is none.
        public long OldWattTicks,OldMicroCredits; // Everything billed before the present price.
        public string EndReason;
        public bool Unpaid; // Switched off until the customer adds Dukes.
        public long Due; // What the last unpaid update would have cost. The line needs at least this to start again.
        public bool WasOff; // The line was already off when this was offered.
        internal bool Public { get { return CustomerId==null && Status==ServiceAgreementStatus.Pending; } }
        public ServiceAgreementStatus Status;

        public ServiceAgreement() { }

        public ServiceAgreement(string ownerId, string customerId, string meterId, long microCreditsPerWattTick)
        {
            if (string.IsNullOrWhiteSpace(ownerId) || ownerId==customerId) throw new ArgumentException("Distinct owner and customer required.");
            if (string.IsNullOrWhiteSpace(customerId))
                throw new ArgumentException("Customer identifier is required.", "customerId");
            if (string.IsNullOrWhiteSpace(meterId))
                throw new ArgumentException("Meter identifier is required.", "meterId");
            if (microCreditsPerWattTick < 1 || microCreditsPerWattTick > 100)
                throw new ArgumentOutOfRangeException("microCreditsPerWattTick", "Use a rate of 1 to 100.");

            OwnerId = ownerId;
            CustomerId = customerId;
            MeterId = meterId;
            MicroCreditsPerWattTick = microCreditsPerWattTick;
            Status = ServiceAgreementStatus.Pending;
        }

        public void Accept()
        {
            if (Status == ServiceAgreementStatus.Cancelled)
                throw new InvalidOperationException("Cannot accept a cancelled agreement.");
            if (Status == ServiceAgreementStatus.Accepted)
                throw new InvalidOperationException("Agreement is already accepted.");

            Status = ServiceAgreementStatus.Accepted;
        }

        public void Cancel()
        {
            if (Status == ServiceAgreementStatus.Cancelled)
                throw new InvalidOperationException("Agreement is already cancelled.");

            Status = ServiceAgreementStatus.Cancelled;
        }

        public long RecordDelivery(long deliveredWattTicks)
        {
            if (Status != ServiceAgreementStatus.Accepted)
                throw new InvalidOperationException("Agreement must be accepted before recording delivery.");
            if (deliveredWattTicks < 0)
                throw new ArgumentOutOfRangeException("deliveredWattTicks", "Delivered watt-ticks cannot be negative.");
            if (MicroCreditsPerWattTick < 0)
                throw new InvalidOperationException("Use a rate of 1 to 100.");

            checked
            {
                long deltaMicroCredits = deliveredWattTicks * MicroCreditsPerWattTick;
                long nextWattTicks = TotalDeliveredWattTicks + deliveredWattTicks;
                long nextMicroCredits = TotalMicroCredits + deltaMicroCredits;
                TotalDeliveredWattTicks = nextWattTicks;
                TotalMicroCredits = nextMicroCredits;
                return deltaMicroCredits;
            }
        }
    }
}
