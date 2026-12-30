using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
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

        /// <summary>What a click on the grid means right now.</summary>
        enum Mode { None, Move, Maneuver, Ability, Door }
        Mode _mode;
        CombatAbility _ability;            // Mode.Ability: the ability being aimed
        List<GridPosition> _area;          // Blast / Line: the squares under the pointer
        static readonly Color MARK_FOE = C("B03A2E"), MARK_ALLY = C("2EB06B"), MARK_AREA = C("FF7043");
        GridPosition? _pending;            // the square chosen, waiting for Confirm
        GridVisual _gv;
        static readonly Color MARK_MOVE = C("2E6BB0"), MARK_SEL = C("FFD700");

        public void Init(CombatRunner runner, HumanPlayer human, Font font)
        {
            _runner = runner; _human = human; _font = font;
            Build();
            _human.TurnStarted += _ => Refresh();
            _human.TurnEnded   += _ => Refresh();
            _human.Changed     += Refresh;
            _human.RestStarted += _ => Refresh();
            _human.RestEnded   += Refresh;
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
            AddButton("Move", () => Enter(Mode.Move), 80);
            AddButton("Combat Maneuver", () => Enter(Mode.Maneuver), 140);
            AddButton("Stand", () => Post(CommandKind.Stand), 70);
            AddButton("Open Door", () => Enter(Mode.Door), 100);
            AddButton("Defend", () => Post(CommandKind.Defend), 80);
            AddButton("Defiance", () => Post(CommandKind.Defiance), 90);
            AddButton("Heroic Opp.", () => Post(CommandKind.HeroicOpportunity), 110);
            AddButton("Confirm", Confirm, 80);
            AddButton("Cancel", Cancel, 70);
            AddButton("End Turn", () => Post(CommandKind.EndTurn), 110);
            AddButton("OAs: take", ToggleOAs, 110);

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

        void Post(CommandKind k) => Post(PlayerCommand.Of(k));
        void Post(PlayerCommand c) { ExitMode(); _human.Post(c); }

        void Update()
        {
            HookGrid();
            if (_mode != Mode.None && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Cancel();
        }

        /// <summary>Follow the grid's pointer events (the GridVisual is created with the first encounter).</summary>
        void HookGrid()
        {
            var gv = GridVisual.Instance;
            if (gv == null || gv == _gv) return;
            if (_gv != null) { _gv.CellClicked -= OnClick; _gv.CellRightClicked -= OnRightClick; _gv.CellHovered -= OnHover; }
            _gv = gv;
            _gv.CellClicked += OnClick; _gv.CellRightClicked += OnRightClick; _gv.CellHovered += OnHover;
        }

        // ── Modes: what the grid is for ───────────────────────────────────────

        void Enter(Mode m)
        {
            ExitMode();
            var a = _runner.HumanActor;
            if (a == null) return;
            _mode = m;
            var cells = Options(a);
            if (cells.Count == 0) { _hint.text = m == Mode.Move ? "Nowhere to move." : m == Mode.Door ? "No closed door next to you." : "No square for a Combat Maneuver."; _mode = Mode.None; return; }
            _gv?.Mark(cells, MARK_MOVE);
            _hint.text = m == Mode.Move ? "Move: click a highlighted square (difficult terrain costs 2; you pass through allies)."
                       : m == Mode.Door ? "Open Door: click the door — you step into it (Move Action + Simple Action) and it opens."
                                        : "Combat Maneuver: click an adjacent square — 1 space, no opportunity attacks.";
            RefreshButtons(a);
        }

        List<GridPosition> Options(Combatant a) => _mode switch
        {
            Mode.Move     => _runner.MoveOptions(a).Keys.ToList(),
            Mode.Maneuver => _runner.ManeuverOptions(a),
            Mode.Door     => _runner.DoorOptions(a),
            _             => new List<GridPosition>(),
        };

        void ExitMode()
        {
            _mode = Mode.None; _pending = null; _ability = null; _area = null;
            _gv?.ClearMarks();
        }

        void Cancel() { ExitMode(); Refresh(); }

        void ToggleOAs()
        {
            _human.TakeOpportunityAttacks = !_human.TakeOpportunityAttacks;
            SetButton("OAs: take", true, _human.TakeOpportunityAttacks ? "OAs: take" : "OAs: decline");
        }

        // ── Abilities: aim, preview, resolve ──────────────────────────────────

        bool AreaShape(CombatAbility ab) => ab.BlastSize > 0 || ab.LineLength > 0;

        void EnterAbility(CombatAbility ab)
        {
            ExitMode();
            var a = _runner.HumanActor;
            if (a == null || _runner.WhyNot(a, ab) != null) return;
            _mode = Mode.Ability; _ability = ab;
            if (ab.IsSelfUtility)
            {
                _pending = _runner.Grid.GetPosition(a);
                _hint.text = $"{ab.Name} ({ab.Action} Action, on yourself): Confirm. Esc cancels.";
            }
            else
            {
                var targets = _runner.ValidTargets(a, ab);
                if (ab.BurstRadius > 0) _gv?.Mark(CellsWithin(_runner.Grid.GetPosition(a), ab.BurstRadius), MARK_AREA);
                _gv?.Mark(targets.Select(t => _runner.Grid.GetPosition(t)), ab.AllyTarget ? MARK_ALLY : MARK_FOE);
                _hint.text = AreaShape(ab) ? $"{ab.Name}: point at the squares to fill ({(ab.BlastSize > 0 ? $"Blast {ab.BlastSize}" : $"Line {ab.LineLength}")}), click to attack."
                           : ab.AllyTarget ? $"{ab.Name}: click yourself or an ally in reach."
                           : ab.AreaBurst > 0 ? $"{ab.Name}: click the enemy to centre Area Burst {ab.AreaBurst} on."
                           : ab.BurstRadius > 0 ? $"{ab.Name}: Close Burst {ab.BurstRadius} — click any enemy in it to attack."
                           : $"{ab.Name}: hover a target for the odds, click to attack." + (ab.MaxTargets > 1 ? $" (up to {ab.MaxTargets} targets: the rest are picked for you)" : "");
            }
            RefreshButtons(a);
        }

        List<GridPosition> CellsWithin(GridPosition c, int r)
        {
            var g = _runner.Grid; var cells = new List<GridPosition>();
            for (int x = c.X - r; x <= c.X + r; x++) for (int y = c.Y - r; y <= c.Y + r; y++)
            { var p = new GridPosition(x, y); if (g.IsInBounds(p) && p != c) cells.Add(p); }
            return cells;
        }

        /// <summary>Blast: the placement holding the hovered square whose middle is nearest it. Line: toward the square.</summary>
        List<GridPosition> AreaFor(Combatant a, GridPosition p)
        {
            var g = _runner.Grid; var o = g.GetPosition(a);
            if (_ability.LineLength > 0) return p == o ? null : g.LineCells(o, p, _ability.LineLength);
            int n = _ability.BlastSize;
            return g.BlastPlacements(a, n).Where(cells => cells.Contains(p))
                    .OrderBy(cells => System.Math.Abs(cells.Average(c => c.X) - p.X) + System.Math.Abs(cells.Average(c => c.Y) - p.Y))
                    .FirstOrDefault();
        }

        void HoverAbility(Combatant a, GridPosition? p)
        {
            var g = _runner.Grid;
            if (p == null) { _gv?.Preview(null); return; }
            if (_ability.IsSelfUtility) return;
            if (AreaShape(_ability))
            {
                _area = AreaFor(a, p.Value);
                _gv?.Preview(_area, MARK_AREA);
                var hit = _area?.Select(g.GetOccupant).Where(c => c != null && c.IsAlive && c.IsPlayerCharacter != a.IsPlayerCharacter &&
                                                                  g.HasLineOfSight(g.GetPosition(a), g.GetPosition(c))).ToList();
                _hint.text = hit == null || hit.Count == 0 ? $"{_ability.Name}: no enemy in these squares."
                           : $"{_ability.Name} on {string.Join(", ", hit.Select(h => h.Name))}:  {_runner.PreviewAttack(a, hit[0], _ability, _area)}";
                return;
            }
            var t = g.GetOccupant(p.Value);
            if (t == null || !_runner.ValidTargets(a, _ability).Contains(t)) { _gv?.Preview(null); return; }
            if (_ability.AreaBurst > 0) _gv?.Preview(CellsWithin(p.Value, _ability.AreaBurst).Append(p.Value).ToList(), MARK_AREA);
            _hint.text = _ability.AllyTarget ? $"{_ability.Name} on {(t == a ? "yourself" : t.Name)} (PD {t.CurrentPD}/{t.MaxPD}, Rallies {t.Rallies}). Click to use."
                                             : $"{_ability.Name} vs {t.Name} (PD {t.CurrentPD}/{t.MaxPD}):  {_runner.PreviewAttack(a, t, _ability)}";
        }

        void ClickAbility(Combatant a, GridPosition p)
        {
            var g = _runner.Grid;
            if (_ability.IsSelfUtility) return;
            if (AreaShape(_ability))
            {
                var area = AreaFor(a, p);
                if (area == null) return;
                Post(new PlayerCommand { Kind = CommandKind.Ability, Ability = _ability, Area = area, Target = g.GetOccupant(p) });
                return;
            }
            var t = g.GetOccupant(p);
            if (t == null || !_runner.ValidTargets(a, _ability).Contains(t)) return;
            Post(new PlayerCommand { Kind = CommandKind.Ability, Ability = _ability, Target = t });
        }

        void OnRightClick(GridPosition p) => Cancel();

        void OnHover(GridPosition? p)
        {
            var a = _runner.HumanActor;
            if (a == null || _mode == Mode.None || _pending != null) return;
            if (_mode == Mode.Ability) { HoverAbility(a, p); return; }
            if (p == null || !Options(a).Contains(p.Value)) { _gv?.Preview(null); return; }
            if (_mode == Mode.Move)
            {
                var route = _runner.RouteFor(a, p.Value);
                _gv?.Preview(route);
                _hint.text = $"Move to {p.Value}: {route.Count} space(s), costs {_runner.MoveOptions(a)[p.Value]} of Speed {a.EffectiveSpeed}. Click to choose.";
            }
            else { _gv?.Preview(new List<GridPosition> { p.Value }); _hint.text = $"Combat Maneuver to {p.Value}. Click to choose."; }
        }

        void OnClick(GridPosition p)
        {
            var a = _runner.HumanActor;
            if (a == null || _mode == Mode.None) return;
            if (_mode == Mode.Ability) { ClickAbility(a, p); return; }
            if (!Options(a).Contains(p)) return;
            if (_pending == p) { Confirm(); return; }
            _pending = p;
            _gv?.Preview(_mode == Mode.Move ? _runner.RouteFor(a, p) : new List<GridPosition> { p }, MARK_SEL);
            _hint.text = $"{(_mode == Mode.Move ? "Move" : "Combat Maneuver")} to {p}: Confirm (or click it again). Esc / right-click cancels.";
            RefreshButtons(a);
        }

        void Confirm()
        {
            if (_pending == null) return;
            if (_mode == Mode.Ability)   // a self utility
            {
                var me = _runner.HumanActor;
                Post(new PlayerCommand { Kind = CommandKind.Ability, Ability = _ability, Target = me });
                return;
            }
            var cell = _pending.Value;
            var kind = _mode == Mode.Maneuver ? CommandKind.Maneuver : CommandKind.Move;   // a door is opened by moving into it
            Post(new PlayerCommand { Kind = kind, Cell = cell });
        }

        void RefreshButtons(Combatant a)
        {
            bool prone = a.HasCondition("Prone");
            SetButton("Move", _runner.MoveOptions(a).Count > 0);
            SetButton("Combat Maneuver", _runner.ManeuverOptions(a).Count > 0);
            SetButton("Stand", prone && _runner.MoveLeft);
            SetButton("Open Door", _runner.DoorOptions(a).Count > 0);
            SetButton("Defend", _runner.StandardLeft);
            SetButton("Defiance", _runner.StandardLeft && a.CanUseDefiance,
                      a.Defiance.IsOnCooldown ? $"Defiance (CD {a.Defiance.CurrentCooldown})" : $"Defiance (+{a.RallyValue})");
            SetButton("Heroic Opp.", _runner.CanHeroic(a), $"Heroic Opp. ({a.HeroicOpportunities})");
            SetButton("Confirm", _pending != null);
            SetButton("Cancel", _mode != Mode.None);
            SetButton("End Turn", true);
            SetButton("OAs: take", true);
        }

        void Refresh()
        {
            if (_who == null) return;
            HookGrid();
            var a = _runner.HumanActor;
            if (a == null && _runner.Resting != null && _human.Waiting) { ShowRest(); return; }
            if (a == null)
            {
                ExitMode();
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
            RefreshButtons(a);
            BuildAbilities(a);
            if (_mode == Mode.None)
                _hint.text = a.HasCondition("Prone") ? "You are Prone: Stand (Move Action) before moving." : "Your turn: Move, use an ability, or End Turn.";
        }

        /// <summary>Between encounters: each PC may spend Rallies at base value, no action (VOL_RULES §5); Continue starts
        /// the next encounter.</summary>
        void ShowRest()
        {
            ExitMode();
            foreach (var b in _buttons.Values) b.interactable = false;
            _who.text = "Between encounters";
            _budget.text = "";
            _conds.text = "Spend Rallies now if you want them: each heals the Rally value (max PD ÷ 4). Never automatic.";
            _hint.text = "Click a PC to spend one of their Rallies; Continue when ready.";
            ClearAbilities();
            foreach (var c in _runner.Resting)
            {
                var pc = c;
                bool can = c.Rallies > 0 && c.CurrentPD < c.MaxPD;
                var b = MakeButton(_abilityGrid, $"{c.Name}: PD {c.CurrentPD}/{c.MaxPD} · Rallies {c.Rallies} · +{System.Math.Min(c.RallyValue, c.MaxPD - c.CurrentPD)}",
                                   () => _human.Post(new PlayerCommand { Kind = CommandKind.Rally, Target = pc }), 0);
                b.interactable = can;
                ((Image)b.targetGraphic).color = can ? BTN_ON : BTN_OFF;
                _abilityButtons.Add(b.gameObject);
            }
            var go = MakeButton(_abilityGrid, "Continue to the next encounter", () => _human.Post(PlayerCommand.Of(CommandKind.EndRest)), 0);
            ((Image)go.targetGraphic).color = C("3F8F5A");
            _abilityButtons.Add(go.gameObject);
        }

        static string Chip(string name, bool left) => left ? $"[{name}]" : $" {name.ToLowerInvariant()} ";

        void ClearAbilities()
        {
            foreach (var g in _abilityButtons) HumanPlayer.Kill(g);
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
                var ability = ab;
                var b = MakeButton(_abilityGrid, label, () => EnterAbility(ability), 0);
                b.interactable = why == null;
                ((Image)b.targetGraphic).color = why == null ? (_ability == ab ? GOLD * 0.7f : BTN_ON) : BTN_OFF;
                _abilityButtons.Add(b.gameObject);
            }
        }
    }
}
