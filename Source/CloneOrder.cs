using Verse;

namespace KaminoCloning
{
    // One line of the facility's order queue: which DNA template, which clone type, how many.
    public class CloneOrder : IExposable
    {
        public KaminoSample template;
        public CloneVariantDef variant;   // null = standard clone
        public int count = 1;             // clones still to make, -1 = endless
        public bool noTraits;             // born without the donor's traits

        public void ExposeData()
        {
            Scribe_References.Look(ref template, "template");
            Scribe_Defs.Look(ref variant, "variant");
            Scribe_Values.Look(ref count, "count", 1);
            Scribe_Values.Look(ref noTraits, "noTraits", false);
        }
    }
}
