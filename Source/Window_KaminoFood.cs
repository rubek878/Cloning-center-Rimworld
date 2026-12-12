using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace KaminoCloning
{
    // Lets the player tick which foods the cloning center may take from the stockpiles.
    // Foods are sorted into the same categories as in the vanilla storage settings (raw food, meat, meals ...).
    public class Window_KaminoFood : Window
    {
        private const float RowHeight = 28f;

        private class Group
        {
            public ThingCategoryDef category;
            public string label;
            public List<ThingDef> foods = new List<ThingDef>();
        }

        private readonly Building_KaminoFacility facility;
        private readonly List<Group> groups = new List<Group>();
        private readonly HashSet<ThingCategoryDef> collapsed = new HashSet<ThingCategoryDef>();
        private Vector2 scroll;

        public Window_KaminoFood(Building_KaminoFacility facility)
        {
            this.facility = facility;
            BuildGroups(Building_KaminoFacility.AllFoodChoices());
            doCloseX = true;
            draggable = true;
            forcePause = false;
            absorbInputAroundWindow = false;
            closeOnClickedOutside = false;
            optionalTitle = "Cloning center: food for the nutrition tank";
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(480f, 600f); }
        }

        // Puts every food into its most specific thing category and orders the groups like the vanilla category tree.
        private void BuildGroups(List<ThingDef> foods)
        {
            Dictionary<ThingCategoryDef, Group> byCategory = new Dictionary<ThingCategoryDef, Group>();
            Group other = new Group { category = null, label = "Other" };
            foreach (ThingDef food in foods)
            {
                ThingCategoryDef cat = food.thingCategories != null && food.thingCategories.Count > 0 ? food.thingCategories[0] : null;
                if (cat == null)
                {
                    other.foods.Add(food);
                    continue;
                }
                Group g;
                if (!byCategory.TryGetValue(cat, out g))
                {
                    g = new Group { category = cat, label = cat.LabelCap };
                    byCategory[cat] = g;
                }
                g.foods.Add(food);
            }

            // Vanilla tree order: walk the whole category tree from the Foods root and keep the categories we have.
            List<ThingCategoryDef> order = new List<ThingCategoryDef>();
            ThingCategoryDef root = ThingCategoryDefOf.Foods;
            if (root != null)
            {
                Walk(root, order);
            }
            foreach (ThingCategoryDef cat in order)
            {
                Group g;
                if (byCategory.TryGetValue(cat, out g))
                {
                    groups.Add(g);
                    byCategory.Remove(cat);
                }
            }
            foreach (Group g in byCategory.Values.OrderBy(x => x.label))
            {
                groups.Add(g);
            }
            if (other.foods.Count > 0)
            {
                groups.Add(other);
            }
            foreach (Group g in groups)
            {
                g.foods = g.foods.OrderBy(f => f.label).ToList();
            }
        }

        private static void Walk(ThingCategoryDef cat, List<ThingCategoryDef> order)
        {
            order.Add(cat);
            if (cat.childCategories != null)
            {
                foreach (ThingCategoryDef child in cat.childCategories)
                {
                    Walk(child, order);
                }
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (facility == null || facility.Destroyed)
            {
                Close();
                return;
            }

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            if (Widgets.ButtonText(new Rect(0f, 0f, 110f, 28f), "Defaults"))
            {
                facility.ResetFoods();
            }
            if (Widgets.ButtonText(new Rect(116f, 0f, 110f, 28f), "None"))
            {
                facility.ClearFoods();
            }
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(232f, 2f, inRect.width - 232f, 28f), "Cheaper foods are used first.");
            Text.Font = GameFont.Small;

            float total = 0f;
            foreach (Group g in groups)
            {
                total += RowHeight + (collapsed.Contains(g.category) && g.category != null ? 0f : g.foods.Count * RowHeight);
            }

            Rect outRect = new Rect(0f, 36f, inRect.width, inRect.height - 36f);
            Widgets.DrawMenuSection(outRect);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 18f, total);
            Widgets.BeginScrollView(outRect.ContractedBy(2f), ref scroll, viewRect);
            float y = 0f;
            foreach (Group g in groups)
            {
                bool isCollapsed = g.category != null && collapsed.Contains(g.category);
                Rect header = new Rect(0f, y, viewRect.width, RowHeight);
                Widgets.DrawHighlight(header);
                // fold arrow
                Rect arrow = new Rect(4f, y + 5f, 18f, 18f);
                Widgets.DrawTextureFitted(arrow, isCollapsed ? TexButton.Reveal : TexButton.Collapse, 1f);
                if (Widgets.ButtonInvisible(new Rect(0f, y, viewRect.width - 120f, RowHeight)) && g.category != null)
                {
                    if (isCollapsed) { collapsed.Remove(g.category); } else { collapsed.Add(g.category); }
                }
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(28f, y, viewRect.width - 150f, RowHeight), g.label + " (" + g.foods.Count(f => facility.FoodAllowed(f)) + "/" + g.foods.Count + ")");
                Text.Anchor = TextAnchor.UpperLeft;
                if (Widgets.ButtonText(new Rect(viewRect.width - 116f, y + 2f, 54f, RowHeight - 4f), "All"))
                {
                    foreach (ThingDef f in g.foods) { facility.SetFoodAllowed(f, true); }
                }
                if (Widgets.ButtonText(new Rect(viewRect.width - 58f, y + 2f, 54f, RowHeight - 4f), "None"))
                {
                    foreach (ThingDef f in g.foods) { facility.SetFoodAllowed(f, false); }
                }
                y += RowHeight;
                if (isCollapsed)
                {
                    continue;
                }
                for (int i = 0; i < g.foods.Count; i++)
                {
                    ThingDef food = g.foods[i];
                    Rect row = new Rect(0f, y, viewRect.width, RowHeight);
                    if (i % 2 == 1)
                    {
                        Widgets.DrawLightHighlight(row);
                    }
                    bool allowed = facility.FoodAllowed(food);
                    bool before = allowed;
                    Widgets.ThingIcon(new Rect(26f, y + 2f, 24f, 24f), food);
                    Widgets.CheckboxLabeled(new Rect(56f, y, row.width - 56f, RowHeight),
                        food.LabelCap + "  (" + food.GetStatValueAbstract(StatDefOf.Nutrition).ToString("0.##") + " nutrition)", ref allowed);
                    if (allowed != before)
                    {
                        facility.SetFoodAllowed(food, allowed);
                    }
                    y += RowHeight;
                }
            }
            Widgets.EndScrollView();
        }
    }
}
