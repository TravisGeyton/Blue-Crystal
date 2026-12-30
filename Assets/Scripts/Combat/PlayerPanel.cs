using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// The player-control panel under the grid (player control pass 1): the active PC, their PD / Rallies / conditions,
    /// the action economy left, their abilities with cooldown state, and the action buttons. It only reads the runner and
    /// posts HumanPlayer commands — every rule stays in CombatRunner.
    /// </summary>
    public class PlayerPanel : MonoBehaviour
    {
        static Color C(string hex) { ColorUtility.TryParseHtmlString("#" + hex, out Color c); return c; }
        static readonly Color PANEL = C("1C2B3A"), HEADER = C("162330"), GOLD = C("FFD700"), TEAL = C("44DDCC"),
                              LGREY = C("B0BEC5"), DGREY = C("607080"), AMBER = C("FFAA44"), GREEN = C("44CC88"),
                              RED = C("FF4444"), BTN = C("2A3F55"), BTN_OFF = C("1A2633"), BTN_ON = C("3F6A8F");

        CombatRunner _runner;
        HumanPlayer  _human;
        Font         _font;

        Text _who, _budget, _conds, _hint;
        RectTransform _buttonRow, _abilityGrid;
        readonly List<GameObject> _abilityButtons = new List<GameObject>();
        readonly Dictionary<string, Button> _buttons = new Dictionary<string, Button>();

        public void Init(CombatRunner runner, HumanPlayer human, Font font)
        {
            _runner = runner; _human = human; _font = font;
            Build();
            _human.TurnStarted += _ => Refresh();
            _human.TurnEnded   += _ => Refresh();
            _human.Changed     += Refresh;
            Refresh();
        }

        // ── Build ─────────────────────────────────────────────────────────────

        void Build()
        {
            var root = (RectTransform)transform;
            var vl = root.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(10, 10, 8, 8); vl.spacing = 6;
            vl.childControlWidth = vl.childControlHeight = true; vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;

            var top = Row(root, "Top", 26);
            _who    = Label(top, "Who", "", 16, TEAL, true, 1);
            _budget = Label(top, "Budget", "", 15, LGREY, true, 0, 380); _budget.alignment = TextAnchor.MiddleRight;
            _conds  = Label(Row(root, "Conds", 18), "C", "", 13, AMBER, false, 1);

            _buttonRow = Row(root, "Buttons", 32);
            var hl = _buttonRow.GetComponent<HorizontalLayoutGroup>(); hl.spacing = 6;
            AddButton("End Turn", () => Post(CommandKind.EndTurn), 110);

            _abilityGrid = new GameObject("Abilities", typeof(RectTransform)).GetComponent<RectTransform>();
            _abilityGrid.SetParent(root, false);
            var gl = _abilityGrid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(232, 28); gl.spacing = new Vector2(6, 5);
            var le = _abilityGrid.gameObject.AddComponent<LayoutElement>(); le.flexibleHeight = 1; le.minHeight = 64;

            _hint = Label(Row(root, "Hint", 22), "H", "", 13, LGREY, false, 1);
        }

        RectTransform Row(RectTransform parent, string name, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var hl = go.AddComponent<HorizontalLayoutGroup>();
            hl.childControlWidth = hl.childControlHeight = true; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true; hl.spacing = 10;
            var le = go.AddComponent<LayoutElement>(); le.minHeight = le.preferredHeight = h;
            return (RectTransform)go.transform;
        }

        Text Label(RectTransform parent, string name, string text, int size, Color col, bool bold, float flex, float width = 0)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = _font; t.text = text; t.fontSize = size; t.color = col; t.supportRichText = false;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal; t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            var le = go.AddComponent<LayoutElement>(); le.flexibleWidth = flex; if (width > 0) le.minWidth = le.preferredWidth = width;
            return t;
        }

        Button MakeButton(Transform parent, string label, System.Action onClick, float width)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>(); img.color = BTN;
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            var colors = b.colors; colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f); colors.disabledColor = new Color(0.55f, 0.55f, 0.55f); b.colors = colors;
            b.onClick.AddListener(() => onClick());
            if (width > 0) { var le = go.AddComponent<LayoutElement>(); le.minWidth = le.preferredWidth = width; }
            var tgo = new GameObject("T", typeof(RectTransform)); tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform; trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = new Vector2(6, 0); trt.offsetMax = new Vector2(-6, 0);
            var t = tgo.AddComponent<Text>(); t.font = _font; t.text = label; t.fontSize = 13; t.color = Color.white; t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate; t.supportRichText = false;
            return b;
        }

        void AddButton(string label, System.Action onClick, float width) => _buttons[label] = MakeButton(_buttonRow, label, onClick, width);

        void SetButton(string label, bool on, string text = null)
        {
            if (!_buttons.TryGetValue(label, out var b)) return;
            b.interactable = on;
            if (text != null) b.GetComponentInChildren<Text>().text = text;
        }

        // ── State ─────────────────────────────────────────────────────────────

        void Post(CommandKind k) => _human.Post(PlayerCommand.Of(k));

        void Refresh()
        {
            if (_who == null) return;
            var a = _runner.HumanActor;
            if (a == null)
            {
                _who.text = "Waiting…";
                _budget.text = "";
                _conds.text = "";
                _hint.text = "The monsters are acting.";
                foreach (var b in _buttons.Values) b.interactable = false;
                ClearAbilities();
                return;
            }
            _who.text = $"{a.Name}    PD {a.CurrentPD}/{a.MaxPD}{(a.Shielding > 0 ? $" (+{a.Shielding} shield)" : "")}    Rallies {a.Rallies}" +
                        $"    Heroic Opp. {a.HeroicOpportunities}    Speed {a.EffectiveSpeed}";
            _budget.text = $"{Chip("STANDARD", _runner.StandardLeft)}   {Chip("MOVE", _runner.MoveLeft)}   {Chip("SIMPLE", _runner.SimpleLeft)}";
            _conds.text = a.Conditions.Count > 0 ? "Conditions: " + string.Join(", ", a.Conditions.Select(c => c.ToString())) : "No conditions";
            SetButton("End Turn", true);
            BuildAbilities(a);
            _hint.text = "Your turn. End Turn when done.";
        }

        static string Chip(string name, bool left) => left ? $"[{name}]" : $" {name.ToLowerInvariant()} ";

        void ClearAbilities()
        {
            foreach (var g in _abilityButtons) Destroy(g);
            _abilityButtons.Clear();
        }

        void BuildAbilities(Combatant a)
        {
            ClearAbilities();
            foreach (var ab in _runner.AbilitiesOf(a))
            {
                string why = _runner.WhyNot(a, ab);
                string act = ab.Action == "Standard" ? "Std" : ab.Action;
                string label = $"{ab.Name} · {act}{(ab.CooldownType != "AtWill" ? $" · {ab.CooldownType}" : "")}" + (why != null ? $"  ({why})" : "");
                var b = MakeButton(_abilityGrid, label, () => { }, 0);
                b.interactable = false;   // step 1: shown, not yet usable
                ((Image)b.targetGraphic).color = why == null ? BTN_ON : BTN_OFF;
                _abilityButtons.Add(b.gameObject);
            }
        }
    }
}
