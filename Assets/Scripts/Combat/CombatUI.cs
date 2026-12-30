using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BlueCrystal.Combat
{
    public class CombatUI : MonoBehaviour, ICombatLog
    {
        public static CombatUI Instance { get; private set; }

        private static Color C(string hex) { ColorUtility.TryParseHtmlString("#"+hex, out Color c); return c; }

        static readonly Color BG        = C("0D1B2A");
        static readonly Color PANEL     = C("1C2B3A");
        static readonly Color HEADER    = C("162330");
        static readonly Color GOLD      = C("FFD700");
        static readonly Color WHITE     = C("FFFFFF");
        static readonly Color LGREY     = C("B0BEC5");
        static readonly Color DGREY     = C("607080");
        static readonly Color GREEN     = C("44CC88");
        static readonly Color RED       = C("FF4444");
        static readonly Color AMBER     = C("FFAA44");
        static readonly Color TEAL      = C("44DDCC");
        static readonly Color HPBG      = C("0A1520");
        static readonly Color ENEMY_ACC = C("FF4422");
        static readonly Color MINION_BG = C("2A0808");

        private ScrollRect    _scroll;
        private RectTransform _logContent;
        private int           _lineCount;
        private const int     MAX_LINES = 150;   // one uGUI Text: ~16k characters before it cuts off (the file keeps everything)
        private Text          _logText;

        private RectTransform _partyPanel;
        private RectTransform _enemyPanel;
        private RectTransform _gridContainer;
        private Text _roundText;
        private Text _statusText;
        private Text _titleText;
        public void SetTitle(string t) { if (_titleText) _titleText.text = t; }

        readonly Dictionary<string, CombatCard> _cards = new Dictionary<string, CombatCard>();

        Font _font;

        void Awake()
        {
            Instance = this;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Build();
        }

        // ── Build ─────────────────────────────────────────────────────────────

        void Build()
        {
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var cs = GetComponent<CanvasScaler>();
            if (cs) { cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; cs.referenceResolution = new Vector2(1920,1080); }
            var img = GetComponent<Image>() ?? gameObject.AddComponent<Image>();
            img.color = BG;

            // Root vertical stack — fills whole screen
            var root = Obj("Root", transform);
            Stretch(root); VL(root, 10, 8);

            // ── Title bar ─────────────────────────────────────────────────────
            var title = Obj("Title", root); SetH(title, 44); HL(title, 16, 8);
            Img(title, HEADER);
            _titleText = Txt(title, "T", "THE BLUE CRYSTAL  ·  Combat Simulator", 20, GOLD, true, TextAnchor.MiddleLeft);
            _roundText = Txt(title, "R", "Round 0", 16, LGREY, false, TextAnchor.MiddleRight);
            if (_roundText != null) SetW(_roundText.rectTransform, 120);

            // ── Legend bar ────────────────────────────────────────────────────
            var legend = Obj("Legend", root); SetH(legend, 28); HL(legend, 16, 20);
            Img(legend, PANEL);
            Txt(legend, "L", "PD Bar:", 13, LGREY, true, TextAnchor.MiddleLeft); SetW(LastRT(), 60);
            ColorSwatch(legend, GREEN,  "Healthy (>50%)");
            ColorSwatch(legend, AMBER,  "Bloodied (25-50%)");
            ColorSwatch(legend, RED,    "Critical (<25%)");
            Txt(legend, "S2", "  |  Log:", 13, LGREY, true, TextAnchor.MiddleLeft); SetW(LastRT(), 56);
            ColorSwatch(legend, WHITE,  "Hit");
            ColorSwatch(legend, DGREY,  "Miss");
            ColorSwatch(legend, RED,    "Death");
            ColorSwatch(legend, GREEN,  "Heal/Victory");
            ColorSwatch(legend, TEAL,   "Condition");

            // ── Main row: cards (left) · grid + action panel (centre) · log (right) ──
            var main = Obj("Main", root); Flex(main, 1); HL(main, 0, 8);
            Img(main, Color.clear);

            var left = Obj("Cards", main); SetW(left, 300); VL(left, 0, 8);
            left.gameObject.GetComponent<LayoutElement>().flexibleHeight = 1;
            var partyBox = Obj("PartyBox", left); Flex(partyBox, 1); VL(partyBox, 8, 6);
            Img(partyBox, PANEL);
            var ph = Obj("PH", partyBox); SetH(ph, 26); Img(ph, HEADER);
            Txt(ph, "L", "PARTY", 15, GOLD, true, TextAnchor.MiddleCenter);
            _partyPanel = partyBox;
            var enemyBox = Obj("EnemyBox", left); Flex(enemyBox, 1); VL(enemyBox, 8, 6);
            Img(enemyBox, PANEL);
            var eh = Obj("EH", enemyBox); SetH(eh, 26); Img(eh, HEADER);
            Txt(eh, "L", "ENEMIES", 15, ENEMY_ACC, true, TextAnchor.MiddleCenter);
            _enemyPanel = enemyBox;

            var centre = Obj("Centre", main); Flex(centre, 1); VL(centre, 0, 8);
            Img(centre, Color.clear);
            var gridPanel = Obj("GridPanel", centre); Flex(gridPanel, 1); Img(gridPanel, C("0A1520"));
            var gridHdr = Obj("GridHdr", gridPanel); Img(gridHdr, HEADER);
            gridHdr.anchorMin=new Vector2(0,1); gridHdr.anchorMax=new Vector2(1,1);
            gridHdr.pivot=new Vector2(0.5f,1f);
            gridHdr.offsetMin=new Vector2(0,-22); gridHdr.offsetMax=Vector2.zero;
            _gridHeader = Txt(gridHdr,"L","COMBAT GRID",13,GOLD,true,TextAnchor.MiddleCenter);
            var gridArea = Obj("GridArea", gridPanel);
            gridArea.anchorMin=Vector2.zero; gridArea.anchorMax=Vector2.one;
            gridArea.offsetMin=new Vector2(0,0); gridArea.offsetMax=new Vector2(0,-22);
            Img(gridArea, C("0A1520"));
            gridArea.gameObject.AddComponent<RectMask2D>();   // the map is panned and zoomed inside this window
            _gridContainer = gridArea;

            _actionArea = Obj("ActionPanel", centre); SetH(_actionArea, 250); Img(_actionArea, PANEL);
            _actionArea.gameObject.SetActive(false);   // shown when a human plays the PCs

            // ── Log (right): scrollable, newest at the bottom ──
            var logOuter = Obj("LogOuter", main); SetW(logOuter, 470); VL(logOuter, 0, 0);
            logOuter.gameObject.GetComponent<LayoutElement>().flexibleHeight = 1;
            Img(logOuter, PANEL);
            var logHdr = Obj("LogHdr", logOuter); SetH(logHdr, 26); Img(logHdr, HEADER);
            Txt(logHdr, "L", "COMBAT LOG", 14, GOLD, true, TextAnchor.MiddleCenter);

            var view = Obj("LogView", logOuter); Flex(view, 1); Img(view, C("0F1E2C"));
            view.gameObject.AddComponent<RectMask2D>();
            _scroll = view.gameObject.AddComponent<ScrollRect>();
            _scroll.horizontal = false; _scroll.movementType = ScrollRect.MovementType.Clamped; _scroll.scrollSensitivity = 30;
            var content = Obj("LogContent", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = new Vector2(8, 0); content.offsetMax = new Vector2(-8, 0);
            _logText = content.gameObject.AddComponent<Text>();
            _logText.font = _font;
            _logText.fontSize = 13;
            _logText.color = LGREY;
            _logText.supportRichText = false;
            _logText.verticalOverflow = VerticalWrapMode.Overflow;
            _logText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _logText.alignment = TextAnchor.UpperLeft;
            _logText.text = "";
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll.content = content; _scroll.viewport = view;
            _logContent = content;

            // ── Status bar ────────────────────────────────────────────────────
            var status = Obj("Status", root); SetH(status, 30); HL(status, 14, 0);
            Img(status, HEADER);
            _statusText = Txt(status, "S", "Initialising...", 14, LGREY, false, TextAnchor.MiddleLeft);
        }

        /// <summary>The empty box under the grid where the player-control panel is built (PlayerPanel).</summary>
        public RectTransform ActionArea => _actionArea;
        public Font UIFont => _font;
        /// <summary>The grid's title bar text (the map and seed go here).</summary>
        public void SetGridTitle(string t) { if (_gridHeader) _gridHeader.text = t; }

        RectTransform _actionArea;
        Text _gridHeader;
        bool _scrollToEnd;

        void LateUpdate()
        {
            if (!_scrollToEnd || _scroll == null) return;
            _scrollToEnd = false;
            Canvas.ForceUpdateCanvases();
            _scroll.verticalNormalizedPosition = 0f;
        }

        RectTransform _lastRT;
        RectTransform LastRT() => _lastRT;

        void ColorSwatch(RectTransform parent, Color col, string label)
        {
            var sw = Obj("Sw", parent); SetW(sw, 14); SetH(sw, 14); Img(sw, col);
            var lbl = Txt(parent, "SL", label, 12, LGREY, false, TextAnchor.MiddleLeft);
            _lastRT = lbl.rectTransform;
        }

        // ── Public API ────────────────────────────────────────────────────────

        public void InitialiseGrid(CombatGrid grid, List<Combatant> all)
        {
            if (_gridContainer == null) return;
            SetGridTitle($"COMBAT GRID  ·  {grid.Map.Describe()}    (wheel: zoom · drag: pan · Home: reset view)");
            Canvas.ForceUpdateCanvases();
            // Reuse the grid visual between encounters; adding a new one each time stacked grids.
            // Explicit == null, not ??, because of Unity's fake-null objects.
            var gv = _gridContainer.GetComponent<GridVisual>();
            if (gv == null) gv = _gridContainer.gameObject.AddComponent<GridVisual>();
            else gv.Clear();
            // Give GridVisual a frame to get its rect
            StartCoroutine(DelayedGridInit(gv, grid, all));
        }

        System.Collections.IEnumerator DelayedGridInit(GridVisual gv, CombatGrid grid,
                                                         List<Combatant> all)
        {
            yield return null; // wait one frame for layout
            Canvas.ForceUpdateCanvases();
            gv.Initialise(grid, _gridContainer);
            foreach (var c in all)
                if (grid.IsOnGrid(c)) gv.AddToken(c, grid.GetPosition(c));
        }
        // ── Play screen (player control pass 1) ───────────────────────────────

        /// <summary>The eleven maps of the terrain reports: the open field, the five wilderness biomes, two caves, three dungeons.</summary>
        public static readonly string[] PlayMaps =
            { "", "Forest", "Marsh", "Highland", "Grassland", "Barrens", "Cave", "Cave:Flooded", "Dungeon", "Dungeon:Ruin", "Dungeon:Crypt" };

        /// <summary>A full-screen start panel: pick a map, a seed and how many encounters, then Play (you control the PCs) or
        /// Watch (the AI plays both sides). onStart(biome, seed (0 = random), encounters, human).</summary>
        public void ShowPlayMenu(string biome, int seed, int encounters, System.Action<string, int, int, bool> onStart)
        {
            var overlay = Obj("PlayMenu", transform); Stretch(overlay); Img(overlay, new Color(0.03f, 0.07f, 0.11f, 0.97f));
            overlay.SetAsLastSibling();
            var box = Obj("Box", overlay);
            box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f); box.pivot = new Vector2(0.5f, 0.5f); box.sizeDelta = new Vector2(940, 600);
            Img(box, PANEL); VL(box, 24, 14);
            Txt(box, "T", "THE BLUE CRYSTAL  ·  Play", 28, GOLD, true, TextAnchor.MiddleCenter);
            Txt(box, "S", "You play the four PCs; the monsters keep the AI. Or watch the AI play both sides.", 15, LGREY, false, TextAnchor.MiddleCenter);

            string pick = System.Array.IndexOf(PlayMaps, biome ?? "") >= 0 ? biome ?? "" : "";
            Txt(box, "ML", "Map", 16, TEAL, true);
            var maps = Obj("Maps", box); SetH(maps, 120);
            var gl = maps.gameObject.AddComponent<GridLayoutGroup>(); gl.cellSize = new Vector2(212, 34); gl.spacing = new Vector2(8, 8);
            var mapButtons = new Dictionary<string, Image>();
            void Mark() { foreach (var kv in mapButtons) kv.Value.color = kv.Key == pick ? C("3F6A8F") : C("2A3F55"); }
            foreach (var m in PlayMaps)
            {
                string key = m;
                mapButtons[m] = MenuButton(maps, m == "" ? "Open field" : m, () => { pick = key; Mark(); }, 0);
            }
            Mark();

            var row = Obj("Row", box); SetH(row, 40); HL(row, 0, 12);
            Txt(row, "SL", "Seed", 16, TEAL, true); SetW(LastText.rectTransform, 60);
            var seedField = InputBox(row, seed != 0 ? seed.ToString() : new System.Random().Next(1, 100000).ToString(), 160);
            MenuButton(row, "Random", () => seedField.text = new System.Random().Next(1, 100000).ToString(), 100);
            Txt(row, "EL", "   Encounters", 16, TEAL, true); SetW(LastText.rectTransform, 120);
            var encField = InputBox(row, encounters.ToString(), 70);
            Txt(row, "EN", "(PD, Rallies and cooldowns carry over; spend Rallies between fights)", 13, DGREY, false); SetW(LastText.rectTransform, 330);

            Txt(box, "Sp", "", 8, LGREY);
            var go = Obj("Go", box); SetH(go, 56); HL(go, 120, 24);
            void Start(bool human)
            {
                int.TryParse(seedField.text.Trim(), out int sd);
                int.TryParse(encField.text.Trim(), out int n);
                HumanPlayer.Kill(overlay.gameObject);
                onStart(pick, sd, Mathf.Clamp(n, 1, 20), human);
            }
            MenuButton(go, "PLAY  (you control the party)", () => Start(true), 330).color = C("3F8F5A");
            MenuButton(go, "WATCH  (AI vs AI)", () => Start(false), 250);
            Txt(box, "H", "On your turn: Move / Combat Maneuver / abilities / Defend / Defiance / End Turn under the grid. " +
                          "Hover a target for the odds. Wheel zooms, drag pans, Home resets, Esc cancels.", 13, DGREY, false, TextAnchor.MiddleCenter);
        }

        Text LastText;

        Image MenuButton(RectTransform parent, string label, System.Action onClick, float width)
        {
            var b = Obj("Btn_" + label, parent);
            var img = Img(b, C("2A3F55"));
            var btn = b.gameObject.AddComponent<Button>(); btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick());
            if (width > 0) SetW(b, width);
            var t = Txt(b, "T", label, 15, WHITE, true, TextAnchor.MiddleCenter);
            Stretch(t.rectTransform);
            t.GetComponent<LayoutElement>().ignoreLayout = true;
            return img;
        }

        InputField InputBox(RectTransform parent, string value, float width)
        {
            var f = Obj("Input", parent); SetW(f, width);
            Img(f, C("0F1E2C"));
            var input = f.gameObject.AddComponent<InputField>();
            var text = Txt(f, "Text", value, 16, WHITE, false, TextAnchor.MiddleLeft);
            Stretch(text.rectTransform); text.rectTransform.offsetMin = new Vector2(8, 0); text.rectTransform.offsetMax = new Vector2(-8, 0);
            text.GetComponent<LayoutElement>().ignoreLayout = true;
            text.supportRichText = false;
            input.textComponent = text;
            input.text = value;
            input.contentType = InputField.ContentType.IntegerNumber;
            return input;
        }

        // ── Log file ──────────────────────────────────────────────────────────
        private System.IO.StreamWriter _logFile;
        private int  _currentRound  = 0;
        private string _currentActor = "—";

        private void OpenLogFile()
        {
            try
            {
                string dir = System.IO.Path.Combine(
                    System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments),
                    "BlueCrystal", "CombatLogs");
                System.IO.Directory.CreateDirectory(dir);
                string timestamp = System.DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                string path = System.IO.Path.Combine(dir, $"combat_{timestamp}.txt");
                _logFile = new System.IO.StreamWriter(path, false, System.Text.Encoding.UTF8);
                _logFile.WriteLine("THE BLUE CRYSTAL — Combat Log");
                _logFile.WriteLine($"Session: {timestamp}");
                _logFile.WriteLine(new string('=', 60));
                _logFile.Flush();
                Debug.Log($"[BlueCrystal] Combat log: {path}");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[BlueCrystal] Could not open log file: {ex.Message}");
            }
        }

        private void CloseLogFile()
        {
            try { _logFile?.Close(); _logFile = null; }
            catch { }
        }

        private void WriteToFile(string text)
        {
            try { _logFile?.WriteLine(text); _logFile?.Flush(); }
            catch { }
        }

        private void OnDestroy() => CloseLogFile();

        public void SetCurrentActorName(string name) => _currentActor = name;

        public void SetRound(int r)
        {
            if (_roundText) _roundText.text = $"Round {r}";
            _currentRound = r;
            if (r == 1) OpenLogFile();
            WriteToFile("\n" + CombatLogFormat.RoundRule);
            WriteToFile($"ROUND {r}");
            WriteToFile(CombatLogFormat.RoundRule);
        }

        public void SetStatus(string t, Color? c = null) { if (_statusText) { _statusText.text=t; _statusText.color=c??LGREY; } }

        public void AddLogLine(string text, Color? col = null)
        {
            if (_logText == null) return;
            var lines = _logText.text.Split('\n');
            var newLines = new System.Collections.Generic.List<string>(lines) { text };
            while (newLines.Count > MAX_LINES) newLines.RemoveAt(0);
            _logText.text = string.Join("\n", newLines);
            _scrollToEnd = true;
            // Write structured line to file
            WriteToFile(CombatLogFormat.FileLine(_currentRound, _currentActor, text));
        }

        public void LogRound(int r)     => AddLogLine(CombatLogFormat.Round(r), GOLD);
        public void LogStatus(string t) => AddLogLine(t, DGREY);
        public void LogRally(string n, int h)  => AddLogLine(CombatLogFormat.Rally(n, h), GREEN);
        public void LogDowned(string n)        => AddLogLine(CombatLogFormat.Downed(n), AMBER);
        public void LogDeath(string n, bool m) => AddLogLine(CombatLogFormat.Death(n, m), RED);
        public void LogCondition(string n, string c) => AddLogLine(CombatLogFormat.Condition(n, c), TEAL);
        public void LogResist(string n, int r, string dt, int b, int a) => AddLogLine(CombatLogFormat.Resist(n, r, dt, b, a), DGREY);
        public void LogResult(bool won)
        {
            AddLogLine("");
            AddLogLine(CombatLogFormat.ResultBanner(won), won?GREEN:RED);
            WriteToFile("");
            WriteToFile(CombatLogFormat.ResultFileLine(won));
            CloseLogFile();
        }

        public void LogHit(string atk, string tgt, string ab, int d20, int stat, int bonus, int total, int def, string defName, bool crit)
            => AddLogLine(CombatLogFormat.Hit(atk, tgt, ab, d20, stat, bonus, total, def, defName, crit), WHITE);

        public void LogMiss(string atk, string tgt, string ab, int d20, int stat, int bonus, int total, int def, string defName)
            => AddLogLine(CombatLogFormat.Miss(atk, tgt, ab, d20, stat, bonus, total, def, defName), DGREY);

        public void LogDamage(string tgt, int dmg, string dt, string extra)
            => AddLogLine(CombatLogFormat.Damage(tgt, dmg, dt, extra), AMBER);

        public void LogDeathSave(string n, int r, bool ok)
            => AddLogLine(CombatLogFormat.DeathSave(n, r, ok), ok?GREEN:RED);

        // ── Cards ─────────────────────────────────────────────────────────────

        public void RegisterCombatant(Combatant c)
        {
            var parent = c.IsPlayerCharacter ? _partyPanel : _enemyPanel;
            _cards[c.Name] = new CombatCard(c, parent, _font);
        }

        public void UpdateCombatant(Combatant c)
        { if (_cards.TryGetValue(c.Name, out var card)) card.Refresh(c); }

        public void MarkDead(Combatant c)
        { if (_cards.TryGetValue(c.Name, out var card)) card.MarkDead(); }

        // ── Card ──────────────────────────────────────────────────────────────

        class CombatCard
        {
            Image _bg, _fill;
            Text  _name, _hp, _cond;

            public CombatCard(Combatant c, RectTransform parent, Font font)
            {
                bool ip = c.IsPlayerCharacter;
                var go = new GameObject($"Card_{c.Name}");
                go.transform.SetParent(parent, false);
                var rt = go.AddComponent<RectTransform>();
                _bg = go.AddComponent<Image>();
                _bg.color = ip ? PANEL : (c.IsMinion ? MINION_BG : C("1A0808"));
                var le = go.AddComponent<LayoutElement>();
                le.minHeight = le.preferredHeight = 72;
                VL(go.transform, 6, 3);

                // Name + type row
                var nr = new GameObject("NR"); nr.transform.SetParent(go.transform,false);
                HL(nr.transform, 6, 4);
                var nrLE = nr.AddComponent<LayoutElement>(); nrLE.minHeight = nrLE.preferredHeight = 18;
                _name = T(nr.transform,"N", c.Name, 14, ip?TEAL:ENEMY_ACC, true, TextAnchor.MiddleLeft, font);
                T(nr.transform,"Tp", c.IsMinion?"MINION":c.IsPrime?"PRIME":"",
                  12, c.IsMinion?RED:DGREY, false, TextAnchor.MiddleRight, font);

                // Stats
                var st = T(go.transform,"St", $"AD:{c.AD}  Ref:{c.Reflex}  Mox:{c.Moxie}  Met:{c.Metal}",
                           12, DGREY, false, TextAnchor.MiddleLeft, font);
                var stLE = st.gameObject.AddComponent<LayoutElement>(); stLE.minHeight=stLE.preferredHeight=15;

                // HP row
                var hr = new GameObject("HR"); hr.transform.SetParent(go.transform,false);
                HL(hr.transform,6,4);
                var hrLE = hr.AddComponent<LayoutElement>(); hrLE.minHeight=hrLE.preferredHeight=16;
                T(hr.transform,"L","PD",12,LGREY,false,TextAnchor.MiddleLeft,font);

                var bbgo = new GameObject("BB"); bbgo.transform.SetParent(hr.transform,false);
                bbgo.AddComponent<Image>().color = HPBG;
                var bbLE = bbgo.AddComponent<LayoutElement>(); bbLE.flexibleWidth=1; bbLE.minHeight=bbLE.preferredHeight=14;

                var bfgo = new GameObject("BF"); bfgo.transform.SetParent(bbgo.transform,false);
                var bfRT = bfgo.AddComponent<RectTransform>();
                bfRT.anchorMin=Vector2.zero; bfRT.anchorMax=Vector2.one;
                bfRT.offsetMin=bfRT.offsetMax=Vector2.zero;
                _fill = bfgo.AddComponent<Image>();
                _fill.color = ip?GREEN:RED;
                _fill.type=Image.Type.Filled; _fill.fillMethod=Image.FillMethod.Horizontal; _fill.fillAmount=1f;

                _hp = T(hr.transform,"HV",$"{c.CurrentPD}/{c.MaxPD}",12,LGREY,false,TextAnchor.MiddleRight,font);
                if (_hp != null) SetW(_hp.rectTransform,52);

                // Conditions
                _cond = T(go.transform,"Co","",12,AMBER,false,TextAnchor.MiddleLeft,font);
                var coLE = _cond.gameObject.AddComponent<LayoutElement>(); coLE.minHeight=coLE.preferredHeight=15;
            }

            public void Refresh(Combatant c)
            {
                float f = c.MaxPD>0?(float)c.CurrentPD/c.MaxPD:0f;
                _fill.fillAmount = Mathf.Clamp01(f);
                _fill.color = f>0.5f?GREEN:f>0.25f?AMBER:RED;
                _hp.text = $"{c.CurrentPD}/{c.MaxPD}";
                if (c.IsBloodied && !c.IsDowned) _name.color = AMBER;
                string sh = c.Shielding>0?$"  Shield:{c.Shielding}":"";
                _cond.text = c.Conditions.Count>0
                    ? string.Join(", ", c.Conditions.Select(x=>x.Name))+sh : sh;
            }

            public void MarkDead()
            {
                _bg.color=C("0A0A0A"); _name.color=DGREY;
                _fill.fillAmount=0f; _fill.color=DGREY; _hp.text="DEAD"; _cond.text="";
            }
        }

        // ── Factory ───────────────────────────────────────────────────────────

        static RectTransform Obj(string name, Transform parent)
        {
            var go=new GameObject(name); go.transform.SetParent(parent,false);
            return go.AddComponent<RectTransform>();
        }

        static RectTransform Obj(string name, RectTransform parent) => Obj(name, parent.transform);

        static Image Img(RectTransform rt, Color col) { var i=rt.gameObject.GetComponent<Image>()??rt.gameObject.AddComponent<Image>(); i.color=col; return i; }
        static Image Img(Transform t, Color col) { var i=t.gameObject.GetComponent<Image>()??t.gameObject.AddComponent<Image>(); i.color=col; return i; }

        static Text T(Transform parent, string name, string text, int size, Color col,
                      bool bold, TextAnchor anchor, Font font)
        {
            var go=new GameObject(name); go.transform.SetParent(parent,false); go.AddComponent<RectTransform>();
            var t=go.AddComponent<Text>();
            t.font=font; t.text=text; t.fontSize=size; t.color=col;
            t.fontStyle=bold?FontStyle.Bold:FontStyle.Normal; t.alignment=anchor;
            t.supportRichText=false;
            t.horizontalOverflow=HorizontalWrapMode.Overflow;
            t.verticalOverflow=VerticalWrapMode.Overflow;
            var le=go.AddComponent<LayoutElement>(); le.minHeight=le.preferredHeight=size+4;
            return t;
        }

        Text Txt(Transform parent,string name,string text,int size,Color col,
                 bool bold=false,TextAnchor anchor=TextAnchor.MiddleLeft)
            => LastText = T(parent,name,text,size,col,bold,anchor,_font);

        Text Txt(RectTransform parent,string name,string text,int size,Color col,
                 bool bold=false,TextAnchor anchor=TextAnchor.MiddleLeft)
            => LastText = T(parent.transform,name,text,size,col,bold,anchor,_font);

        static void Stretch(RectTransform rt) { rt.anchorMin=Vector2.zero; rt.anchorMax=Vector2.one; rt.offsetMin=rt.offsetMax=Vector2.zero; }
        static void Stretch(Transform t) { Stretch((RectTransform)t); }

        static void SetH(RectTransform rt, float h) { if(rt==null)return; var le=rt.gameObject.GetComponent<LayoutElement>()??rt.gameObject.AddComponent<LayoutElement>(); le.minHeight=le.preferredHeight=h; }
        static void SetH(Transform t, float h) { if(t==null)return; SetH((RectTransform)t, h); }
        static void SetW(RectTransform rt, float w) { if(rt==null)return; var le=rt.gameObject.GetComponent<LayoutElement>()??rt.gameObject.AddComponent<LayoutElement>(); le.minWidth=le.preferredWidth=w; }
        static void Flex(RectTransform rt, float f) { var le=rt.gameObject.GetComponent<LayoutElement>()??rt.gameObject.AddComponent<LayoutElement>(); le.flexibleWidth=f; le.flexibleHeight=f; }
        static void Flex(Transform t, float f) => Flex((RectTransform)t, f);

        static void VL(Transform t, int pad, int spacing) { var vl=t.gameObject.GetComponent<VerticalLayoutGroup>()??t.gameObject.AddComponent<VerticalLayoutGroup>(); vl.padding=new RectOffset(pad,pad,pad,pad); vl.spacing=spacing; vl.childControlWidth=vl.childControlHeight=true; vl.childForceExpandWidth=true; vl.childForceExpandHeight=false; }
        static void VL(RectTransform rt, int pad, int spacing) => VL(rt.transform, pad, spacing);
        static void HL(Transform t, int pad, int spacing) { var hl=t.gameObject.GetComponent<HorizontalLayoutGroup>()??t.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.padding=new RectOffset(pad,pad,2,2); hl.spacing=spacing; hl.childControlWidth=hl.childControlHeight=true; hl.childForceExpandWidth=false; hl.childForceExpandHeight=true; }
        static void HL(RectTransform rt, int pad, int spacing) => HL(rt.transform, pad, spacing);
    }
}
