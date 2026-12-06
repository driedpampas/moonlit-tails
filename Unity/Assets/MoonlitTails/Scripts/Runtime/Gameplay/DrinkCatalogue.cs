using System.Collections.Generic;
using System.Text;
using MoonlitTails.Drinks;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// In-world VR paged drink catalogue board: browse all bar recipes (Signatures + Days 1–5) and the ingredient
    /// reference chart using poke buttons, or jump straight to the current customer's ordered drink.
    /// </summary>
    public class DrinkCatalogue : MonoBehaviour
    {
        const int RecipesPerPage = 4;
        const int IngredientsPerPage = 8;
        const float ButtonCooldown = 0.25f;

        static readonly string[] SectionNames =
        {
            "Signatures", "Day 1", "Day 2", "Day 3", "Day 4", "Day 5", "Ingredients",
        };

        [Header("Scene")]
        [SerializeField] DrinkGame game;

        [Header("Board Text")]
        [SerializeField] TMP_Text header;
        [SerializeField] TMP_Text body;
        [SerializeField] TMP_Text footer;

        [Header("Buttons")]
        [SerializeField] XRBaseInteractable prevButton;
        [SerializeField] XRBaseInteractable nextButton;
        [SerializeField] XRBaseInteractable sectionButton;
        [SerializeField] XRBaseInteractable orderButton;

        readonly List<DrinkRecipe>[] sections = new List<DrinkRecipe>[6];
        readonly List<Ingredient> allIngredients = new List<Ingredient>();

        int sectionIndex;
        int pageIndex;
        bool buttonsHooked;
        float cooldownUntil;
        int shownHash = int.MinValue;

        public string CurrentSectionName => SectionNames[sectionIndex];
        public int PageIndex => pageIndex;
        public int PageCount => TotalPages(sectionIndex);
        public string BodyText => body ? body.text : "";
        public Transform PrevButtonObject => prevButton ? prevButton.transform : null;
        public Transform NextButtonObject => nextButton ? nextButton.transform : null;
        public Transform SectionButtonObject => sectionButton ? sectionButton.transform : null;
        public Transform OrderButtonObject => orderButton ? orderButton.transform : null;

        void Awake()
        {
            for (int i = 0; i < sections.Length; i++) sections[i] = new List<DrinkRecipe>();
            foreach (var r in Recipes.All)
            {
                if (r.Day >= 0 && r.Day < sections.Length) sections[r.Day].Add(r);
            }
            allIngredients.AddRange(Ingredients.Bases);
            allIngredients.AddRange(Ingredients.Modifiers);
        }

        void OnEnable() => HookButtons(true);
        void OnDisable() => HookButtons(false);

        void Start()
        {
            HookButtons(true);
            Redraw();
        }

        void Update()
        {
            var cur = game ? game.CurrentOrder : null;
            string orderName = cur != null ? cur.Name : null;
            int hash = System.HashCode.Combine(sectionIndex, pageIndex, orderName);
            if (hash != shownHash) Redraw();
        }

        void HookButtons(bool on)
        {
            if (on == buttonsHooked) return;
            buttonsHooked = on;
            Bind(prevButton, OnPrev, on);
            Bind(nextButton, OnNext, on);
            Bind(sectionButton, OnSection, on);
            Bind(orderButton, OnOrder, on);
        }

        static void Bind(XRBaseInteractable b, UnityEngine.Events.UnityAction<SelectEnterEventArgs> cb, bool on)
        {
            if (!b) return;
            if (on) b.selectEntered.AddListener(cb); else b.selectEntered.RemoveListener(cb);
        }

        bool CanPress()
        {
            if (!isActiveAndEnabled || Time.time < cooldownUntil) return false;
            cooldownUntil = Time.time + ButtonCooldown;
            return true;
        }

        void OnPrev(SelectEnterEventArgs _) { if (CanPress()) { BarAudio.PlayClick(); PrevPage(); } }
        void OnNext(SelectEnterEventArgs _) { if (CanPress()) { BarAudio.PlayClick(); NextPage(); } }
        void OnSection(SelectEnterEventArgs _) { if (CanPress()) { BarAudio.PlayClick(); NextSection(); } }
        void OnOrder(SelectEnterEventArgs _) { if (CanPress()) { if (JumpToCurrentOrder()) BarAudio.PlayClick(); else BarAudio.PlayError(); } }

        public void PrevPage()
        {
            int pages = TotalPages(sectionIndex);
            pageIndex = (pageIndex - 1 + pages) % pages;
            Redraw();
        }

        public void NextPage()
        {
            int pages = TotalPages(sectionIndex);
            pageIndex = (pageIndex + 1) % pages;
            Redraw();
        }

        public void NextSection()
        {
            sectionIndex = (sectionIndex + 1) % SectionNames.Length;
            pageIndex = 0;
            Redraw();
        }

        /// <summary>Jumps straight to the section and page containing the active customer's ordered drink.</summary>
        public bool JumpToCurrentOrder()
        {
            var cur = game ? game.CurrentOrder : null;
            if (cur == null || string.IsNullOrEmpty(cur.Name)) return false;
            for (int s = 0; s < sections.Length; s++)
            {
                var list = sections[s];
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Name != cur.Name) continue;
                    sectionIndex = s;
                    pageIndex = i / RecipesPerPage;
                    Redraw();
                    return true;
                }
            }
            return false;
        }

        int TotalPages(int sec)
        {
            if (sec == SectionNames.Length - 1)
                return Mathf.Max(1, (allIngredients.Count + IngredientsPerPage - 1) / IngredientsPerPage);
            int count = sections[sec].Count;
            return Mathf.Max(1, (count + RecipesPerPage - 1) / RecipesPerPage);
        }

        void Redraw()
        {
            var cur = game ? game.CurrentOrder : null;
            string orderName = cur != null ? cur.Name : null;
            shownHash = System.HashCode.Combine(sectionIndex, pageIndex, orderName);

            int pages = TotalPages(sectionIndex);
            if (pageIndex >= pages) pageIndex = 0;

            if (header)
            {
                header.text = $"<b>DRINK CATALOGUE</b>  <color=#FFE699>{SectionNames[sectionIndex]}</color>  <size=75%>({pageIndex + 1}/{pages})</size>";
            }

            if (body)
            {
                body.text = sectionIndex == SectionNames.Length - 1
                    ? FormatIngredientsPage()
                    : FormatRecipesPage(orderName);
            }

            if (footer)
            {
                string active = string.IsNullOrEmpty(orderName) ? "No active order" : $"Current order: <color=#FFE699><b>{orderName}</b></color>";
                footer.text = $"{active}  <size=75%>·  Shaker = Mixed  ·  Stir Cup = Layered</size>";
            }
        }

        string FormatRecipesPage(string activeOrderName)
        {
            var list = sections[sectionIndex];
            int start = pageIndex * RecipesPerPage;
            int end = Mathf.Min(start + RecipesPerPage, list.Count);
            var sb = new StringBuilder();
            for (int i = start; i < end; i++)
            {
                var r = list[i];
                bool isCurrent = activeOrderName != null && r.Name == activeOrderName;
                string mark = isCurrent ? "<color=#FFD966>> " : "";
                string markEnd = isCurrent ? "</color>" : "";
                string cold = r.Cold ? "Cold" : "No ice";
                string garnish = r.Color ?? "No garnish";
                string stats = $"<color=#E0A070>B{GameVisuals.Signed(r.Stats.Bitter)}</color> " +
                               $"<color=#FF9CC8>Sw{GameVisuals.Signed(r.Stats.Sweet)}</color> " +
                               $"<color=#E5EC70>So{GameVisuals.Signed(r.Stats.Sour)}</color>";
                sb.AppendLine($"{mark}<b>{i + 1}. {r.Name}</b>{markEnd}  <size=78%>[{r.Method} · {r.GlassVariant} · {cold} · {garnish}]  {stats}</size>");
                sb.AppendLine($"<size=75%><color=#D8D8D8>   {r.Steps}</color></size>");
                if (i < end - 1) sb.AppendLine("<size=35%> </size>");
            }
            return sb.ToString();
        }

        string FormatIngredientsPage()
        {
            int start = pageIndex * IngredientsPerPage;
            int end = Mathf.Min(start + IngredientsPerPage, allIngredients.Count);
            var sb = new StringBuilder();
            for (int i = start; i < end; i++)
            {
                var ing = allIngredients[i];
                var t = ing.Taste;
                string kind = ing.Kind == IngredientKind.Base ? "Base" : "Mod";
                sb.AppendLine(
                    $"<b>{ing.DisplayName}</b> <size=75%>({kind}, density {t.BaseValue})</size>  " +
                    $"<color=#E0A070>B{GameVisuals.Signed(t.Bitter)}</color>  " +
                    $"<color=#FF9CC8>Sw{GameVisuals.Signed(t.Sweet)}</color>  " +
                    $"<color=#E5EC70>So{GameVisuals.Signed(t.Sour)}</color>");
            }
            return sb.ToString();
        }
    }
}
