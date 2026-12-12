using System.Linq;
using RimWorld;
using Verse;

namespace KaminoCloning
{
    // A reusable DNA sample linked to its donor. Made by the "Collect DNA sample" surgery.
    public class KaminoSample : ThingWithComps
    {
        public Pawn Source
        {
            get
            {
                CompHasPawnSources comp = GetComp<CompHasPawnSources>();
                return comp == null || comp.pawnSources == null ? null : comp.pawnSources.FirstOrDefault();
            }
        }
    }
}
