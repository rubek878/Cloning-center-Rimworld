using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace KaminoCloning
{
    // 5x5 facility. It uses the growth vats placed around it:
    //  - loads embryos made from a DNA template into idle vats,
    //  - puts newborn clones back into a vat so they grow up on their own,
    //  - speeds up every working vat next to it (more with accelerator modules).
    public class Building_KaminoFacility : Building, IThingHolder
    {
        private ThingOwner innerContainer;
        private List<CloneOrder> orders = new List<CloneOrder>();
        private int upgradeLevel;   // how many upgrade tiers have been bought
        private int boostEndTick = -1;
        private float storedNutrition;   // nutrition tank, shared with the vats around
        private bool feedVats = true;
        private bool autoRefill;
        private List<ThingDef> allowedFoods;   // foods the facility may take from storage (null = the defaults from the def)

        private readonly List<Building_GrowthVat> cachedVats = new List<Building_GrowthVat>();
        private readonly Dictionary<int, float> speedRemainder = new Dictionary<int, float>();

        private CompPowerTrader powerComp;
        private CompFlickable flickComp;
        private CompAffectedByFacilities affectedComp;

        private static readonly FieldInfo StartTickField = AccessTools.Field(typeof(Building_Enterable), "startTick");
        private static readonly FieldInfo NutritionField = AccessTools.Field(typeof(Building_GrowthVat), "containedNutrition");
        private static readonly KaminoFacilityExtension DefaultExtension = new KaminoFacilityExtension();

        public Building_KaminoFacility()
        {
            innerContainer = new ThingOwner<Thing>(this);
        }

        // ---------- helpers ----------

        private KaminoFacilityExtension Ext
        {
            get { return def.GetModExtension<KaminoFacilityExtension>() ?? DefaultExtension; }
        }

        private CompPowerTrader PowerTrader
        {
            get { return powerComp ?? (powerComp = GetComp<CompPowerTrader>()); }
        }

        private CompFlickable Flick
        {
            get { return flickComp ?? (flickComp = GetComp<CompFlickable>()); }
        }

        private CompAffectedByFacilities Affected
        {
            get { return affectedComp ?? (affectedComp = GetComp<CompAffectedByFacilities>()); }
        }

        public bool Operational
        {
            get
            {
                if (!Spawned)
                {
                    return false;
                }
                CompPowerTrader power = PowerTrader;
                if (power != null && !power.PowerOn)
                {
                    return false;
                }
                CompFlickable flick = Flick;
                if (flick != null && !flick.SwitchIsOn)
                {
                    return false;
                }
                return true;
            }
        }

        public int ActiveModules
        {
            get
            {
                CompAffectedByFacilities affected = Affected;
                if (affected == null)
                {
                    return 0;
                }
                int count = 0;
                foreach (Thing facility in affected.LinkedFacilitiesListForReading)
                {
                    if (affected.IsFacilityActive(facility))
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        public int UpgradeLevel
        {
            get { return upgradeLevel; }
        }

        private List<UpgradeTier> Tiers
        {
            get { return Ext.upgrades ?? new List<UpgradeTier>(); }
        }

        // UPGRADES ARE TEMPORARILY DISABLED: no bonus is given. Original code kept below, uncomment to re-enable
        // (together with the gizmo block in GetGizmos and the inspect-string text).
        public float UpgradeBonus
        {
            get { return 0f; }
        }
        /*
        public float UpgradeBonus
        {
            get
            {
                List<UpgradeTier> tiers = Tiers;
                float bonus = 0f;
                for (int i = 0; i < upgradeLevel && i < tiers.Count; i++)
                {
                    bonus += tiers[i].speedBonus;
                }
                return bonus;
            }
        }
        */

        public bool BoostActive
        {
            get { return Find.TickManager != null && Find.TickManager.TicksGame < boostEndTick; }
        }

        // Facility speed without the go-juice boost (1 = normal vat speed).
        public float BaseSpeedFactor
        {
            get
            {
                if (!Operational)
                {
                    return 1f;
                }
                KaminoFacilityExtension ext = Ext;
                return ext.baseSpeed + ext.perModule * ActiveModules + UpgradeBonus;
            }
        }

        // Go-juice multiplier (1 when no boost is running or the facility has no power).
        public float BoostFactor
        {
            get { return BoostActive && Operational ? Ext.boostMultiplier : 1f; }
        }

        public float SpeedFactor
        {
            get { return BaseSpeedFactor * BoostFactor; }
        }

        // Total growth speed of one vat: facility + that vat's accelerators, and the go-juice boost multiplies all of it.
        public float TotalVatSpeed(Building_GrowthVat vat)
        {
            return (BaseSpeedFactor + VatAcceleratorBonus(vat)) * BoostFactor;
        }

        private static bool CanCloneDonor(Pawn donor)
        {
            return donor != null
                && !donor.Destroyed
                && donor.RaceProps != null
                && donor.RaceProps.Humanlike
                && donor.story != null
                && donor.genes != null
                && donor.kindDef != null;
        }

        public List<CloneOrder> Orders
        {
            get { return orders; }
        }

        public IEnumerable<KaminoSample> Templates
        {
            get { return innerContainer.OfType<KaminoSample>(); }
        }

        public IEnumerable<Building_GrowthVat> LinkedVats
        {
            get { return cachedVats; }
        }

        public float StoredNutrition
        {
            get { return storedNutrition; }
        }

        public int UpgradeCount
        {
            get { return Tiers.Count; }
        }

        public string BoostText
        {
            get { return BoostActive ? "x" + Ext.boostMultiplier.ToString("0.#") + ", " + BoostRemainingText() + " left" : "off"; }
        }

        public static string DonorName(KaminoSample template)
        {
            Pawn donor = template == null ? null : template.Source;
            return donor == null ? "unknown donor" : donor.LabelShort;
        }

        public void AddOrder(KaminoSample template, CloneVariantDef variant, int count, bool noTraits)
        {
            if (template == null)
            {
                return;
            }
            orders.Add(new CloneOrder { template = template, variant = variant, count = count, noTraits = noTraits });
        }

        public void RemoveOrder(int index)
        {
            if (index >= 0 && index < orders.Count)
            {
                orders.RemoveAt(index);
            }
        }

        public void MoveOrder(int index, int delta)
        {
            int target = index + delta;
            if (index < 0 || index >= orders.Count || target < 0 || target >= orders.Count)
            {
                return;
            }
            CloneOrder order = orders[index];
            orders.RemoveAt(index);
            orders.Insert(target, order);
        }

        public bool ServesVat(Building_GrowthVat vat)
        {
            return cachedVats.Contains(vat);
        }

        // How many times faster than normal an embryo grows in this vat (used for the time-until-birth display).
        public float EmbryoSpeed(Building_GrowthVat vat)
        {
            return TotalVatSpeed(vat) / EmbryoTimeFactor(vat);
        }

        // Estimated time from starting an embryo of this clone type to birth, using the best-equipped linked vat
        // and the current speed (including a running boost).
        public int EstimatedEmbryoTicks(CloneVariantDef variant)
        {
            float best = 0f;
            foreach (Building_GrowthVat vat in cachedVats)
            {
                if (vat != null && !vat.Destroyed)
                {
                    best = Math.Max(best, TotalVatSpeed(vat));
                }
            }
            if (best <= 0f)
            {
                best = BaseSpeedFactor * BoostFactor;
            }
            float factor = variant == null ? 1f : Math.Max(1f, variant.timeFactor);
            return (int)(EmbryoBaseTicks / (best / factor));
        }

        private const int EmbryoBaseTicks = 540000;

        // What a vat next to the facility is doing right now.
        public string VatStatus(Building_GrowthVat vat)
        {
            if (vat == null || vat.Destroyed)
            {
                return "-";
            }
            Pawn occupant = vat.SelectedPawn;
            if (occupant != null && vat.innerContainer.Contains(occupant))
            {
                return occupant.LabelShortCap + " growing, age " + occupant.ageTracker.AgeBiologicalYearsFloat.ToString("0.0") + " / 18";
            }
            if (vat.selectedEmbryo != null && vat.innerContainer.Contains(vat.selectedEmbryo))
            {
                int left = vat.EmbryoGestationTicksRemaining;
                return "embryo, baby in " + (left > 0 ? left.ToStringTicksToPeriod() : "moments");
            }
            return vat.PowerOn ? "idle" : "no power";
        }

        // ---------- ticking ----------

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned)
            {
                return;
            }

            if (this.IsHashIntervalTick(60))
            {
                RefreshVats();
            }
            if (this.IsHashIntervalTick(250))
            {
                UpdatePowerDraw();
            }
            Accelerate();

            if (!Operational)
            {
                return;
            }

            if (this.IsHashIntervalTick(60))
            {
                AutoLoad();
                FeedVats();
            }
            if (autoRefill && this.IsHashIntervalTick(250))
            {
                LoadNutrition(false);
            }
        }

        // ---------- nutrition tank ----------

        public float NutritionCapacity
        {
            get { return Ext.nutritionCapacity; }
        }

        // The foods the facility is allowed to take, cheapest (lowest preference) first so good meals are saved.
        public List<ThingDef> FoodDefs
        {
            get
            {
                if (allowedFoods == null)
                {
                    allowedFoods = new List<ThingDef>(Ext.nutritionFoods ?? new List<ThingDef>());
                }
                allowedFoods.RemoveAll(f => f == null);
                return allowedFoods;
            }
        }

        public bool FoodAllowed(ThingDef food)
        {
            return FoodDefs.Contains(food);
        }

        public void SetFoodAllowed(ThingDef food, bool allowed)
        {
            List<ThingDef> foods = FoodDefs;
            if (allowed && !foods.Contains(food))
            {
                foods.Add(food);
            }
            else if (!allowed)
            {
                foods.Remove(food);
            }
        }

        public void ResetFoods()
        {
            allowedFoods = new List<ThingDef>(Ext.nutritionFoods ?? new List<ThingDef>());
        }

        public void ClearFoods()
        {
            allowedFoods = new List<ThingDef>();
        }

        // Nutrition a vat next to a facility can hold.
        public float VatCapacity
        {
            get { return Math.Max(10f, Ext.vatNutritionCapacity); }
        }

        // Every food item the player can choose from.
        public static List<ThingDef> AllFoodChoices()
        {
            return DefDatabase<ThingDef>.AllDefs
                .Where(d => d.category == ThingCategory.Item && d.IsNutritionGivingIngestible && !d.IsCorpse && !d.IsDrug
                    && d.ingestible != null && d.ingestible.preferability != FoodPreferability.NeverForNutrition)
                .OrderBy(d => d.label)
                .ToList();
        }

        // Tops up every vat that has an occupant (up to the facility vat capacity, 50 by default) from the tank.
        private void FeedVats()
        {
            if (!feedVats || storedNutrition <= 0f)
            {
                return;
            }
            foreach (Building_GrowthVat vat in cachedVats)
            {
                if (storedNutrition <= 0f)
                {
                    break;
                }
                if (vat == null || vat.Destroyed || !vat.Spawned)
                {
                    continue;
                }
                float need = vat.NutritionNeeded;
                if (need <= 0.01f)
                {
                    continue;
                }
                float give = Math.Min(need, storedNutrition);
                float current = (float)NutritionField.GetValue(vat);
                NutritionField.SetValue(vat, current + give);
                storedNutrition -= give;
            }
        }

        // Pulls the allowed foods out of the stockpiles into the tank. Returns how much was loaded.
        private float LoadNutrition(bool announce)
        {
            if (Map == null)
            {
                return 0f;
            }
            float loaded = 0f;
            foreach (ThingDef food in FoodDefs.OrderBy(f => f.ingestible != null ? (int)f.ingestible.preferability : 0).ToList())
            {
                float per = food.GetStatValueAbstract(StatDefOf.Nutrition);
                if (per <= 0f)
                {
                    continue;
                }
                int fit = (int)Math.Floor((NutritionCapacity - storedNutrition) / per);
                int take = Math.Min(fit, Map.resourceCounter.GetCount(food));
                if (take <= 0)
                {
                    continue;
                }
                ConsumeFromStorage(food, take);
                storedNutrition += take * per;
                loaded += take * per;
            }
            if (announce)
            {
                if (loaded > 0f)
                {
                    Messages.Message("Loaded " + loaded.ToString("0.#") + " nutrition into the cloning center.", this, MessageTypeDefOf.PositiveEvent, false);
                }
                else
                {
                    Messages.Message("No suitable food in storage, or the tank is full.", this, MessageTypeDefOf.RejectInput, false);
                }
            }
            return loaded;
        }

        private void RefreshVats()
        {
            cachedVats.Clear();
            if (Map == null)
            {
                return;
            }
            CellRect zone = this.OccupiedRect().ExpandedBy(Ext.adjacency);
            foreach (Building_GrowthVat vat in Map.listerBuildings.AllBuildingsColonistOfClass<Building_GrowthVat>())
            {
                if (zone.Overlaps(vat.OccupiedRect()))
                {
                    cachedVats.Add(vat);
                }
            }
        }

        private void UpdatePowerDraw()
        {
            CompPowerTrader power = PowerTrader;
            if (power == null)
            {
                return;
            }
            bool busy = cachedVats.Any(v => v.Working);
            float draw;
            if (busy)
            {
                float extraSpeed = Math.Max(0f, SpeedFactor - 1f);
                draw = power.Props.PowerConsumption * (1f + extraSpeed * Ext.extraPowerPerSpeed);
            }
            else
            {
                draw = power.Props.idlePowerDraw;
            }
            power.PowerOutput = -draw;
        }

        // Pushes every working vat next to the facility forward by extra ticks per tick: the facility's own speed
        // bonus, plus (for embryos) whatever the vat accelerators linked to that vat give. Clone types that take
        // longer (timeFactor > 1) slow the embryo down again: the embryo's end tick is pushed back.
        private void Accelerate()
        {
            foreach (Building_GrowthVat vat in cachedVats)
            {
                if (vat == null || vat.Destroyed || !vat.Spawned || !vat.Working)
                {
                    continue;
                }
                bool embryo = vat.selectedEmbryo != null;
                float accel = VatAcceleratorBonus(vat);
                float total = (BaseSpeedFactor + accel) * BoostFactor;
                float extra;
                if (embryo)
                {
                    // Nothing else speeds embryos up, so everything above x1 is added here.
                    float factor = EmbryoTimeFactor(vat);
                    extra = total / factor - 1f;
                }
                else
                {
                    // Growing children: the Growth Accelerator mod already applies the accelerators itself.
                    extra = total - 1f - accel;
                }
                if (Math.Abs(extra) <= 0.001f)
                {
                    continue;
                }
                float acc;
                speedRemainder.TryGetValue(vat.thingIDNumber, out acc);
                acc += extra;
                int whole = acc >= 0f ? (int)Math.Floor(acc) : (int)Math.Ceiling(acc);
                speedRemainder[vat.thingIDNumber] = acc - whole;
                if (whole > 0)
                {
                    BoostVat(vat, whole);
                }
                else if (whole < 0 && embryo)
                {
                    DelayEmbryo(vat, -whole);
                }
            }
        }

        // How many times longer the embryo in this vat takes, from its clone type.
        private static float EmbryoTimeFactor(Building_GrowthVat vat)
        {
            KaminoGameComponent component = KaminoGameComponent.Instance;
            VatClone info;
            if (component != null && component.TryGet(vat, out info) && info.variant != null)
            {
                return Math.Max(1f, info.variant.timeFactor);
            }
            return 1f;
        }

        private static void DelayEmbryo(Building_GrowthVat vat, int ticks)
        {
            if (vat.selectedEmbryo == null || !vat.innerContainer.Contains(vat.selectedEmbryo))
            {
                return;
            }
            int endTick = (int)StartTickField.GetValue(vat);
            if (endTick > Find.TickManager.TicksGame)
            {
                StartTickField.SetValue(vat, endTick + ticks);
            }
        }

        private static StatDef accelStat;
        private static bool accelStatSearched;

        // The "Growth Accelerator" mod gives every vat a growth speed stat (1 = normal) that its accelerators raise.
        // That mod only applies it while a child is growing, so embryos are sped up here.
        private static StatDef AcceleratorStat
        {
            get
            {
                if (!accelStatSearched)
                {
                    accelStatSearched = true;
                    accelStat = DefDatabase<StatDef>.GetNamedSilentFail("kathanon_GrowthAccelerator_GrowthVatSpeed");
                }
                return accelStat;
            }
        }

        // Extra growth speed (on top of x1) that accelerators linked to this vat give.
        private static float VatAcceleratorBonus(Building_GrowthVat vat)
        {
            float bonus = 0f;
            StatDef stat = AcceleratorStat;
            if (stat != null)
            {
                bonus = vat.GetStatValue(stat) - 1f;
            }
            if (bonus <= 0f)
            {
                // Other mods: accelerators that give a plain offset to the vanilla vat speed stat.
                CompAffectedByFacilities comp = vat.GetComp<CompAffectedByFacilities>();
                if (comp != null)
                {
                    bonus = comp.GetStatOffset(StatDefOf.GrowthVatOccupantSpeed);
                }
            }
            return Math.Max(0f, bonus);
        }

        private void BoostVat(Building_GrowthVat vat, int extraTicks)
        {
            Pawn occupant = vat.SelectedPawn;
            if (occupant != null && vat.innerContainer.Contains(occupant))
            {
                // Same formula the vat itself uses: 20 ticks of age per tick, times the occupant's vat speed.
                int ageTicks = (int)Math.Round(20f * extraTicks * occupant.GetStatValue(StatDefOf.GrowthVatOccupantSpeed));
                if (ageTicks > 0)
                {
                    occupant.ageTracker.Notify_TickedInGrowthVat(ageTicks);
                }
            }
            else if (vat.selectedEmbryo != null && vat.innerContainer.Contains(vat.selectedEmbryo))
            {
                int now = Find.TickManager.TicksGame;
                int endTick = (int)StartTickField.GetValue(vat);
                if (endTick > now)
                {
                    StartTickField.SetValue(vat, Math.Max(now, endTick - extraTicks));
                }
            }
            else
            {
                return;
            }

            // Growing faster eats nutrition faster, the same as running the vat for longer would.
            float nutrition = (float)NutritionField.GetValue(vat);
            nutrition = Math.Max(0f, nutrition - vat.NutritionConsumedPerDay / 60000f * extraTicks);
            NutritionField.SetValue(vat, nutrition);
        }

        // ---------- automation ----------

        private static bool IsIdle(Building_GrowthVat vat)
        {
            if (vat == null || vat.Destroyed || !vat.Spawned || vat.Working || !vat.PowerOn)
            {
                return false;
            }
            if (vat.SelectedPawn != null || vat.selectedEmbryo != null)
            {
                return false;
            }
            return !vat.innerContainer.Any(thing => thing is Pawn || thing is HumanEmbryo);
        }

        private void AutoLoad()
        {
            if (cachedVats.Count == 0 || Map == null)
            {
                return;
            }

            // 1) Newborn clones made here go back into a vat to grow up.
            List<Pawn> growing = null;
            foreach (Building_GrowthVat vat in cachedVats)
            {
                if (!IsIdle(vat))
                {
                    continue;
                }
                if (growing == null)
                {
                    growing = FindGrowingClones();
                }
                Pawn kid = growing.FirstOrDefault(k => vat.CanAcceptPawn(k).Accepted);
                if (kid == null)
                {
                    continue;
                }
                growing.Remove(kid);
                vat.SelectedPawn = kid;
                vat.TryAcceptPawn(kid);
            }

            // 2) New embryos from the order queue (top order first).
            orders.RemoveAll(o => o == null || o.count == 0);
            if (orders.Count == 0)
            {
                return;
            }
            foreach (Building_GrowthVat vat in cachedVats)
            {
                if (!IsIdle(vat))
                {
                    continue;
                }
                CloneOrder order = NextOrder();
                if (order == null)
                {
                    break;
                }
                if (TryStartClone(vat, order.template.Source, order) && order.count > 0)
                {
                    order.count--;
                }
            }
            orders.RemoveAll(o => o.count == 0);
        }

        // First order whose template is still inside the facility and whose donor can be cloned.
        private CloneOrder NextOrder()
        {
            foreach (CloneOrder order in orders)
            {
                if (order.count != 0 && order.template != null && innerContainer.Contains(order.template) && CanCloneDonor(order.template.Source))
                {
                    return order;
                }
            }
            return null;
        }

        private List<Pawn> FindGrowingClones()
        {
            List<Pawn> result = new List<Pawn>();
            foreach (Pawn p in Map.mapPawns.FreeColonistsSpawned)
            {
                if (p.Dead || !p.Spawned || p.health == null || p.ageTracker == null)
                {
                    continue;
                }
                if (p.ageTracker.AgeBiologicalYearsFloat >= 18f)
                {
                    continue;
                }
                if (p.health.hediffSet.GetFirstHediffOfDef(KaminoDefOf.KaminoClone) == null)
                {
                    continue;
                }
                result.Add(p);
            }
            return result;
        }

        private static bool TryStartClone(Building_GrowthVat vat, Pawn donor, CloneOrder order)
        {
            return KaminoClones.TryStartEmbryo(vat, donor, order.variant, order.noTraits, true);
        }

        // ---------- templates ----------

        public bool AcceptTemplate(Thing template)
        {
            if (!(template is KaminoSample))
            {
                return false;
            }
            return innerContainer.TryAddOrTransfer(template);
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn))
            {
                yield return option;
            }
            if (Map == null)
            {
                yield break;
            }
            List<KaminoSample> templates = Map.listerThings.ThingsOfDef(KaminoDefOf.KaminoDNASample)
                .OfType<KaminoSample>()
                .Where(t => !t.IsForbidden(selPawn) && selPawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Deadly))
                .ToList();
            if (templates.Count == 0 || !selPawn.CanReserveAndReach(this, PathEndMode.Touch, Danger.Deadly))
            {
                yield break;
            }
            foreach (KaminoSample template in templates)
            {
                KaminoSample captured = template;
                yield return new FloatMenuOption("Insert DNA template: " + captured.LabelCap + " (" + DonorName(captured) + ")", () =>
                {
                    selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(KaminoDefOf.KaminoInsertTemplate, this, captured), JobTag.Misc);
                });
            }
        }

        // ---------- gizmos ----------

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }
            if (Faction != Faction.OfPlayer)
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "Control panel",
                defaultDesc = "Open the cloning center window: view and rearrange the clone orders, see what every vat is doing, upgrades and nutrition.",
                icon = Building_GrowthVat.InsertEmbryoIcon.Texture,
                action = () => Find.WindowStack.Add(new Window_KaminoPanel(this))
            };
            if (innerContainer.Count > 0)
            {
                yield return new Command_Action
                {
                    defaultLabel = "Eject templates",
                    defaultDesc = "Take all DNA templates back out of the cloning center and stop the order.",
                    icon = Building_GrowthVat.InsertEmbryoIcon.Texture,
                    action = EjectTemplates
                };
            }

            // Nutrition tank
            string foodNames = FoodDefs.Count == 0 ? "no food chosen" : string.Join(", ", FoodDefs.Select(f => f.label).ToArray());
            Command_Action load = new Command_Action
            {
                defaultLabel = "Load nutrition",
                defaultDesc = "Fills the nutrition tank from your stockpiles (" + foodNames + "). Tank: " + storedNutrition.ToString("0.#") + " / " + NutritionCapacity.ToString("0") + ".",
                icon = Building_GrowthVat.InsertEmbryoIcon.Texture,
                action = () => LoadNutrition(true)
            };
            if (storedNutrition >= NutritionCapacity - 0.01f)
            {
                load.Disable("The tank is full.");
            }
            yield return load;
            yield return new Command_Action
            {
                defaultLabel = "Choose food",
                defaultDesc = "Pick which foods the cloning center takes from your stockpiles for its nutrition tank. Now: " + foodNames + ".",
                icon = Building_GrowthVat.InsertEmbryoIcon.Texture,
                action = () => Find.WindowStack.Add(new Window_KaminoFood(this))
            };
            yield return new Command_Toggle
            {
                defaultLabel = "Feed vats",
                defaultDesc = "Share the tank with the growth vats next to the cloning center, keeping each occupied vat topped up.",
                icon = Building_GrowthVat.InsertEmbryoIcon.Texture,
                isActive = () => feedVats,
                toggleAction = () => feedVats = !feedVats
            };
            yield return new Command_Toggle
            {
                defaultLabel = "Auto-refill tank",
                defaultDesc = "Automatically refill the tank from your stockpiles (" + foodNames + ") when there is room.",
                icon = Building_GrowthVat.InsertEmbryoIcon.Texture,
                isActive = () => autoRefill,
                toggleAction = () => autoRefill = !autoRefill
            };

            // Upgrades: TEMPORARILY DISABLED (uncomment to re-enable)
            /*
            List<UpgradeTier> tiers = Tiers;
            if (upgradeLevel < tiers.Count)
            {
                UpgradeTier next = tiers[upgradeLevel];
                Command_Action upgrade = new Command_Action
                {
                    defaultLabel = "Upgrade: " + next.label,
                    defaultDesc = "Level " + (upgradeLevel + 1) + " of " + tiers.Count + ": +" + next.speedBonus.ToString("0.0#") + " growth speed.\nCost (taken from your stockpiles): " + CostText(next.cost),
                    icon = Building_GrowthVat.InsertEmbryoIcon.Texture,
                    action = () =>
                    {
                        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                            "Upgrade the cloning center to \"" + next.label + "\"?\nCost: " + CostText(next.cost),
                            TryBuyUpgrade));
                    }
                };
                string missing = MissingText(next.cost);
                if (missing != null)
                {
                    upgrade.Disable("Not enough in storage: " + missing);
                }
                yield return upgrade;
            }
            */

            // Go-juice boost
            ThingDef boostItem = Ext.boostItem;
            if (boostItem != null)
            {
                Command_Action boost = new Command_Action
                {
                    defaultLabel = BoostActive ? "Boost: " + BoostRemainingText() : "Inject " + boostItem.label,
                    defaultDesc = "Uses 1 " + boostItem.label + " from your stockpiles: all production (growth speed) runs x" + Ext.boostMultiplier.ToString("0.#") + " for " + Ext.boostDurationTicks.ToStringTicksToPeriod() + ". Power and nutrition use rise with the speed.",
                    icon = Building_GrowthVat.InsertEmbryoIcon.Texture,
                    action = TryStartBoost
                };
                if (BoostActive)
                {
                    boost.Disable("Already boosted, " + BoostRemainingText() + " left.");
                }
                else if (!Operational)
                {
                    boost.Disable("The center has no power.");
                }
                else if (Map == null || Map.resourceCounter.GetCount(boostItem) < 1)
                {
                    boost.Disable("No " + boostItem.label + " in storage.");
                }
                yield return boost;
            }
        }

        // ---------- upgrades and boost (paid from the colony's stockpiles) ----------

        private string BoostRemainingText()
        {
            return (boostEndTick - Find.TickManager.TicksGame).ToStringTicksToPeriod();
        }

        private static string CostText(List<ThingDefCountClass> cost)
        {
            if (cost == null || cost.Count == 0)
            {
                return "free";
            }
            return string.Join(", ", cost.Select(c => c.count + " " + (c.thingDef == null ? "?" : c.thingDef.label)).ToArray());
        }

        // Returns null when everything is in storage, otherwise a description of what is missing.
        private string MissingText(List<ThingDefCountClass> cost)
        {
            if (cost == null || Map == null)
            {
                return null;
            }
            List<string> missing = new List<string>();
            foreach (ThingDefCountClass c in cost)
            {
                if (c.thingDef == null)
                {
                    continue;
                }
                int have = Map.resourceCounter.GetCount(c.thingDef);
                if (have < c.count)
                {
                    missing.Add((c.count - have) + " " + c.thingDef.label);
                }
            }
            return missing.Count == 0 ? null : string.Join(", ", missing.ToArray());
        }

        // Takes items out of the stockpiles. Call MissingText first.
        private void ConsumeFromStorage(ThingDef def, int count)
        {
            int remaining = count;
            foreach (Thing thing in Map.listerThings.ThingsOfDef(def).ToList())
            {
                if (remaining <= 0)
                {
                    break;
                }
                if (thing.Destroyed || !thing.Spawned || thing.IsForbidden(Faction.OfPlayer) || !thing.IsInAnyStorage())
                {
                    continue;
                }
                int take = Math.Min(remaining, thing.stackCount);
                Thing part = thing.SplitOff(take);
                part.Destroy();
                remaining -= take;
            }
        }

        private void TryBuyUpgrade()
        {
            List<UpgradeTier> tiers = Tiers;
            if (upgradeLevel >= tiers.Count || Map == null)
            {
                return;
            }
            UpgradeTier next = tiers[upgradeLevel];
            if (MissingText(next.cost) != null)
            {
                Messages.Message("Not enough materials for the upgrade.", this, MessageTypeDefOf.RejectInput, false);
                return;
            }
            if (next.cost != null)
            {
                foreach (ThingDefCountClass c in next.cost)
                {
                    if (c.thingDef == null)
                    {
                        continue;
                    }
                    ConsumeFromStorage(c.thingDef, c.count);
                }
            }
            upgradeLevel++;
            Messages.Message("Cloning center upgraded: " + next.label + " (growth speed now x" + SpeedFactor.ToString("0.0") + ").", this, MessageTypeDefOf.PositiveEvent, false);
        }

        private void TryStartBoost()
        {
            ThingDef boostItem = Ext.boostItem;
            if (boostItem == null || Map == null || BoostActive || !Operational)
            {
                return;
            }
            if (Map.resourceCounter.GetCount(boostItem) < 1)
            {
                Messages.Message("No " + boostItem.label + " in storage.", this, MessageTypeDefOf.RejectInput, false);
                return;
            }
            ConsumeFromStorage(boostItem, 1);
            boostEndTick = Find.TickManager.TicksGame + Ext.boostDurationTicks;
            Messages.Message("Cloning center boosted: x" + Ext.boostMultiplier.ToString("0.#") + " speed for " + Ext.boostDurationTicks.ToStringTicksToPeriod() + ".", this, MessageTypeDefOf.PositiveEvent, false);
        }

        private void EjectTemplates()
        {
            if (Map == null)
            {
                return;
            }
            IntVec3 dropCell = GenAdj.CellsAdjacent8Way(this).FirstOrDefault(c => c.InBounds(Map) && c.Standable(Map));
            if (!dropCell.IsValid)
            {
                dropCell = Position;
            }
            innerContainer.TryDropAll(dropCell, Map, ThingPlaceMode.Near);
            orders.Clear();
        }

        // ---------- inspector ----------

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder();
            string baseText = base.GetInspectString();
            if (!baseText.NullOrEmpty())
            {
                sb.AppendLine(baseText);
            }
            sb.AppendLine("Linked growth vats: " + cachedVats.Count);
            sb.AppendLine("Growth speed: x" + SpeedFactor.ToString("0.0") + " (active accelerators: " + ActiveModules + ")" /* upgrades disabled: " upgrade level " + upgradeLevel + "/" + Tiers.Count */);
            if (BoostActive)
            {
                sb.AppendLine("Boost active: " + BoostRemainingText() + " left");
            }
            sb.AppendLine("Nutrition tank: " + storedNutrition.ToString("0.#") + " / " + NutritionCapacity.ToString("0") + (feedVats ? "" : " (not feeding vats)"));
            sb.AppendLine("DNA templates inside: " + innerContainer.Count);
            sb.Append("Orders queued: " + orders.Count);
            return sb.ToString();
        }

        // ---------- save/load and holder ----------

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref innerContainer, "innerContainer", this);
            Scribe_Collections.Look(ref orders, "orders", LookMode.Deep);
            Scribe_Values.Look(ref upgradeLevel, "upgradeLevel", 0);
            Scribe_Values.Look(ref boostEndTick, "boostEndTick", -1);
            Scribe_Values.Look(ref storedNutrition, "storedNutrition", 0f);
            Scribe_Values.Look(ref feedVats, "feedVats", true);
            Scribe_Values.Look(ref autoRefill, "autoRefill", false);
            Scribe_Collections.Look(ref allowedFoods, "allowedFoods", LookMode.Def);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (innerContainer == null)
                {
                    innerContainer = new ThingOwner<Thing>(this);
                }
                if (orders == null)
                {
                    orders = new List<CloneOrder>();
                }
            }
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            if (mode != DestroyMode.WillReplace && innerContainer != null && Map != null)
            {
                innerContainer.TryDropAll(Position, Map, ThingPlaceMode.Near);
            }
            base.DeSpawn(mode);
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return innerContainer;
        }
    }
}
