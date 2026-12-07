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
        readonly List<Transform> bands = new List<Transform>();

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
                body.text = sectionIndex == SectionNames.Length - 1 ? FormatIngredientsPage() : FormatRecipesPage(orderName);
                DrawBands();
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
                string row =
                    $"{mark}<b>{i + 1}. {r.Name}</b>{markEnd}  <size=78%>[{r.Method} · {r.GlassVariant} · {cold} · {garnish}]</size>" +
                    Stats(r.Stats, RecipeColumns) + "\n" +
                    $"<size=75%><color=#D8D8D8>   {r.Steps}</color></size>";
                sb.AppendLine(Striped(row, i - start));
                if (i < end - 1) sb.AppendLine("<size=35%> </size>");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Every other row (the 1st, 3rd, ...) sits on a faint band in the buttons' blue, so it's easy to follow a row
        /// from the name to its stats. The bands are quads just behind the text, one per row marked by <see cref="Striped"/>
        /// (a recipe's band covers both its lines), made the first time they're needed.
        /// </summary>
        void DrawBands()
        {
            int count = 0;
            body.ForceMeshUpdate();
            var info = body.textInfo;
            var rect = body.rectTransform.rect;
            float behind = 0.001f / Mathf.Max(1e-4f, Mathf.Abs(body.transform.lossyScale.z));   // 1 mm behind the text
            for (int k = 0; k < info.linkCount; k++)
            {
                var link = info.linkInfo[k];
                if (link.GetLinkID() != BandLink || link.linkTextLength == 0) continue;
                int first = info.characterInfo[link.linkTextfirstCharacterIndex].lineNumber;
                int last = info.characterInfo[link.linkTextfirstCharacterIndex + link.linkTextLength - 1].lineNumber;
                float top = info.lineInfo[first].ascender, bottom = info.lineInfo[last].descender;
                float pad = 0.1f * (info.lineInfo[first].ascender - info.lineInfo[first].descender);
                var band = Band(count++);
                if (!band) break;
                band.localPosition = new Vector3(rect.center.x, (top + bottom) * 0.5f, behind);
                band.localRotation = Quaternion.identity;
                band.localScale = new Vector3(rect.width + 2f * pad, top - bottom + pad, 1f);
                band.gameObject.SetActive(true);
            }
            for (int i = count; i < bands.Count; i++) bands[i].gameObject.SetActive(false);
        }

        const float BandAlpha = 0.18f;   // how strong the bands are: just enough to tell the rows apart
        Material bandLook;

        Transform Band(int i)
        {
            if (!bandLook)
            {
                // the see-through label backdrop, in the colour of the Prev button
                var seeThrough = Resources.Load<Material>("Moonlit/LabelBackdrop");
                Color blue = new Color(0.35f, 0.3f, 0.6f);
                if (prevButton)
                    foreach (var r in prevButton.GetComponentsInChildren<MeshRenderer>(true))
                        if (!r.GetComponent<TMP_Text>() && r.sharedMaterial && r.sharedMaterial.HasProperty("_BaseColor")) { blue = r.sharedMaterial.GetColor("_BaseColor"); break; }
                if (!seeThrough) return null;
                bandLook = new Material(seeThrough) { name = "Catalogue Row Band" };
                blue.a = BandAlpha;
                bandLook.SetColor("_BaseColor", blue);
            }
            while (bands.Count <= i)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "Row Band";
                Destroy(go.GetComponent<Collider>());
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = bandLook;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.transform.SetParent(body.transform, false);
                bands.Add(go.transform);
            }
            return bands[i];
        }

        void OnDestroy() { if (bandLook) Destroy(bandLook); }

        /// <summary>A stat as "+1", "-1" or " 0", every character the same width, so the numbers line up in a column.</summary>
        // where the bitter, sweet and sour columns start, as a share of the board's width
        static readonly int[] IngredientColumns = { 58, 72, 86 };
        static readonly int[] RecipeColumns = { 74, 83, 92 };

        /// <summary>The three stats, each in its own column so they line up from row to row.</summary>
        static string Stats(Taste t, int[] at) =>
            $"<pos={at[0]}%>{GameVisuals.BitterIcon}<color=#E0A070>{Number(t.Bitter)}</color>" +
            $"<pos={at[1]}%>{GameVisuals.SweetIcon}<color=#FF9CC8>{Number(t.Sweet)}</color>" +
            $"<pos={at[2]}%>{GameVisuals.SourIcon}<color=#E5EC70>{Number(t.Sour)}</color>";

        /// <summary>Every other row (the 1st, 3rd, ...) is marked to get a band behind it (<see cref="DrawBands"/>).</summary>
        static string Striped(string row, int n) => n % 2 == 0 ? $"<link=\"{BandLink}\">{row}</link>" : row;
        const string BandLink = "band";

        static string Number(int v) => $"<mspace=0.6em>{(v == 0 ? " 0" : GameVisuals.Signed(v))}</mspace>";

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
                // the three stats in fixed columns on the right, the numbers in fixed-width digits so they line up
                string line = $"<b>{ing.DisplayName}</b> <size=75%>({kind}, density {t.BaseValue})</size>" + Stats(t, IngredientColumns);
                sb.AppendLine(Striped(line, i - start));
            }
            return sb.ToString();
        }
    }
}
