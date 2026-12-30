using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BlueCrystal.Combat
{
    /// <summary>
    /// Renders the combat grid as a UI element.
    /// Each cell is a coloured RectTransform square.
    /// Combatants shown as coloured tokens with initials.
    /// Highlights: current actor (yellow border), last move path (blue), attack target (red).
    /// </summary>
    public class GridVisual : MonoBehaviour
    {
        public static GridVisual Instance { get; private set; }

        // ── Colours ───────────────────────────────────────────────────────────
        static Color C(string hex) { ColorUtility.TryParseHtmlString("#"+hex, out Color c); return c; }

        static readonly Color CELL_EMPTY    = C("1C2B3A");
        static readonly Color CELL_BORDER   = C("243040");
        static readonly Color CELL_MOVE     = C("1A3A6A");
        static readonly Color CELL_ATTACK   = C("3A1A1A");
        static readonly Color CELL_ACTOR    = C("2A2A0A");

        /// <summary>Flat colour per cell type (terrain pass 1); Open is the old empty-cell colour.</summary>
        static Color TerrainColour(Terrain t) => t switch
        {
            Terrain.Wall          => C("6B6B6B"),
            Terrain.Obstacle      => C("3E5A2E"),
            Terrain.LowCover      => C("6E5A3A"),
            Terrain.Difficult     => C("4A3F2A"),
            Terrain.LightObscured => C("2E4A3E"),
            Terrain.HeavyObscured => C("1F3A2A"),
            Terrain.ShallowWater  => C("2F6F9F"),
            Terrain.DeepWater     => C("163E7A"),
            Terrain.Door          => C("8A5A2B"),
            Terrain.Pit           => C("050505"),
            _                     => CELL_EMPTY,
        };

        Color BaseColour(int x, int y) => _grid != null ? TerrainColour(_grid.TerrainAt(new GridPosition(x, y))) : CELL_EMPTY;
        static readonly Color TOKEN_PLAYER  = C("44DDCC");
        static readonly Color TOKEN_ENEMY   = C("FF4422");
        static readonly Color TOKEN_MINION  = C("882211");
        static readonly Color TOKEN_DEAD    = C("222222");
        static readonly Color TEXT_DARK     = C("0D1B2A");
        static readonly Color GOLD          = C("FFD700");
        static readonly Color BORDER_ACTIVE = C("FFD700");

        // ── References ────────────────────────────────────────────────────────
        private CombatGrid                _grid;
        private RectTransform             _container;
        private RectTransform[,]          _cells;
        private Image[,]                  _cellImages;
        private Dictionary<Combatant, RectTransform> _tokens
            = new Dictionary<Combatant, RectTransform>();
        private Dictionary<Combatant, Text> _tokenLabels
            = new Dictionary<Combatant, Text>();

        private float _cellSize;
        private float _offsetX;
        private float _offsetY;
        private Font  _font;

        // ── Player-control overlays (player control pass 1) ───────────────────
        /// <summary>A cell was clicked (left button) / right-clicked / the pointer entered a cell (null: left the grid).</summary>
        public event System.Action<GridPosition> CellClicked, CellRightClicked;
        public event System.Action<GridPosition?> CellHovered;
        private readonly Dictionary<GridPosition, Color> _marks = new Dictionary<GridPosition, Color>();
        private List<GridPosition> _preview = new List<GridPosition>();
        private Color _previewColour;
        static readonly Color MARK_PATH = C("6FA8DC");

        /// <summary>Tint these cells (move options, targets) until ClearMarks.</summary>
        public void Mark(IEnumerable<GridPosition> cells, Color colour)
        {
            foreach (var c in cells) _marks[c] = colour;
            RefreshCellColours();
        }
        /// <summary>Show a route or an area over the marks (null clears it).</summary>
        public void Preview(List<GridPosition> cells, Color? colour = null)
        {
            _preview = cells ?? new List<GridPosition>();
            _previewColour = colour ?? MARK_PATH;
            RefreshCellColours();
        }
        public void ClearMarks() { _marks.Clear(); _preview = new List<GridPosition>(); RefreshCellColours(); }

        internal void RaiseClick(GridPosition p, bool right) { if (right) CellRightClicked?.Invoke(p); else CellClicked?.Invoke(p); }
        internal void RaiseHover(GridPosition? p) => CellHovered?.Invoke(p);

        /// <summary>Row 0 is drawn at the top, as in the log's ASCII map.</summary>
        float RowY(int y) => _offsetY + (_grid.Height - 1 - y) * _cellSize;

        // ── State ─────────────────────────────────────────────────────────────
        private Combatant           _currentActor;
        private List<GridPosition>  _highlightedPath = new List<GridPosition>();
        private Combatant           _attackTarget;

        // ─────────────────────────────────────────────────────────────────────

        private void Awake()
        {
            Instance = this;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // ─────────────────────────────────────────────────────────────────────
        // INITIALISATION
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Build the visual grid. Call once after CombatGrid is created.
        /// `container` should be a RectTransform sized to hold the grid.
        /// </summary>
        public void Initialise(CombatGrid grid, RectTransform window)
        {
            // The cells and tokens live on a map layer inside the (masked) window: GridCamera pans and zooms it
            var container = MapLayer(window);
            _grid      = grid;
            _container = container;
            _cells     = new RectTransform[grid.Width, grid.Height];
            _cellImages= new Image[grid.Width, grid.Height];

            // Calculate and CACHE cell size and offsets once
            // Container rect must be correct at this point (call after ForceUpdateCanvases)
            float w = container.rect.width;
            float h = container.rect.height;
            _cellSize = Mathf.Min(w / grid.Width, h / grid.Height) - 1f;

            float totalW = _cellSize * grid.Width;
            float totalH = _cellSize * grid.Height;
            _offsetX = (w - totalW) / 2f;
            _offsetY = (h - totalH) / 2f;

            // Build cells
            for (int x = 0; x < grid.Width; x++)
            for (int y = 0; y < grid.Height; y++)
            {
                var cellGO = new GameObject($"Cell_{x}_{y}");
                cellGO.transform.SetParent(container, false);

                var rt = cellGO.AddComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0, 0);
                rt.pivot     = new Vector2(0, 0);
                rt.sizeDelta = new Vector2(_cellSize - 1, _cellSize - 1);
                rt.anchoredPosition = new Vector2(
                    _offsetX + x * _cellSize,
                    RowY(y));

                var img = cellGO.AddComponent<Image>();
                img.color = BaseColour(x, y);
                var handler = cellGO.AddComponent<GridCellInput>();
                handler.Visual = this; handler.Pos = new GridPosition(x, y);

                _cells[x, y]     = rt;
                _cellImages[x, y] = img;
            }
        }

        /// <summary>The pannable / zoomable layer inside `window` (made once, view reset each encounter).</summary>
        RectTransform MapLayer(RectTransform window)
        {
            var t = window.Find("Map") as RectTransform;
            if (t == null)
            {
                t = new GameObject("Map", typeof(RectTransform)).GetComponent<RectTransform>();
                t.SetParent(window, false);
                t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one; t.offsetMin = t.offsetMax = Vector2.zero;
                t.pivot = new Vector2(0.5f, 0.5f);
                var cam = window.gameObject.GetComponent<GridCamera>();
                if (cam == null) cam = window.gameObject.AddComponent<GridCamera>();
                cam.Map = t;
            }
            t.localScale = Vector3.one; t.anchoredPosition = Vector2.zero;
            return t;
        }

        /// <summary>
        /// Remove every cell and token and forget the grid, so Initialise can be called
        /// again for the next encounter on the same component.
        /// </summary>
        public void Clear()
        {
            if (_cells != null)
                foreach (var cell in _cells)
                    if (cell != null) HumanPlayer.Kill(cell.gameObject);
            foreach (var token in _tokens.Values)
                if (token != null) HumanPlayer.Kill(token.gameObject);

            _tokens.Clear();
            _tokenLabels.Clear();
            _cells           = null;
            _cellImages      = null;
            _grid            = null;
            _currentActor    = null;
            _attackTarget    = null;
            _highlightedPath = new List<GridPosition>();
            _marks.Clear();
            _preview         = new List<GridPosition>();
        }

        // ─────────────────────────────────────────────────────────────────────
        // TOKEN MANAGEMENT
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>Create a visual token for a combatant.</summary>
        public void AddToken(Combatant combatant, GridPosition pos)
        {
            if (_tokens.ContainsKey(combatant)) return;

            var go = new GameObject($"Token_{combatant.Name}");
            go.transform.SetParent(_container, false);

            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0, 0);
            rt.pivot     = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(_cellSize - 3, _cellSize - 3);

            var img = go.AddComponent<Image>();
            img.color = GetTokenColour(combatant);
            img.raycastTarget = false;   // clicks go to the cell underneath

            // Initial text — first letter of name
            var textGO = new GameObject("Label");
            textGO.transform.SetParent(go.transform, false);
            var textRT = textGO.AddComponent<RectTransform>();
            textRT.anchorMin = Vector2.zero;
            textRT.anchorMax = Vector2.one;
            textRT.offsetMin = textRT.offsetMax = Vector2.zero;

            var txt = textGO.AddComponent<Text>();
            txt.font      = _font;
            txt.text      = GetTokenLabel(combatant);
            txt.fontSize  = Mathf.RoundToInt(_cellSize * 0.45f);
            txt.color     = TEXT_DARK;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow   = VerticalWrapMode.Overflow;
            txt.raycastTarget      = false;

            _tokens[combatant]      = rt;
            _tokenLabels[combatant] = txt;

            PositionToken(combatant, pos);
        }

        public void UpdateToken(Combatant combatant)
        {
            if (!_tokens.TryGetValue(combatant, out var rt)) return;
            if (!_grid.TryGetPosition(combatant, out var pos)) return;

            PositionToken(combatant, pos);

            // Update colour based on state
            var img = rt.GetComponent<Image>();
            if (img == null) return;

            if (!combatant.IsAlive)
                img.color = TOKEN_DEAD;
            else if (combatant.IsDowned)
                img.color = Color.Lerp(GetTokenColour(combatant), TOKEN_DEAD, 0.6f);
            else if (combatant.IsBloodied)
                img.color = Color.Lerp(GetTokenColour(combatant), Color.red, 0.4f);
            else
                img.color = GetTokenColour(combatant);

            // Update label
            if (_tokenLabels.TryGetValue(combatant, out var label))
            {
                label.text = combatant.IsAlive ? GetTokenLabel(combatant) : "✖";
            }
        }

        private void PositionToken(Combatant combatant, GridPosition pos)
        {
            if (!_tokens.TryGetValue(combatant, out var rt)) return;

            rt.anchoredPosition = new Vector2(
                _offsetX + pos.X * _cellSize + _cellSize / 2f,
                RowY(pos.Y) + _cellSize / 2f);
        }

        private Color GetTokenColour(Combatant c)
        {
            if (c.IsPlayerCharacter) return TOKEN_PLAYER;
            if (c.IsMinion)          return TOKEN_MINION;
            return TOKEN_ENEMY;
        }

        private string GetTokenLabel(Combatant c)
        {
            if (c.Name.Contains("Vorn"))    return "Vo";
            if (c.Name.Contains("Grukka"))  return "Gr";
            if (c.Name.Contains("Mosskin")) return "Mo";
            if (c.Name.Contains("Skarrix")) return "Sk";
            if (c.Name.Contains("Soldier")) return "SL";
            if (c.Name.Contains("Scout"))   return "Sc";
            if (c.Name.Contains("Minion"))  return "Mi";
            return c.Name.Length > 2 ? c.Name.Substring(0, 2) : c.Name;
        }

        // ─────────────────────────────────────────────────────────────────────
        // HIGHLIGHTS
        // ─────────────────────────────────────────────────────────────────────

        public void SetCurrentActor(Combatant actor)
        {
            _currentActor = actor;
            RefreshCellColours();
        }

        public void HighlightPath(List<GridPosition> path)
        {
            _highlightedPath = path ?? new List<GridPosition>();
            RefreshCellColours();
        }

        /// <summary>Redraw the cell colours (a door opened: the square is Open now).</summary>
        public void RefreshTerrain() => RefreshCellColours();

        public void HighlightAttack(Combatant target)
        {
            _attackTarget = target;
            RefreshCellColours();
        }

        public void ClearHighlights()
        {
            _highlightedPath.Clear();
            _attackTarget = null;
            RefreshCellColours();
        }

        private void RefreshCellColours()
        {
            if (_cellImages == null) return;

            for (int x = 0; x < _grid.Width; x++)
            for (int y = 0; y < _grid.Height; y++)
            {
                var img = _cellImages[x, y];
                if (img == null) continue;

                var pos = new GridPosition(x, y);

                // Player-control overlays: the previewed route / area, then the marked options
                if (_preview.Contains(pos)) { img.color = Color.Lerp(BaseColour(x, y), _previewColour, 0.75f); continue; }

                // Actor cell
                if (_currentActor != null &&
                    _grid.TryGetPosition(_currentActor, out var actorPos) &&
                    actorPos == pos)
                {
                    img.color = CELL_ACTOR;
                    continue;
                }

                // Attack target cell
                if (_attackTarget != null &&
                    _grid.TryGetPosition(_attackTarget, out var tgtPos) &&
                    tgtPos == pos)
                {
                    img.color = CELL_ATTACK;
                    continue;
                }

                // Movement path
                if (_highlightedPath.Contains(pos))
                {
                    img.color = CELL_MOVE;
                    continue;
                }

                img.color = _marks.TryGetValue(pos, out var mk) ? Color.Lerp(BaseColour(x, y), mk, 0.45f) : BaseColour(x, y);
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // FULL REFRESH
        // ─────────────────────────────────────────────────────────────────────

        public void RefreshAll(List<Combatant> all)
        {
            foreach (var c in all)
                UpdateToken(c);
            RefreshCellColours();
        }
    }

    /// <summary>One grid cell's pointer events, passed to its GridVisual (player control pass 1).</summary>
    public class GridCellInput : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public GridVisual   Visual;
        public GridPosition Pos;
        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging) return;   // the end of a pan, not a click
            if (e.button == PointerEventData.InputButton.Left) Visual.RaiseClick(Pos, false);
            else if (e.button == PointerEventData.InputButton.Right) Visual.RaiseClick(Pos, true);
        }
        public void OnPointerEnter(PointerEventData e) => Visual.RaiseHover(Pos);
        public void OnPointerExit(PointerEventData e)  => Visual.RaiseHover(null);
    }

    /// <summary>
    /// Pan and zoom the map (player control pass 1): the mouse wheel zooms around the pointer (×0.5–×4), dragging with
    /// any button pans, Home resets. On the grid window; cell clicks still go to the cells (a drag is not a click).
    /// </summary>
    public class GridCamera : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler
    {
        public RectTransform Map;
        const float MinZoom = 0.5f, MaxZoom = 4f;

        public void OnBeginDrag(PointerEventData e) { }
        public void OnDrag(PointerEventData e)
        {
            if (Map == null) return;
            var canvas = GetComponentInParent<Canvas>();
            float k = canvas != null ? canvas.scaleFactor : 1f;
            Map.anchoredPosition += e.delta / k;
        }

        public void OnScroll(PointerEventData e)
        {
            if (Map == null || Mathf.Approximately(e.scrollDelta.y, 0)) return;
            float s0 = Map.localScale.x;
            float s1 = Mathf.Clamp(s0 * (e.scrollDelta.y > 0 ? 1.15f : 1f / 1.15f), MinZoom, MaxZoom);
            if (Mathf.Approximately(s0, s1)) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Map, e.position, e.pressEventCamera, out var before);
            Map.localScale = new Vector3(s1, s1, 1);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Map, e.position, e.pressEventCamera, out var after);
            Map.anchoredPosition += (after - before) * s1;   // keep the point under the pointer where it was
        }

        void Update()
        {
            if (Map != null && Keyboard.current != null && Keyboard.current.homeKey.wasPressedThisFrame)
            { Map.localScale = Vector3.one; Map.anchoredPosition = Vector2.zero; }
        }
    }
}
