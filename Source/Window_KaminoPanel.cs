using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace KaminoCloning
{
    // The facility's control window: the order queue (view, add, reorder, remove) and what every vat is doing.
    public class Window_KaminoPanel : Window
    {
        private const float RowHeight = 30f;
        private static readonly int[] CountChoices = { 1, 2, 4, 6, 10, 20, -1 };

        private readonly Building_KaminoFacility facility;
        private Vector2 ordersScroll;
        private Vector2 vatsScroll;

        // The "new order" form.
        private KaminoSample newTemplate;
        private CloneVariantDef newVariant;
        private int newCount = 1;
        private bool newNoTraits;

        public Window_KaminoPanel(Building_KaminoFacility facility)
        {
            this.facility = facility;
            doCloseX = true;
            draggable = true;
            forcePause = false;
            absorbInputAroundWindow = false;
            closeOnClickedOutside = false;
            preventCameraMotion = false;
            optionalTitle = "Cloning center";
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(760f, 680f); }
        }

        private static string CountLabel(int count)
        {
            return count < 0 ? "endless" : count + " clone" + (count == 1 ? "" : "s");
        }

        private static string VariantLabel(CloneVariantDef variant)
        {
            return variant == null ? "standard" : variant.LabelCap.ToString();
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (facility == null || facility.Destroyed || !facility.Spawned)
            {
                Close();
                return;
            }

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            float y = 0f;

            // ----- summary -----
            Widgets.Label(new Rect(0f, y, inRect.width, 24f),
                "Growth speed x" + facility.SpeedFactor.ToString("0.0") + " (+ accelerators)"
                + "   |   boost: " + facility.BoostText
                + "   |   nutrition tank " + facility.StoredNutrition.ToString("0.#") + " / " + facility.NutritionCapacity.ToString("0")
                + "   |   vats " + facility.LinkedVats.Count());
            y += 28f;

            // ----- order queue -----
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, inRect.width, 30f), "Order queue (top order is made first)");
            Text.Font = GameFont.Small;
            y += 32f;

            float queueHeight = 190f;
            DrawOrders(new Rect(0f, y, inRect.width, queueHeight));
            y += queueHeight + 8f;

            // ----- new order -----
            DrawNewOrder(new Rect(0f, y, inRect.width, 84f));
            y += 92f;

            // ----- vats -----
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, y, inRect.width, 30f), "Growth vats");
            Text.Font = GameFont.Small;
            y += 32f;
            DrawVats(new Rect(0f, y, inRect.width, inRect.height - y));

            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawOrders(Rect outRect)
        {
            Widgets.DrawMenuSection(outRect);
            List<CloneOrder> orders = facility.Orders;
            if (orders.Count == 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(outRect, "No orders. Insert a DNA template into the cloning center and add an order below.");
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            Rect viewRect = new Rect(0f, 0f, outRect.width - 18f, orders.Count * RowHeight);
            Widgets.BeginScrollView(outRect.ContractedBy(2f), ref ordersScroll, viewRect);
            int removeIndex = -1;
            int moveIndex = -1;
            int moveDelta = 0;
            for (int i = 0; i < orders.Count; i++)
            {
                CloneOrder order = orders[i];
                Rect row = new Rect(0f, i * RowHeight, viewRect.width, RowHeight);
                if (i % 2 == 1)
                {
                    Widgets.DrawLightHighlight(row);
                }

                float x = 4f;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(x, row.y, 22f, RowHeight), (i + 1) + ".");
                x += 24f;

                bool templateOk = order.template != null && facility.Templates.Contains(order.template);
                string donor = templateOk ? Building_KaminoFacility.DonorName(order.template) : "template missing";
                Widgets.Label(new Rect(x, row.y, 150f, RowHeight), donor);
                x += 154f;

                CloneOrder capturedOrder = order;
                if (Widgets.ButtonText(new Rect(x, row.y + 2f, 130f, RowHeight - 4f), VariantLabel(order.variant)))
                {
                    Find.WindowStack.Add(new FloatMenu(VariantOptions(facility, v => capturedOrder.variant = v)));
                }
                x += 134f;

                if (Widgets.ButtonText(new Rect(x, row.y + 2f, 100f, RowHeight - 4f), CountLabel(order.count)))
                {
                    Find.WindowStack.Add(new FloatMenu(CountOptions(c => capturedOrder.count = c)));
                }
                x += 104f;

                bool noTraits = order.noTraits;
                Widgets.CheckboxLabeled(new Rect(x, row.y + 3f, 110f, RowHeight - 6f), "no traits", ref noTraits);
                order.noTraits = noTraits;
                x += 114f;

                if (Widgets.ButtonText(new Rect(x, row.y + 2f, 30f, RowHeight - 4f), "^") && i > 0)
                {
                    moveIndex = i;
                    moveDelta = -1;
                }
                x += 32f;
                if (Widgets.ButtonText(new Rect(x, row.y + 2f, 30f, RowHeight - 4f), "v") && i < orders.Count - 1)
                {
                    moveIndex = i;
                    moveDelta = 1;
                }
                x += 32f;
                if (Widgets.ButtonText(new Rect(x, row.y + 2f, 30f, RowHeight - 4f), "X"))
                {
                    removeIndex = i;
                }
            }
            Widgets.EndScrollView();
            Text.Anchor = TextAnchor.UpperLeft;

            if (moveIndex >= 0)
            {
                facility.MoveOrder(moveIndex, moveDelta);
            }
            if (removeIndex >= 0)
            {
                facility.RemoveOrder(removeIndex);
            }
        }

        private void DrawNewOrder(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Rect inner = rect.ContractedBy(6f);
            List<KaminoSample> templates = facility.Templates.ToList();
            if (newTemplate == null || !templates.Contains(newTemplate))
            {
                newTemplate = templates.FirstOrDefault();
            }

            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(new Rect(inner.x, inner.y, 80f, 24f), "New order:");
            float x = inner.x + 84f;

            string templateLabel = newTemplate == null ? "no template" : Building_KaminoFacility.DonorName(newTemplate);
            if (Widgets.ButtonText(new Rect(x, inner.y, 150f, 24f), templateLabel))
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                foreach (KaminoSample template in templates)
                {
                    KaminoSample captured = template;
                    options.Add(new FloatMenuOption(Building_KaminoFacility.DonorName(captured) + " (" + captured.LabelCap + ")", () => newTemplate = captured));
                }
                if (options.Count == 0)
                {
                    options.Add(new FloatMenuOption("Nothing inside: right-click the cloning center with a colonist to insert a template", null));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            x += 154f;

            if (Widgets.ButtonText(new Rect(x, inner.y, 130f, 24f), VariantLabel(newVariant)))
            {
                Find.WindowStack.Add(new FloatMenu(VariantOptions(facility, v => newVariant = v)));
            }
            x += 134f;

            if (Widgets.ButtonText(new Rect(x, inner.y, 100f, 24f), CountLabel(newCount)))
            {
                Find.WindowStack.Add(new FloatMenu(CountOptions(c => newCount = c)));
            }
            x += 104f;

            Widgets.CheckboxLabeled(new Rect(x, inner.y, 110f, 24f), "no traits", ref newNoTraits);
            x += 114f;

            if (Widgets.ButtonText(new Rect(x, inner.y, inner.xMax - x, 24f), "Add order") && newTemplate != null)
            {
                facility.AddOrder(newTemplate, newVariant, newCount, newNoTraits);
            }

            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(inner.x, inner.y + 28f, inner.width, 24f),
                "Embryo to birth: ~" + facility.EstimatedEmbryoTicks(newVariant).ToStringTicksToPeriod()
                + " (best vat, current speed" + (facility.BoostFactor > 1f ? ", boost on" : "") + "); growing up in the vat comes after.");
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(inner.x, inner.y + 54f,  inner.width, 24f),
                "\"No traits\" removes all traits the donor passes on; the type's own traits are still added. Orders run top to bottom.");
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private void DrawVats(Rect outRect)
        {
            Widgets.DrawMenuSection(outRect);
            List<Building_GrowthVat> vats = facility.LinkedVats.ToList();
            if (vats.Count == 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(outRect, "No growth vats next to the cloning center.");
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            Rect viewRect = new Rect(0f, 0f, outRect.width - 18f, vats.Count * RowHeight);
            Widgets.BeginScrollView(outRect.ContractedBy(2f), ref vatsScroll, viewRect);
            Text.Anchor = TextAnchor.MiddleLeft;
            for (int i = 0; i < vats.Count; i++)
            {
                Building_GrowthVat vat = vats[i];
                Rect row = new Rect(0f, i * RowHeight, viewRect.width, RowHeight);
                if (i % 2 == 1)
                {
                    Widgets.DrawLightHighlight(row);
                }
                if (Widgets.ButtonInvisible(row))
                {
                    CameraJumper.TryJump(vat);
                }
                Widgets.Label(new Rect(6f, row.y, 90f, RowHeight), "Vat " + (i + 1));
                Widgets.Label(new Rect(100f, row.y, 420f, RowHeight), facility.VatStatus(vat));
                Widgets.Label(new Rect(520f, row.y, 200f, RowHeight), "nutrition " + vat.NutritionStored.ToString("0.0") + " / 10");
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.EndScrollView();
        }

        private static List<FloatMenuOption> VariantOptions(Building_KaminoFacility fac, System.Action<CloneVariantDef> set)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            options.Add(new FloatMenuOption("Standard clone (no extras) - embryo ~" + fac.EstimatedEmbryoTicks(null).ToStringTicksToPeriod(), () => set(null)));
            foreach (CloneVariantDef variant in DefDatabase<CloneVariantDef>.AllDefsListForReading)
            {
                CloneVariantDef captured = variant;
                options.Add(new FloatMenuOption(captured.LabelCap + " - embryo ~" + fac.EstimatedEmbryoTicks(captured).ToStringTicksToPeriod(), () => set(captured)));
            }
            return options;
        }

        private static List<FloatMenuOption> CountOptions(System.Action<int> set)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (int count in CountChoices)
            {
                int captured = count;
                options.Add(new FloatMenuOption(CountLabel(captured), () => set(captured)));
            }
            return options;
        }
    }
}
