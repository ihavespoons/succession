using RimSuccession.Core;
using Verse;

namespace RimSuccession.Turns
{
    public enum TurnTimeUnit
    {
        Days,
        Quadrums,
        Years
    }

    public class TurnConfiguration : IExposable
    {
        public TurnTimeUnit Unit = TurnTimeUnit.Quadrums;
        public int Amount = 1;

        public int DurationTicks
        {
            get
            {
                switch (Unit)
                {
                    case TurnTimeUnit.Days: return Amount * Constants.TicksPerDay;
                    case TurnTimeUnit.Quadrums: return Amount * Constants.TicksPerQuadrum;
                    case TurnTimeUnit.Years: return Amount * Constants.TicksPerYear;
                    default: return Amount * Constants.TicksPerDay;
                }
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Unit, "unit", TurnTimeUnit.Quadrums);
            Scribe_Values.Look(ref Amount, "amount", 1);
        }
    }
}
