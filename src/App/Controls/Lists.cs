// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026, 2027 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
//
// This file is part of RGB Manager for MSI Laptops.
//
// RGB Manager for MSI Laptops is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, version 3.
//
// RGB Manager for MSI Laptops is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with RGB Manager for MSI Laptops.  If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Drawing;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    public class ListItem
    {
        public string Text;
        public string Subtitle;
        public object Tag;
        public string Group;
        /// <summary>Nesting level (0 = top): the row is indented by it (the layers inside a group - a trigger or a sequence).</summary>
        public int Depth;
        /// <summary>true: a dragged row may be dropped INTO this row (a group: a trigger or a sequence), not only before / after it.</summary>
        public bool CanContain;
        /// <summary>
        /// Small round marks drawn after the row's text, one per character - a filled green circle
        /// (amber before) with the letter in it. The app has one: "H" = the device plays this effect by itself,
        /// completely (the ring for "a simpler version" and the "S" every effect carried are gone - they said
        /// nothing a user could act on). null = none. What the explain mode says about them:
        /// DarkListView.BadgeTitle / BadgeText.
        /// </summary>
        public string Badges;
        /// <summary>
        /// What the row is, for the explain mode with the pointer on it: an effect's
        /// description, under the row's text as its title. null = the list's own explanation.
        /// </summary>
        public string Help;
        /// <summary>true: this row has no eye button although the list shows eyes (ShowEye) - there is nothing to preview (a trigger, a sequence).</summary>
        public bool NoEye;
        /// <summary>The colors of a theme, drawn as a strip at the row's right end. null = none.</summary>
        public Color[] Colors;
        /// <summary>
        /// true: the row is painted muted but stays selectable (a layer whose effect this zone's device cannot show -
        /// it is kept, marked and left out, and can still be looked at or deleted).
        /// </summary>
        public bool Muted;
        /// <summary>
        /// true: the row is grayed out and cannot be chosen - no selection, no activation, no preview, no
        /// drag, and the arrow keys pass over it; its second line says why (an effect the zone cannot show: the effect
        /// list shows it so, rather than hiding it).
        /// </summary>
        public bool Disabled;

        public ListItem() { }
        public ListItem(string text, object tag) { Text = text; Tag = tag; }
        public ListItem(string text, string subtitle, object tag, string group) { Text = text; Subtitle = subtitle; Tag = tag; Group = group; }
        public override string ToString() { return Text ?? ""; }
    }

    public class LayerListItem : ListItem
    {
        public readonly Layer Layer;
        public LayerListItem(Layer layer, string text, string subtitle) { Layer = layer; Tag = layer; Text = text; Subtitle = subtitle; }
    }

    public class ListItemEventArgs : EventArgs
    {
        public readonly ListItem Item;
        public ListItemEventArgs(ListItem item) { Item = item; }
    }

    /// <summary>Where a dragged row was dropped relative to the target row.</summary>
    public enum DropPlace { Before = 0, After = 1, Into = 2 }

    /// <summary>What a screen reader learns of a DarkListView: a list of its rows (RowAccessible), and the selected row's text as its value.</summary>
    sealed class ListAccessible : ControlAccessible
    {
        readonly DarkListView _list;
        public ListAccessible(DarkListView list) : base(list) { _list = list; }
        public override int GetChildCount() { return _list.Items.Count; }
        public override AccessibleObject GetChild(int index) { return index >= 0 && index < _list.Items.Count ? new RowAccessible(_list, index) : null; }
        public override int FocusedChild { get { return _list.Focused ? _list.SelectedIndex : -1; } }
        public override string Value { get { ListItem it = _list.SelectedItem; return it != null ? it.Text : base.Value; } }
    }

    /// <summary>One row of a DarkListView for a screen reader: its text and second line, selected or not, its place in the window; selecting it selects the row.</summary>
    sealed class RowAccessible : AccessibleObject
    {
        readonly DarkListView _list;
        readonly int _item;

        public RowAccessible(DarkListView list, int item) { _list = list; _item = item; }

        ListItem Item { get { return _item >= 0 && _item < _list.Items.Count ? _list.Items[_item] : null; } }

        public override string Name
        {
            get
            {
                ListItem it = Item;
                if (it == null) return null;
                return string.IsNullOrEmpty(it.Subtitle) ? it.Text : it.Text + ", " + it.Subtitle;
            }
        }

        public override AccessibleRole Role { get { return AccessibleRole.ListItem; } }

        public override AccessibleStates State
        {
            get
            {
                ListItem it = Item;
                if (it != null && it.Disabled) return AccessibleStates.Unavailable;   // a grayed row cannot be chosen
                AccessibleStates s = AccessibleStates.Selectable | AccessibleStates.Focusable;
                if (_item == _list.SelectedIndex) { s |= AccessibleStates.Selected; if (_list.Focused) s |= AccessibleStates.Focused; }
                return s;
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                Rectangle r = _list.RowBounds(_item);
                return r.IsEmpty ? r : _list.RectangleToWindow(r);
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.TakeFocus | AccessibleSelection.AddSelection)) != 0) _list.SelectedIndex = _item;
        }
    }

    public class ItemDropEventArgs : EventArgs
    {
        public readonly int From;         // index of the dragged item
        public readonly int Target;       // index of the item it was dropped on / next to
        public readonly DropPlace Place;
        public ItemDropEventArgs(int from, int target, DropPlace place) { From = from; Target = target; Place = place; }
    }

    /// <summary>
    /// Custom-painted vertical list with optional group headers, hover, selection, keyboard navigation,
    /// mouse-wheel scrolling, a slim custom scrollbar, indented rows (ListItem.Depth) and - with AllowDrag - a
    /// drag of a row to another place (ItemDropped says where: before or after a row, or into a row that can
    /// contain others). UI thread only.
    /// </summary>
    public class DarkListView : DarkControl, IExplainParts
    {
        struct Row { public int Item; public string Header; public int Y; public int H; }

        List<ListItem> _items = new List<ListItem>();
        readonly List<Row> _rows = new List<Row>();
        int _contentH, _scroll, _hoverRow = -1, _selected = -1, _hoverEye = -1;
        bool _dragThumb, _hoverBar, _showEye;
        // the highlight under the pointer and the selection fade from row to row (keys: row index / item
        // index), the wheel glides, the scroll thumb's highlight comes and goes
        FadeSet _hoverFades, _selFades;
        WheelGlide _wheel;   // the wheel glides (the same as in ScrollHost and ParamPanel)
        Fade _barFade;
        int _dragOffset;
        int _itemH = 30;                  // a row without a second line (ItemHeight)
        const int SubH = 44, HeaderH = 26;   // a row with a second line, a group header (logical px)
        bool _wrapTitles;                 // WrapTitles
        int _rowsWidth;                   // the width the rows were laid out at (a wrapped title depends on it)
        bool _showGroups = true;
        // row drag
        bool _allowDrag, _dragging;
        int _pressItem = -1, _dropRow = -1;
        Point _pressPt;
        DropPlace _dropPlace;

        public event EventHandler SelectedChanged;
        /// <summary>Double-click / Enter on an item.</summary>
        public event EventHandler ItemActivated;
        /// <summary>Mouse click on an item, after SelectedChanged.</summary>
        public event EventHandler ItemClicked;
        /// <summary>Click on a grayed item: it is not selected; the owner may say how it gets free.</summary>
        public event EventHandler<ListItemEventArgs> DisabledClicked;
        /// <summary>Click on an item's eye button (ShowEye): the item is not selected, ItemClicked is not raised.</summary>
        public event EventHandler<ListItemEventArgs> ItemEyeClicked;
        /// <summary>A row was dragged and dropped somewhere else (AllowDrag). The list itself does not move anything: the owner rebuilds the items.</summary>
        public event EventHandler<ItemDropEventArgs> ItemDropped;

        /// <summary>true: every item row carries an eye button at its right (preview). Default false.</summary>
        public bool ShowEye { get { return _showEye; } set { _showEye = value; Invalidate(); } }
        /// <summary>What the rows' button shows: an eye, or the bin of the color themes' list (ItemEyeClicked deletes there).</summary>
        public ButtonGlyph RowGlyph = ButtonGlyph.Eye;
        /// <summary>The room a row's strip of colors takes from its text (ListItem.Colors).</summary>
        internal static int StripRoom { get { return Theme.S(96 + 12); } }
        int RightRoom(ListItem it) { return (_showEye ? EyeSide + Theme.S(8) : 0) + (it.Colors != null ? StripRoom : 0); }

        /// <summary>true: rows can be dragged to another place (ItemDropped). Default false.</summary>
        public bool AllowDrag { get { return _allowDrag; } set { _allowDrag = value; } }

        /// <summary>
        /// What the list says while it holds no item - "No rules yet: Add rule makes one" -, in its
        /// middle, inside a thin edge of its own; empty (the default): nothing. An empty list of a card was a blank of the
        /// card's color without an edge, and nobody saw that a list was there (Settings' per-app rules and timed actions).
        /// </summary>
        public string EmptyText { get { return _emptyText; } set { _emptyText = value ?? ""; Invalidate(); } }
        string _emptyText = "";

        int IndentOf(ListItem it) { return it == null ? 0 : Theme.S(16) * Math.Max(0, it.Depth); }

        /// <summary>
        /// A title too long for its row wraps onto
        /// as many lines as it needs, the row growing by them, instead of ending in "..." - the layer list's triggers name
        /// their conditions ("Trigger: Every 10 minutes + Battery full + Battery charging + App asks for attention").
        /// </summary>
        public bool WrapTitles { get { return _wrapTitles; } set { _wrapTitles = value; RefreshItems(); } }

        /// <summary>The lines of a title that does not fit its row (WrapTitles; two or more), else null.</summary>
        List<string> TitleLines(ListItem it)
        {
            if (!_wrapTitles || Width <= 0 || it == null || string.IsNullOrEmpty(it.Text)) return null;   // (no width yet: laid out again once it has one, OnResize)
            int w = TitleWidth(it);
            if (UiUtil.Measure(it.Text, Theme.Body).Width <= w) return null;
            List<string> lines = UiUtil.WrapLines(it.Text, Theme.Body, w);
            return lines.Count < 2 ? null : lines;
        }

        /// <summary>The width a title may take: the row's text room, a scroll bar's room always kept (the rows decide whether there is one).</summary>
        int TitleWidth(ListItem it)
        {
            int textRight = Width - Theme.S(12) - Theme.S(6) - RightRoom(it);
            return Math.Max(1, textRight - (Theme.S(12) + IndentOf(it)) - BadgeRoom(it));
        }

        /// <summary>The room a row's badges take at the right of its text (0 without any).</summary>
        static int BadgeRoom(ListItem it) { return it == null || string.IsNullOrEmpty(it.Badges) ? 0 : Theme.S(8) + it.Badges.Length * (Theme.S(16) + Theme.S(3)); }

        /// <summary>The badges of a row from x on, centred on cy (see ListItem.Badges).</summary>
        static void DrawBadges(Graphics g, string badges, int x, int cy)
        {
            int d = Theme.S(16);
            Font f = Theme.Bold(10);
            foreach (char ch in badges)
            {
                // green (it was the amber of a warning): the mark says what the device CAN do
                using (var b = new SolidBrush(Theme.Ok)) g.FillEllipse(b, new RectangleF(x, cy - d / 2f, d, d));
                UiUtil.DrawText(g, ch.ToString(), f, new Rectangle(x, cy - d / 2, d, d), Color.FromArgb(8, 28, 16), UiUtil.TfCenter);
                x += d + Theme.S(3);
            }
        }

        /// <summary>
        /// Where the badges of a row stand (client coordinates; Empty: the row has none - or, a two-line row, no room
        /// for them) and the width that leaves for the row's text. The badges follow the text (the first line of a
        /// two-line row). In a one-line row - the effect list, where they are what the row is read for - a long name
        /// gives way to them; in a two-line row (the layers) the text goes first: badges that would cut it short are
        /// left out. Paint and the explain mode both ask here, so what is pointed at is what is drawn.
        /// </summary>
        Rectangle BadgeRect(int rowIndex, out int nameW)
        {
            nameW = 1;
            if (rowIndex < 0 || rowIndex >= _rows.Count || _rows[rowIndex].Item < 0 || _rows[rowIndex].Item >= _items.Count) return Rectangle.Empty;
            Row r = _rows[rowIndex];
            ListItem it = _items[r.Item];
            Font body = Theme.Body;
            int right = Width - (HasBar ? Theme.S(12) : Theme.S(4));
            int tx = Theme.S(12) + IndentOf(it);
            int textRight = right - Theme.S(6) - RightRoom(it);
            int room = BadgeRoom(it);
            bool twoLines = !string.IsNullOrEmpty(it.Subtitle);
            List<string> title = TitleLines(it);
            int textW = room > 0 ? UiUtil.Measure(title != null ? title[0] : it.Text ?? "", body).Width : 0;
            if (room > 0 && twoLines && title == null && textW + room > textRight - tx) room = 0;
            nameW = Math.Max(1, textRight - tx - room);
            if (room <= 0) return Rectangle.Empty;
            int d = Theme.S(16), y = r.Y - _scroll, lines = title != null ? title.Count : 1;
            int cy = twoLines ? y + (r.H - lines * body.Height - Theme.Small.Height - Theme.S(1)) / 2 + body.Height / 2
                     : title != null ? y + (r.H - lines * body.Height) / 2 + body.Height / 2 : y + r.H / 2;
            return new Rectangle(tx + Math.Min(nameW, textW) + Theme.S(8), cy - d / 2, room - Theme.S(8), d);
        }

        /// <summary>true while a client point rests on the badges of a row (a few pixels of slack: the marks are small).</summary>
        bool OnBadges(int rowIndex, Point p)
        {
            int nameW;
            Rectangle br = BadgeRect(rowIndex, out nameW);
            if (br.IsEmpty) return false;
            br.Inflate(Theme.S(3), Theme.S(3));
            return br.Contains(p);
        }

        /// <summary>
        /// What the badges of the rows mean: the explain mode shows it while the pointer rests on a badge
        /// instead of the list's own explanation (IExplainParts). null = the badges say nothing of their own.
        /// </summary>
        public string BadgeTitle, BadgeText;

        /// <summary>What the rows' eye buttons do, in the explain mode with the pointer on one; null = the row's own words.</summary>
        public string EyeText;

        /// <summary>What a row without words of its own (ListItem.Help) says in the explain mode, under its text: a drop-down's open list gives its box's explanation. null = the list's own.</summary>
        public string RowsText;

        /// <summary>A row's marks, its eye and the row itself (ListItem.Help) explain themselves; the headings and the bare room are the list's (every row of the effect list showed the list's explanation, whatever the effect).</summary>
        bool IExplainParts.ExplainAt(Point client, out string key, out string title, out string text)
        {
            key = null; title = null; text = null;
            int row = RowAt(client);
            if (!string.IsNullOrEmpty(BadgeText) && OnBadges(row, client)) { key = "badge"; title = BadgeTitle; text = BadgeText; return true; }
            if (row < 0 || _rows[row].Item < 0) return false;
            if (!string.IsNullOrEmpty(EyeText) && EyeRect(row).Contains(client)) { key = "eye"; title = L.T("Preview"); text = EyeText; return true; }
            ListItem it = _items[_rows[row].Item];
            string say = !string.IsNullOrEmpty(it.Help) ? it.Help : RowsText;
            if (string.IsNullOrEmpty(say)) return false;
            key = "row" + row.ToString(System.Globalization.CultureInfo.InvariantCulture); title = it.Text; text = say;
            return true;
        }

        /// <summary>UI shots: true when the row of an item carries an eye button.</summary>
        internal bool TestHasEye(ListItem it)
        {
            int idx = _items.IndexOf(it);
            for (int i = 0; idx >= 0 && i < _rows.Count; i++) if (_rows[i].Item == idx) return !EyeRect(i).IsEmpty;
            return false;
        }

        /// <summary>UI shots: scrolls the list until its last grayed row (ListItem.Disabled) is in the picture - the rows above it with it; false when it has none.</summary>
        internal bool TestScrollToDisabled()
        {
            int i = _items.FindLastIndex(it => it.Disabled);
            if (i < 0) return false;
            EnsureVisible(i);
            return true;
        }

        /// <summary>UI shots: the middle of the first badge of the first row that has any, scrolled into view (Empty: no row has one).</summary>
        internal Point TestBadgePoint()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                int nameW;
                if (BadgeRect(i, out nameW).IsEmpty) continue;
                EnsureVisible(_rows[i].Item);
                Rectangle br = BadgeRect(i, out nameW);   // where it stands now
                return new Point(br.X + Theme.S(8), br.Y + br.Height / 2);
            }
            return Point.Empty;
        }

        int EyeSide { get { return Theme.S(22); } }

        /// <summary>The eye button of a row in client coordinates (Empty when eyes are off, the row is a header or the row has none: ListItem.NoEye).</summary>
        Rectangle EyeRect(int rowIndex)
        {
            if (!_showEye || rowIndex < 0 || rowIndex >= _rows.Count || _rows[rowIndex].Item < 0 || _items[_rows[rowIndex].Item].NoEye) return Rectangle.Empty;
            Row r = _rows[rowIndex];
            int right = Width - (HasBar ? Theme.S(12) : Theme.S(4));
            int side = EyeSide;
            return new Rectangle(right - side - Theme.S(4), r.Y - _scroll + (r.H - side) / 2, side, side);
        }

        public DarkListView() : base(true)
        {
            DoubleClicks = true;   // a double-click on a row means something here (DarkControl switches the style off for everything that acts on a click)
            Size = Theme.SZ(220, 300);
            AccessibleRole = AccessibleRole.List;
        }

        // A screen reader sees the rows: one child each, named by its text (and its second line),
        // selected or not, where it stands; it hears a new selection (Select). The list was one unnamed "client".
        protected override AccessibleObject CreateAccessibilityInstance() { return new ListAccessible(this); }

        /// <summary>The rectangle of an item's row in client coordinates (empty when it has none) - for a screen reader, and the UI shots (TestRowRect).</summary>
        internal Rectangle RowBounds(int item)
        {
            CheckScale();
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Item == item) return new Rectangle(0, _rows[i].Y - _scroll, Width, _rows[i].H);
            return Rectangle.Empty;
        }

        /// <summary>The item list, to read (SetItems replaces it).</summary>
        public List<ListItem> Items { get { return _items; } }

        public int ItemHeight { get { return _itemH; } set { _itemH = value; RefreshItems(); } }
        public bool ShowGroups { get { return _showGroups; } set { _showGroups = value; RefreshItems(); } }

        /// <summary>
        /// Replaces the items; the selection is kept when an item with the same Tag exists. So is a
        /// row pressed or dragged right now - found again by its Tag; when the new items do not have it, the drag ends
        /// without a drop. The drag was kept by the row's NUMBER: a list filled anew under it (a profile changed by a rule,
        /// a schedule or a hotkey while a layer was dragged) dropped whatever layer had that number in the new list.
        /// </summary>
        public void SetItems(IEnumerable<ListItem> items)
        {
            object tag = SelectedItem != null ? SelectedItem.Tag : null;
            bool pressed = _pressItem >= 0;
            object pressedTag = pressed && _pressItem < _items.Count ? _items[_pressItem].Tag : null;
            _items = items != null ? new List<ListItem>(items) : new List<ListItem>();
            Rebuild();
            if (pressed)
            {
                int again = -1;
                if (pressedTag != null)
                    for (int i = 0; i < _items.Count; i++)
                        if (_items[i].Tag != null && (ReferenceEquals(_items[i].Tag, pressedTag) || _items[i].Tag.Equals(pressedTag))) { again = i; break; }
                if (again < 0) EndDrag(false);
                else
                {
                    _pressItem = again;
                    _dropRow = -1; _dropLineY = -1;
                    if (_dragging) { try { UpdateDrop(PointToClient(Application.MousePosition)); } catch { } }   // the drop place in the new rows
                }
            }
            int idx = -1;
            if (tag != null)
                for (int i = 0; i < _items.Count; i++)
                    if (_items[i].Tag != null && (ReferenceEquals(_items[i].Tag, tag) || _items[i].Tag.Equals(tag))) { idx = i; break; }
            bool lost = _selected >= 0 && idx < 0;
            _selected = idx;
            _hoverRow = -1;
            ShowRowTip(-1);
            if (_hoverFades != null) _hoverFades.Clear();   // the keys are row and item numbers: they mean other rows now
            if (_selFades != null) _selFades.Clear();
            if (idx >= 0) EnsureVisible(idx);
            Invalidate();
            if (lost && SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }

        /// <summary>The rows again from the items (a setting that changes them: ItemHeight, ShowGroups, ClearOnEmptyClick).</summary>
        void RefreshItems()
        {
            Rebuild();
            if (_selected >= _items.Count) _selected = -1;
            Invalidate();
        }

        double _rowsScale;   // the Theme.Scale the rows were laid out at (Rebuild)

        /// <summary>
        /// The rows keep device px: after a change of scale (the window on a screen of another
        /// DPI) they are laid out again at the new one before they are painted, hit or measured - every list, also one whose
        /// owner does not relay it out (a developer tool's). Until then each page's Relayout had to remember RefreshItems
        /// for its lists, and Settings › Developers' package list kept its old rows.
        /// </summary>
        void CheckScale() { if (_rowsScale != Theme.Scale) Rebuild(); }

        void Rebuild()
        {
            _rowsScale = Theme.Scale;
            _rowsWidth = Width;
            _rows.Clear();
            int y = Theme.S(4);
            if (_showGroups)
            {
                var order = new List<string>();
                var groups = new Dictionary<string, List<int>>();
                for (int i = 0; i < _items.Count; i++)
                {
                    string gname = _items[i].Group ?? "";
                    List<int> l;
                    if (!groups.TryGetValue(gname, out l)) { l = new List<int>(); groups[gname] = l; order.Add(gname); }
                    l.Add(i);
                }
                foreach (string gname in order)
                {
                    if (gname.Length > 0)
                    {
                        var hr = new Row(); hr.Item = -1; hr.Header = gname; hr.Y = y; hr.H = Theme.S(HeaderH);
                        _rows.Add(hr); y += hr.H;
                    }
                    foreach (int i in groups[gname]) { y = AddItemRow(i, y); }
                }
            }
            else
            {
                for (int i = 0; i < _items.Count; i++) y = AddItemRow(i, y);
            }
            _contentH = y + BottomRoom;
            ClampScroll();
        }

        /// <summary>
        /// The room under the last row. A list that lets go of its selection on a click under its rows keeps some room there
        /// even when the rows fill it: scrolled to the end, there is always a strip to click (found at 1100 x 700,
        /// where the layer list was full and there was no empty room left to click).
        /// </summary>
        int BottomRoom { get { return Theme.S(_clearOnEmptyClick ? 22 : 4); } }

        /// <summary>
        /// The height that shows the first maxRows rows (a group header is a row; int.MaxValue: all of them) with the list's
        /// margins - in device px, from the rows as they are laid out now: a list given it shows them without a scroll bar.
        /// Its owners worked it out from the logical row heights, which drift from the list's own sum
        /// by the rounding of every row: at 175 % Settings › Developers gave its package list 3 px less than its rows took (a
        /// scroll bar with 3 px of travel, which then took the wheel), and a drop-down's list was 2 px taller than its rows.
        /// </summary>
        public int HeightForRows(int maxRows)
        {
            CheckScale();
            if (maxRows >= _rows.Count) return _contentH;
            if (maxRows <= 0) return Theme.S(4) + BottomRoom;
            Row last = _rows[maxRows - 1];
            return last.Y + last.H + BottomRoom;
        }

        int AddItemRow(int i, int y)
        {
            var r = new Row(); r.Item = i; r.Y = y;
            r.H = Theme.S(string.IsNullOrEmpty(_items[i].Subtitle) ? _itemH : SubH);
            List<string> title = TitleLines(_items[i]);
            if (title != null) r.H += Theme.Body.Height * (title.Count - 1);   // a title on several lines (WrapTitles)
            _rows.Add(r);
            return y + r.H;
        }

        int MaxScroll { get { return Math.Max(0, _contentH - Height); } }
        void ClampScroll() { if (_scroll > MaxScroll) _scroll = MaxScroll; if (_scroll < 0) _scroll = 0; }
        bool HasBar { get { return _contentH > Height; } }

        public int SelectedIndex
        {
            get { return _selected; }
            set { Select(value, true); }
        }

        public ListItem SelectedItem { get { return _selected >= 0 && _selected < _items.Count ? _items[_selected] : null; } }

        public void SetSelectedIndexSilent(int idx) { Select(idx, false); }

        /// <summary>UI shots: how far the list is scrolled, in pixels.</summary>
        public int TestScroll { get { return _scroll; } }

        /// <summary>Selects the first item whose Tag equals tag (or clears the selection). Returns the index.</summary>
        public int SelectByTag(object tag, bool raise)
        {
            int idx = -1;
            if (tag != null)
                for (int i = 0; i < _items.Count; i++)
                    if (_items[i].Tag != null && (ReferenceEquals(_items[i].Tag, tag) || _items[i].Tag.Equals(tag))) { idx = i; break; }
            Select(idx, raise);
            return idx;
        }

        void Select(int idx, bool raise)
        {
            if (idx < -1 || idx >= _items.Count) idx = -1;
            if (idx >= 0 && _items[idx].Disabled) idx = -1;   // a grayed row is never selected, by a click, a key or the code
            if (idx == _selected) return;
            if (_selFades == null) _selFades = new FadeSet(this);
            _selFades.Set(_selected, false, Motion.Switch, Motion.Switch);
            _selFades.Set(idx, true, Motion.Switch, Motion.Switch);
            _selected = idx;
            if (idx >= 0) EnsureVisible(idx);
            Invalidate();
            if (idx >= 0 && IsHandleCreated)
            {
                // a screen reader hears the new selection - and reads it when the list has the focus
                try { AccessibilityNotifyClients(AccessibleEvents.Selection, idx); if (Focused) AccessibilityNotifyClients(AccessibleEvents.Focus, idx); } catch { }
            }
            if (raise && SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }

        public void EnsureVisible(int itemIndex)
        {
            CheckScale();
            for (int r = 0; r < _rows.Count; r++)
            {
                if (_rows[r].Item != itemIndex) continue;
                Row row = _rows[r];
                int top = row.Y, bottom = row.Y + row.H;
                // show the group header too when it is directly above
                if (r > 0 && _rows[r - 1].Item < 0) top = _rows[r - 1].Y;
                StopGlide();
                if (top - _scroll < 0) _scroll = top;
                else if (bottom - _scroll > Height) _scroll = bottom - Height;
                ClampScroll();
                return;
            }
        }

        public void ScrollBy(int px) { StopGlide(); _scroll += px; ClampScroll(); FollowPointer(); Invalidate(); }

        /// <summary>A wheel message: a whole notch (notchPx) glides, a precision touchpad's small steps move the rows at once (WheelGlide).</summary>
        public void Wheel(int delta, int notchPx)
        {
            if (_wheel == null)
                _wheel = new WheelGlide(this, delegate { return _scroll; }, delegate { return MaxScroll; }, ScrollBy, delegate(int v)
                {
                    _scroll = v; ClampScroll();
                    FollowPointer();
                    Invalidate();
                });
            _wheel.Wheel(delta, notchPx, Theme.S(_itemH) * 2);
        }

        /// <summary>
        /// The rows moved under the pointer: the row under it is the hovered one - or, while a row is dragged, the drop place
        /// is where the pointer is now (the drop line stayed in the gap it was in before the wheel
        /// turned, until the mouse moved, and a drop then landed where the eye no longer saw it).
        /// </summary>
        void FollowPointer()
        {
            Point p;
            try { p = PointToClient(Application.MousePosition); } catch { return; }
            if (_dragging) UpdateDrop(p); else UpdateHover(p);
        }

        // ---- the edge of the list while a row is dragged ----
        // A row held near the top or the bottom edge - or past it - scrolls the rows that way, faster the nearer the
        // edge, and the drop place follows: a layer list longer than its column had no way to carry a row to a place
        // out of sight but the wheel during the drag.
        Ui.Timer _edgeTimer;

        void StartEdgeScroll()
        {
            if (_edgeTimer == null)
            {
                _edgeTimer = new Ui.Timer();
                _edgeTimer.Interval = 30;
                _edgeTimer.Tick += delegate { try { EdgeScrollStep(PointToClient(Application.MousePosition)); } catch { } };
            }
            _edgeTimer.Start();
        }

        void StopEdgeScroll() { if (_edgeTimer != null) _edgeTimer.Stop(); }

        /// <summary>One step of the edge scroll for the pointer at p (client): true when the rows moved (the drop place moved with them).</summary>
        bool EdgeScrollStep(Point p)
        {
            if (!_dragging || !HasBar) return false;
            int edge = Theme.S(24), most = Theme.S(16), step = 0;
            if (p.Y < edge) step = -Math.Min(most, Math.Max(1, (edge - p.Y) * most / edge));
            else if (p.Y > Height - edge) step = Math.Min(most, Math.Max(1, (p.Y - (Height - edge)) * most / edge));
            if (step == 0) return false;
            int before = _scroll;
            StopGlide();
            _scroll += step; ClampScroll();
            if (_scroll == before) return false;
            UpdateDrop(p);
            Invalidate();
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _edgeTimer != null) { _edgeTimer.Stop(); _edgeTimer.Dispose(); _edgeTimer = null; }
            base.Dispose(disposing);
        }

        /// <summary>Every other way of scrolling is immediate and ends a glide where it is.</summary>
        void StopGlide() { if (_wheel != null) _wheel.Stop(_scroll); }

        void ShowBar()
        {
            bool on = _dragThumb || _hoverBar;
            if (_barFade == null) { if (!on) return; _barFade = new Fade(this, 0.0); }
            _barFade.To(on ? 1.0 : 0.0, on ? Motion.HoverIn : Motion.HoverOut);
        }

        int RowAt(Point p)
        {
            CheckScale();
            if (p.X < 0 || p.X >= Width - (HasBar ? Theme.S(10) : 0)) return -1;
            int y = p.Y + _scroll;
            for (int i = 0; i < _rows.Count; i++) if (y >= _rows[i].Y && y < _rows[i].Y + _rows[i].H) return i;
            return -1;
        }

        Rectangle BarRect { get { return new Rectangle(Width - Theme.S(8), Theme.S(2), Theme.S(6), Height - Theme.S(4)); } }

        Rectangle ThumbRect
        {
            get
            {
                Rectangle bar = BarRect;
                if (!HasBar) return Rectangle.Empty;
                int th = Math.Max(Theme.S(20), (int)((long)bar.Height * Height / _contentH));
                int ty = bar.Y + (int)((long)(bar.Height - th) * _scroll / Math.Max(1, MaxScroll));
                return new Rectangle(bar.X, ty, bar.Width, th);
            }
        }

        string _rowTip;

        /// <summary>
        /// A row whose text is cut off with "..." says all of it in a hover box while the pointer is on it (a
        /// trigger's row names its conditions, and "Trigger: Charger unplugged + Battery below 20 %" does not fit the
        /// layer column - there was no way to read the rest). Rows that fit have none.
        /// </summary>
        void ShowRowTip(int row)
        {
            string tip = null;
            try
            {
                if (row >= 0 && row < _rows.Count && _rows[row].Item >= 0 && _rows[row].Item < _items.Count)
                {
                    ListItem it = _items[_rows[row].Item];
                    int right = Width - (HasBar ? Theme.S(12) : Theme.S(4));
                    int room = right - Theme.S(6) - RightRoom(it) - (Theme.S(12) + IndentOf(it));   // as it is painted: a theme's strip of colors was not counted
                    List<string> title = TitleLines(it);
                    bool cut = (title != null ? title.Exists(l => UiUtil.Measure(l, Theme.Body).Width > TitleWidth(it))
                                              : UiUtil.Measure(it.Text ?? "", Theme.Body).Width > room - (string.IsNullOrEmpty(it.Subtitle) ? BadgeRoom(it) : 0))
                            || (!string.IsNullOrEmpty(it.Subtitle) && UiUtil.Measure(it.Subtitle, Theme.Small).Width > room);
                    if (cut) tip = string.IsNullOrEmpty(it.Subtitle) ? it.Text : it.Text + "\r\n" + it.Subtitle;
                }
            }
            catch { tip = null; }
            if (tip == _rowTip) return;
            _rowTip = tip;
            UiUtil.SetHoverBox(this, tip);
        }

        /// <summary>UI shots: the tip of a row as the pointer would get it (and no tip left behind).</summary>
        internal string TestRowTip(int row) { ShowRowTip(row); string t = _rowTip; ShowRowTip(-1); return t; }

        // ---- mouse ----
        void UpdateHover(Point p)
        {
            int r = RowAt(p);
            if (r >= 0 && _rows[r].Item < 0) r = -1;
            bool hb = HasBar && p.X >= BarRect.X - Theme.S(4) && p.X < Width && p.Y >= 0 && p.Y < Height;
            int eye = r >= 0 && EyeRect(r).Contains(p) ? r : -1;
            if (r != _hoverRow || hb != _hoverBar || eye != _hoverEye)
            {
                bool tipChanges = r != _hoverRow;
                if (r != _hoverRow)
                {
                    if (_hoverFades == null) _hoverFades = new FadeSet(this);
                    _hoverFades.Set(_hoverRow, false, Motion.HoverIn, Motion.HoverOut);
                    // a grayed row does not light up under the pointer: nothing there can be chosen
                    _hoverFades.Set(r >= 0 && !_items[_rows[r].Item].Disabled ? r : -1, true, Motion.HoverIn, Motion.HoverOut);
                }
                if (tipChanges) ShowRowTip(r);
                _hoverRow = r; _hoverBar = hb; _hoverEye = eye;
                ShowBar();
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragThumb)
            {
                Rectangle bar = BarRect; int th = ThumbRect.Height;
                int span = Math.Max(1, bar.Height - th);
                StopGlide();
                _scroll = (int)((long)(e.Y - bar.Y - _dragOffset) * MaxScroll / span);
                ClampScroll(); Invalidate();
                return;
            }
            if (_pressItem >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                if (!_dragging && (Math.Abs(e.X - _pressPt.X) + Math.Abs(e.Y - _pressPt.Y)) > Theme.S(6)) { _dragging = true; Capture = true; Cursor = CursorShape.SizeAll; StartEdgeScroll(); }
                if (_dragging) { UpdateDrop(e.Location); Invalidate(); return; }
            }
            UpdateHover(e.Location);
        }

        /// <summary>
        /// The drop target under the pointer (with the LEVEL it lands on). A dragged row goes into a GAP between
        /// two rows - the upper half of a row means the gap above it, the lower half the gap below - or, dropped on the
        /// middle of a row that can contain rows, into that row. At the end of a group a gap belongs to several levels
        /// at once: after the group's last row inside the group, after the group in the list it sits in, and so on
        /// outwards. Which one is meant is said by where the pointer is: close to the row above the gap (its lower
        /// half) = at that row's level, inside its group; on the row below the gap = at THAT row's level; under the
        /// last row of the list every half row further down is one level further out (a row dropped well below a
        /// trigger at the end of the list lands behind the trigger, not in it - before, there was no way out of a
        /// group at the end of the list); and a pointer left of a level's indent never means that level. The drop line
        /// is drawn at the level's indent, so what will happen is seen before the button comes up.
        /// </summary>
        void UpdateDrop(Point p)
        {
            int y = p.Y + _scroll;
            _dropRow = -1; _dropLineY = -1; _dropDepth = 0;
            int first = FirstItemRow();
            if (first < 0) return;
            int fromRow = -1, blockEnd = -1;   // the dragged row and the last row of what it holds
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Item == _pressItem && _pressItem >= 0) { fromRow = i; break; }
            if (fromRow >= 0)
            {
                blockEnd = fromRow;
                int dFrom = DepthOfRow(fromRow);
                for (int i = fromRow + 1; i < _rows.Count; i++) { if (_rows[i].Item < 0) continue; if (DepthOfRow(i) > dFrom) blockEnd = i; else break; }
            }
            int over = -1;
            for (int i = 0; i < _rows.Count; i++) { Row r = _rows[i]; if (r.Item >= 0 && y >= r.Y && y < r.Y + r.H) { over = i; break; } }
            int above, below;
            if (over >= 0)
            {
                Row r = _rows[over];
                ListItem it = _items[r.Item];
                int third = r.H / 3;
                if (it.CanContain && y >= r.Y + third && y < r.Y + r.H - third)
                {
                    if (fromRow >= 0 && over >= fromRow && over <= blockEnd) return;   // into itself or into what it holds: nowhere
                    _dropRow = over; _dropPlace = DropPlace.Into; _dropDepth = DepthOfRow(over) + 1;
                    return;
                }
                if (y < r.Y + r.H / 2) { below = over; above = PrevItemRow(over); }
                else { above = over; below = NextItemRow(over); }
            }
            else
            {
                above = -1; below = -1;
                for (int i = 0; i < _rows.Count; i++)
                {
                    Row r = _rows[i];
                    if (r.Item < 0) continue;
                    if (r.Y + r.H <= y) above = i;
                    else if (below < 0 && r.Y >= y) below = i;
                }
            }
            int dA = above >= 0 ? DepthOfRow(above) : 0, dB = below >= 0 ? DepthOfRow(below) : 0;
            int min = below >= 0 ? dB : 0;
            int max = above >= 0 ? dA + (_items[_rows[above].Item].CanContain ? 1 : 0) : 0;
            if (max < min) max = min;
            int prefer;
            if (over >= 0 && over == above) prefer = dA;
            else if (over >= 0 && over == below) prefer = dB;
            else if (above >= 0 && below < 0)
            {
                Row ra = _rows[above];
                prefer = dA - 1 - Math.Max(0, y - (ra.Y + ra.H)) / Math.Max(1, ra.H / 2);
            }
            else prefer = dB;
            int byX = Math.Max(0, (p.X - Theme.S(4)) / Theme.S(16));
            int depth = Math.Max(min, Math.Min(max, Math.Min(prefer, byX)));
            int target; DropPlace place;
            if (above < 0) { target = below; place = DropPlace.Before; depth = dB; }
            else if (depth > dA) { target = above; place = DropPlace.Into; }
            else if (depth == dA) { target = above; place = DropPlace.After; }
            else
            {
                // after the group the row above the gap sits in, at this level: that group's row is the nearest row above with this depth
                target = above;
                for (int i = above - 1; i >= 0; i--) { if (_rows[i].Item < 0) continue; if (DepthOfRow(i) == depth) { target = i; break; } if (DepthOfRow(i) < depth) break; }
                if (DepthOfRow(target) != depth) return;
                place = DropPlace.After;
            }
            if (target < 0) return;
            // what is dragged cannot land inside itself (a level of its own block deeper than its own)
            if (fromRow >= 0 && target > fromRow && target <= blockEnd) return;
            if (fromRow >= 0 && target == fromRow && place == DropPlace.Into) return;
            _dropRow = target; _dropPlace = place; _dropDepth = depth;
            _dropLineY = above >= 0 ? _rows[above].Y + _rows[above].H : _rows[below].Y;
        }

        int _dropLineY = -1, _dropDepth;   // where the drop line is drawn (content y; -1 = none: the target row is outlined instead) and at which level

        int DepthOfRow(int row) { int item = _rows[row].Item; return item >= 0 && item < _items.Count ? Math.Max(0, _items[item].Depth) : 0; }
        int PrevItemRow(int row) { for (int i = row - 1; i >= 0; i--) if (_rows[i].Item >= 0) return i; return -1; }
        int NextItemRow(int row) { for (int i = row + 1; i < _rows.Count; i++) if (_rows[i].Item >= 0) return i; return -1; }

        /// <summary>UI shots: where a row dragged from one row to a point of the list would land - "before|after|into row N at level D", or "nowhere".</summary>
        internal string TestDropAt(int fromItem, Point p)
        {
            int keep = _pressItem;
            _pressItem = fromItem;
            try
            {
                UpdateDrop(p);
                if (_dropRow < 0) return "nowhere";
                return _dropPlace.ToString().ToLowerInvariant() + " row " + _rows[_dropRow].Item + " at level " + _dropDepth;
            }
            finally { _pressItem = keep; _dropRow = -1; _dropLineY = -1; }
        }

        /// <summary>UI shots: the rectangle of an item's row in client coordinates (empty when it has none).</summary>
        internal Rectangle TestRowRect(int item) { return RowBounds(item); }

        int FirstItemRow() { for (int i = 0; i < _rows.Count; i++) if (_rows[i].Item >= 0) return i; return -1; }

        void EndDrag(bool drop)
        {
            bool was = _dragging;
            int from = _pressItem, row = _dropRow; DropPlace place = _dropPlace;
            _dragging = false; _pressItem = -1; _dropRow = -1; _dropLineY = -1;
            StopEdgeScroll();
            Capture = false; Cursor = CursorShape.Default;
            Invalidate();
            if (!was || !drop || row < 0 || row >= _rows.Count) return;
            int target = _rows[row].Item;
            if (target < 0 || from < 0 || from >= _items.Count) return;
            if (target == from) return;
            EventHandler<ItemDropEventArgs> h = ItemDropped;
            if (h != null) h(this, new ItemDropEventArgs(from, target, place));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverRow != -1 || _hoverBar || _hoverEye != -1)
            {
                if (_hoverFades != null) _hoverFades.Set(_hoverRow, false, Motion.HoverIn, Motion.HoverOut);
                _hoverRow = -1; _hoverBar = false; _hoverEye = -1;
                ShowBar();
                Invalidate();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && _dragging) EndDrag(false);
            if (!Capture && _dragThumb) { _dragThumb = false; Invalidate(); }   // else the list went on scrolling with every mouse move after an Alt+Tab in the middle of a thumb drag
        }

        bool _clearOnEmptyClick;
        /// <summary>
        /// true: a click on the empty room under the last row clears the selection (SelectedChanged with none).
        /// Default false - most lists always have a row chosen. The layer list sets it (with
        /// no layer selected a new one is not put into the selected trigger but at the end of the list).
        /// </summary>
        public bool ClearOnEmptyClick { get { return _clearOnEmptyClick; } set { if (_clearOnEmptyClick == value) return; _clearOnEmptyClick = value; RefreshItems(); } }

        /// <summary>UI shots: a left click on the empty room under the last row, as the mouse makes it; false when the rows fill the list.</summary>
        internal bool TestClickEmpty()
        {
            if (HasBar) ScrollBy(MaxScroll);   // rows that fill the list: the room under them is at the end
            var p = new Point(Math.Max(2, Width / 3), Height - Math.Max(2, Theme.S(4)));
            if (RowAt(p) >= 0) return false;
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0));
            return true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (HasBar && e.X >= BarRect.X - Theme.S(4))
            {
                Rectangle th = ThumbRect;
                if (e.Y >= th.Y && e.Y < th.Bottom) { _dragThumb = true; _dragOffset = e.Y - th.Y; Capture = true; }
                else { ScrollBy(e.Y < th.Y ? -Height : Height); }
                return;
            }
            int r = RowAt(e.Location);
            if (r < 0)
            {
                // the empty room UNDER the rows: the layer list lets go of its selection there. Not the few
                // pixels above the first row: a click that just misses the first row must not cost the selection
                int lastBottom = _rows.Count > 0 ? _rows[_rows.Count - 1].Y + _rows[_rows.Count - 1].H : 0;
                if (_clearOnEmptyClick && _selected >= 0 && e.Y + _scroll >= lastBottom) Select(-1, true);
                return;
            }
            if (_rows[r].Item < 0) return;
            int item = _rows[r].Item;   // kept: a handler below may replace the items (and with them the rows)
            ListItem it = _items[item];
            if (it.Disabled) { if (e.Clicks < 2 && DisabledClicked != null) DisabledClicked(this, new ListItemEventArgs(it)); return; }   // grayed: nothing to choose, to preview or to drag
            if (EyeRect(r).Contains(e.Location))
            {
                if (ItemEyeClicked != null) ItemEyeClicked(this, new ListItemEventArgs(it));   // every press of the eye counts, the second of a fast pair too (a double-click means nothing on it)
                return;
            }
            Select(item, true);
            if (e.Clicks < 2 && ItemClicked != null) ItemClicked(this, EventArgs.Empty);   // WM_LBUTTONDBLCLK also arrives here (Clicks == 2): one click event per gesture
            if (_allowDrag && e.Clicks < 2 && item < _items.Count) { _pressItem = item; _pressPt = e.Location; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            // only the left button's release ends what the left button began: a row dragged with the
            // left button was dropped by a right (or middle) button's release, the left one still held - as the LED mapping
            // canvas and the color list had learnt already
            if (e.Button != MouseButtons.Left) return;
            if (_dragThumb) { _dragThumb = false; Capture = false; Invalidate(); }
            if (_dragging) { EndDrag(true); return; }
            _pressItem = -1;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            int r = RowAt(e.Location);
            if (r < 0 || _rows[r].Item < 0 || _items[_rows[r].Item].Disabled) return;
            if (_showEye && EyeRect(r).Contains(e.Location)) return;   // two fast presses of the eye are two presses of the eye, not "apply this row"
            if (ItemActivated != null) ItemActivated(this, EventArgs.Empty);
        }

        /// <summary>
        /// The wheel scrolls the rows - only when there is something to scroll: a list that shows
        /// all its rows passes the wheel on to the page it sits in. It marked every wheel message handled, which then went
        /// no further, and Settings › Developers stood still with the pointer over "Installed packages" (a list as tall as
        /// its rows).
        /// </summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (HasBar)
            {
                e.Handled = true;
                Wheel(e.Delta, Theme.S(_itemH) * 2);
            }
            base.OnMouseWheel(e);
        }

        // ---- keyboard ----
        /// <summary>The list's keys - without Alt: a key with Alt is the window's (Alt+F4, Alt+Space, the menu keys).</summary>
        protected override bool IsInputKey(Keys keyData)
        {
            if ((keyData & Keys.Alt) != 0) return base.IsInputKey(keyData);
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: case Keys.Enter:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        /// <summary>The item next to from in the direction dir (1 down, -1 up) that can be chosen (not Disabled), -1 past either end.</summary>
        int NextItem(int from, int dir)
        {
            for (int i = from + dir; i >= 0 && i < _items.Count; i += dir) if (!_items[i].Disabled) return i;
            return -1;
        }

        /// <summary>
        /// The item a page down (dir 1) or up (dir -1) from the selected one (from the top / the end when none is): the
        /// rows are walked by their real heights, headers included, as long as they fit the list's height; at least one
        /// item further. The page was the list's height in one-line rows - in the layer list, whose
        /// rows all have a second line, a press jumped over rows that were never shown.
        /// </summary>
        int PageFrom(int dir)
        {
            int start = -1;
            for (int r = 0; r < _rows.Count && _selected >= 0; r++) if (_rows[r].Item == _selected) { start = r; break; }
            if (start < 0) start = dir > 0 ? -1 : _rows.Count;
            int n = -1, used = 0;
            for (int r = start + dir; r >= 0 && r < _rows.Count; r += dir)
            {
                used += _rows[r].H;
                if (used > Height && n >= 0) break;
                int item = _rows[r].Item;
                if (item >= 0 && !_items[item].Disabled) n = item;
            }
            return n;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Alt) return;   // (a key with Alt is the window's: IsInputKey)
            int n;
            switch (e.KeyCode)
            {
                case Keys.Up: n = NextItem(_selected < 0 ? _items.Count : _selected, -1); if (n >= 0) Select(n, true); e.Handled = true; break;
                case Keys.Down: n = NextItem(_selected, 1); if (n >= 0) Select(n, true); e.Handled = true; break;
                case Keys.Home: n = NextItem(-1, 1); if (n >= 0) Select(n, true); e.Handled = true; break;
                case Keys.End: n = NextItem(_items.Count, -1); if (n >= 0) Select(n, true); e.Handled = true; break;
                case Keys.PageDown: n = PageFrom(1); if (n >= 0) Select(n, true); e.Handled = true; break;
                case Keys.PageUp: n = PageFrom(-1); if (n >= 0) Select(n, true); e.Handled = true; break;
                case Keys.Enter:
                    // once a press, on its first key-down - the keyboard's repeat
                    // is none (PressKeys). Every key-down activated the row: Enter held on the Settings page's profiles applied
                    // the profile a dozen times a second, and on a rule's row opened its dialog, whose OK the next repeat
                    // pressed, and the one after opened it again
                    if (_pressKeys.Down(Keys.Enter) && SelectedItem != null && ItemActivated != null) ItemActivated(this, EventArgs.Empty);
                    e.Handled = true; break;
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            _pressKeys.Up(e.KeyCode);   // the next Enter is a press
        }

        /// <summary>An Enter that is down as the focus comes back - the one that closed the dialog a row opened - is no press until it has come up (PressKeys.Got).</summary>
        protected override void OnGotFocus(EventArgs e)
        {
            _pressKeys.Got();
            base.OnGotFocus(e);
        }

        /// <summary>A key held while the focus goes (into the dialog a row opened) comes up somewhere else.</summary>
        protected override void OnLostFocus(EventArgs e)
        {
            _pressKeys.Lost();
            base.OnLostFocus(e);
        }

        /// <summary>Enter as a button reads it: ItemActivated once a press (PressKeys).</summary>
        readonly PressKeys _pressKeys = new PressKeys();

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (_wrapTitles && Width != _rowsWidth) Rebuild(); ClampScroll(); }

        // ---- paint ----
        protected override void OnPaint(PaintEventArgs e)
        {
            CheckScale();
            Graphics g = e.Graphics;
            if (_items.Count == 0 && _emptyText.Length > 0)
            {
                // an empty list says so (EmptyText) - with no frame around it
                UiUtil.DrawPlaceholder(g, _emptyText, Theme.Body, ClientRectangle, Theme.TextDim);   // wrapped and centred, as MemoryGrid and MappingCanvas say theirs
                return;
            }
            bool bar = HasBar;
            int right = Width - (bar ? Theme.S(12) : Theme.S(4));
            int left = Theme.S(4);
            int textX = Theme.S(12);
            float rad = Theme.SF(5);
            Font body = Theme.Body, small = Theme.Small, hdr = Theme.Bold(11);

            using (var selBrush = new SolidBrush(Theme.Panel3))
            using (var hovBrush = new SolidBrush(Theme.Mix(BackColor, Theme.Panel3, 0.55)))
            using (var accBrush = new SolidBrush(Theme.Accent))
            using (var linePen = new Pen(Theme.Border, Theme.SF(1)))
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    Row r = _rows[i];
                    int y = r.Y - _scroll;
                    if (y + r.H < 0) continue;
                    if (y > Height) break;
                    if (r.Item < 0)
                    {
                        var hr = new Rectangle(textX, y, right - textX, r.H);
                        string caption = L.Upper(r.Header);
                        UiUtil.DrawText(g, caption, hdr, hr, Theme.TextMuted, UiUtil.TfLeft);
                        int lx = textX + UiUtil.Measure(caption, hdr).Width + Theme.S(8);
                        if (lx < right - Theme.S(8)) g.DrawLine(linePen, lx, y + r.H / 2, right - Theme.S(4), y + r.H / 2);
                        continue;
                    }
                    ListItem it = _items[r.Item];
                    bool sel = r.Item == _selected, hov = i == _hoverRow && !_dragging && !it.Disabled;
                    int indent = IndentOf(it);
                    var rr = new RectangleF(left + indent, y + 1, right - left - indent, r.H - 2);
                    // sv = how much of the selected look this row shows, hv = of the look under the pointer: the
                    // selection fades out of the row it leaves while it fades into the new one, and the accent bar
                    // grows out of the row's middle
                    double sv = _selFades != null ? _selFades.Level(r.Item, sel) : (sel ? 1.0 : 0.0);
                    double hv = _dragging ? 0.0 : (_hoverFades != null ? _hoverFades.Level(i, hov) : (hov ? 1.0 : 0.0));
                    if (sv > 0.004 || hv > 0.004)
                    {
                        selBrush.Color = Theme.Mix(Theme.Mix(BackColor, hovBrush.Color, hv), Theme.Panel3, sv);
                        using (var p = Theme.RoundRect(rr, rad)) g.FillPath(selBrush, p);
                        if (sv > 0.004)
                        {
                            float full = r.H - Theme.S(12), bh = full * (float)sv;
                            accBrush.Color = Theme.WithAlpha(Theme.Accent, (int)Math.Round(255 * Math.Min(1.0, sv * 1.5)));
                            g.FillRectangle(accBrush, left + indent, y + Theme.S(6) + (full - bh) / 2f, Theme.S(3), bh);
                        }
                    }
                    if (_dragging && i == _dropRow && _dropPlace == DropPlace.Into && _dropLineY < 0)
                        Theme.DrawRoundRect(g, rr, rad, Theme.Accent, Theme.SF(1.5));   // dropping ONTO this group: into it, on top of what it holds
                    // a nested row: a thin guide line at the left edge of its parent's indent
                    if (indent > 0) g.DrawLine(linePen, left + indent - Theme.S(8), y + Theme.S(4), left + indent - Theme.S(8), y + r.H - Theme.S(4));
                    bool gray = it.Muted || it.Disabled;
                    Color tc = gray ? Theme.TextMuted : Theme.Text;
                    int tx = textX + indent;
                    int textRight = right - Theme.S(6) - RightRoom(it);
                    int nameW;
                    Rectangle badges = BadgeRect(i, out nameW);   // where the badges stand and what that leaves for the text
                    List<string> title = TitleLines(it);   // a title on several lines (WrapTitles), else null
                    int titleH = body.Height * (title != null ? title.Count : 1);
                    if (string.IsNullOrEmpty(it.Subtitle) && title == null)
                    {
                        UiUtil.DrawText(g, it.Text, body, new Rectangle(tx, y, nameW, r.H), tc, UiUtil.TfLeft);
                    }
                    else
                    {
                        int h2 = string.IsNullOrEmpty(it.Subtitle) ? 0 : small.Height + Theme.S(1);
                        int top = y + (r.H - titleH - h2) / 2;
                        if (title == null) UiUtil.DrawText(g, it.Text, body, new Rectangle(tx, top, nameW, body.Height), tc, UiUtil.TfLeft);
                        else
                        {
                            UiUtil.DrawText(g, title[0], body, new Rectangle(tx, top, nameW, body.Height), tc, UiUtil.TfLeft);
                            for (int k = 1; k < title.Count; k++)
                                UiUtil.DrawText(g, title[k], body, new Rectangle(tx, top + k * body.Height, TitleWidth(it), body.Height), tc, UiUtil.TfLeft);
                        }
                        if (h2 > 0) UiUtil.DrawText(g, it.Subtitle, small, new Rectangle(tx, top + titleH + Theme.S(1), textRight - tx, small.Height), !gray ? Theme.TextDim : Theme.TextMuted, UiUtil.TfLeft);
                    }
                    if (it.Colors != null)
                    {
                        float sx = textRight + Theme.SF(12), sw = Theme.SF(96) / it.Colors.Length, sh = Theme.SF(14), sy = y + (r.H - sh) / 2f;
                        using (var b = new SolidBrush(Color.Black))
                        {
                            GraphicsState s = g.Straight(new RectangleF(sx, sy, Theme.SF(96), sh));   // as they run over the lights
                            for (int k = 0; k < it.Colors.Length; k++) { b.Color = it.Colors[k]; g.FillRectangle(b, sx + k * sw, sy, sw, sh); }
                            g.Restore(s);
                        }
                        g.DrawRectangle(linePen, sx, sy, Theme.SF(96), sh);
                    }
                    if (!badges.IsEmpty) DrawBadges(g, it.Badges, badges.X, badges.Y + badges.Height / 2);
                    if (_showEye && !it.NoEye && !it.Disabled)
                    {
                        // the eye: muted at rest, plain when the row is hovered / selected, accent when the eye itself is hovered
                        Rectangle er = EyeRect(i);
                        bool eyeHov = i == _hoverEye;
                        if (eyeHov) Theme.FillRoundRect(g, new RectangleF(er.X, er.Y, er.Width, er.Height), Theme.SF(5), Theme.Panel3);
                        float box = er.Width * 0.72f;
                        var gb = new RectangleF(er.X + (er.Width - box) / 2f, er.Y + (er.Height - box) / 2f, box, box);
                        Glyphs.Draw(g, RowGlyph, gb, eyeHov ? (RowGlyph == ButtonGlyph.Trash ? Theme.Danger : Theme.Accent) : (sel || hov ? Theme.TextDim : Theme.TextMuted), Theme.SF(1.5));
                    }
                }
            }

            // the drop line of a row drag: in the gap the row will land in, at the indent of the LEVEL it will land on
            if (_dragging && _dropRow >= 0 && _dropRow < _rows.Count && _dropLineY >= 0)
            {
                int ly = _dropLineY - _scroll;
                int lx = left + Theme.S(16) * Math.Max(0, _dropDepth);
                using (var pen = new Pen(Theme.Accent, Theme.SF(2))) g.DrawLine(pen, lx, ly, right, ly);
                using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, lx - Theme.SF(3), ly - Theme.SF(3), Theme.SF(6), Theme.SF(6));
            }

            if (bar)
            {
                Rectangle br = BarRect, th = ThumbRect;
                Theme.FillRoundRect(g, br, br.Width / 2f, Theme.WithAlpha(Theme.Panel3, 120));
                Theme.FillRoundRect(g, th, th.Width / 2f, Theme.Mix(Theme.BorderLight, Theme.TextMuted, _barFade != null ? _barFade.Value : 0.0));
            }
        }
    }
}
