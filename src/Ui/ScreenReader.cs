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
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Platform;

namespace RgbManagerForMsiLaptops.Ui
{
    // What the controls say of themselves (AccessibleObject) in the form Avalonia hands to the system's screen readers: UI
    // Automation on Windows (Narrator, NVDA), AT-SPI on Linux (Orca). The system sees one window without windows in it; these
    // "peers" are the controls it would find otherwise. They are made when a reader asks for them, and not before.

    /// <summary>The window: the controls in it stand right under it, and it knows which of them the keyboard is on.</summary>
    sealed class WindowPeer : WindowAutomationPeer, IRootProvider
    {
        readonly AvaloniaHost _host;
        readonly Form _form;
        readonly ConditionalWeakTable<ControlAccessible, PartPeer> _peers = new ConditionalWeakTable<ControlAccessible, PartPeer>();

        public WindowPeer(AvaloniaHost host, Form form) : base(host.Window)
        {
            _host = host; _form = form;
            form.AccessibleEvent += OnChange;
            base.FocusChanged += (s, e) => OnChange(form, AccessibleEvents.Focus, -1);   // the window came to the front, or left it
        }

        internal double Scale { get { return _host.Scale; } }
        internal System.Drawing.Rectangle Across(System.Drawing.Rectangle r) { return r.IsEmpty ? r : _form.Across(r); }
        internal Avalonia.Controls.Control Surface { get { return (Avalonia.Controls.Control)_host.Window.Content; } }
        internal PartPeer Of(ControlAccessible a) { return _peers.GetValue(a, k => new PartPeer(this, k)); }
        internal List<AutomationPeer> PartsOf(ControlAccessible a) { var all = new List<AutomationPeer>(); foreach (ControlAccessible p in a.Parts()) all.Add(Of(p)); return all; }

        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() { return PartsOf((ControlAccessible)_form.AccessibilityObject); }

        event EventHandler _focusChanged;
        event EventHandler IRootProvider.FocusChanged { add { _focusChanged += value; } remove { _focusChanged -= value; } }
        ITopLevelImpl IRootProvider.PlatformImpl { get { return PlatformImpl; } }
        AutomationPeer IRootProvider.GetFocus()
        {
            if (!_form.IsActive) return null;
            ControlAccessible a = ControlAccessible.Around(_form.FocusedControl);
            if (a == null) return this;
            int child = a.FocusedChild;
            return child >= 0 ? Of(a).Item(child) : Of(a);
        }
        AutomationPeer IRootProvider.GetPeerFromPoint(Avalonia.Point p)
        {
            var at = new System.Drawing.Point((int)(p.X * Scale), (int)(p.Y * Scale));
            at = _form.Across(at);
            ControlAccessible a = ControlAccessible.Around(_form.At(at));
            if (a == null) return this;
            for (int i = a.GetChildCount() - 1; i >= 0; i--) if (a.GetChild(i).Bounds.Contains(at)) return Of(a).Item(i);
            return Of(a);
        }

        void OnChange(Control c, AccessibleEvents what, int child)
        {
            if (what == AccessibleEvents.Parts) { RaiseChildrenChangedEvent(); return; }
            if (what == AccessibleEvents.Focus) { if (_focusChanged != null) _focusChanged(this, EventArgs.Empty); return; }
            ControlAccessible a = ControlAccessible.Around(c);
            if (a == null) return;
            (child >= 0 ? Of(a).Item(child) : Of(a)).Say(what);
        }
    }

    /// <summary>One control of the window, or one of the parts a control draws (a list's row, a key).</summary>
    sealed class PartPeer : ControlAutomationPeer, IInvokeProvider, IToggleProvider, IValueProvider, ISelectionProvider, ISelectionItemProvider
    {
        readonly WindowPeer _window;
        readonly WeakReference<ControlAccessible> _about;   // (Avalonia holds the peers for as long as the window lives; the controls come and go)
        static readonly ControlAccessible Nobody = new ControlAccessible(new Control { Visible = false, Enabled = false });
        readonly PartPeer _list;      // an item's: what draws it
        readonly int _item = -1;
        Dictionary<int, PartPeer> _items;

        /// <summary>Its Avalonia control is the one that shows the whole window: from that one the system learns where on the screen the place in the window is.</summary>
        public PartPeer(WindowPeer window, ControlAccessible control) : base(window.Surface) { _window = window; _about = new WeakReference<ControlAccessible>(control); }
        PartPeer(PartPeer list, int item) : this(list._window, list._control) { _list = list; _item = item; }
        ControlAccessible _control { get { ControlAccessible a; return _about.TryGetTarget(out a) && !a.Owner.IsDisposed ? a : Nobody; } }

        internal PartPeer Item(int i)
        {
            PartPeer p;
            if (_items == null) _items = new Dictionary<int, PartPeer>();
            if (!_items.TryGetValue(i, out p)) _items[i] = p = new PartPeer(this, i);
            return p;
        }
        static readonly AccessibleObject Gone = new AccessibleObject();
        AccessibleObject About { get { return _list == null ? _control : _control.GetChild(_item) ?? Gone; } }
        bool Is(AccessibleStates s) { return (About.State & s) != 0; }

        protected override AutomationPeer GetParentCore()
        {
            if (_list != null) return _list;
            ControlAccessible around = ControlAccessible.Around(_control.Owner.Parent);
            return around != null ? _window.Of(around) : _window;
        }
        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore()
        {
            if (_list != null) return Array.Empty<AutomationPeer>();
            int n = _control.GetChildCount();
            if (n == 0) return _window.PartsOf(_control);
            var all = new AutomationPeer[n];
            for (int i = 0; i < n; i++) all[i] = Item(i);
            return all;
        }

        protected override string GetNameCore() { return About.Name; }
        protected override string GetHelpTextCore() { return About.Description; }
        protected override string GetAcceleratorKeyCore() { return null; }
        protected override string GetAccessKeyCore() { return null; }
        protected override string GetAutomationIdCore() { return null; }
        protected override string GetClassNameCore() { return _list != null ? "Item" : _control.Owner.GetType().Name; }
        protected override AutomationPeer GetLabeledByCore() { return null; }
        protected override bool IsContentElementCore() { return true; }
        protected override bool IsControlElementCore() { return true; }
        protected override void BringIntoViewCore() { }
        protected override bool ShowContextMenuCore() { return false; }
        protected override bool IsEnabledCore() { return !Is(AccessibleStates.Unavailable); }
        protected override bool IsOffscreenCore() { return Is(AccessibleStates.Invisible) || About.Bounds.IsEmpty; }
        protected override bool IsKeyboardFocusableCore() { return Is(AccessibleStates.Focusable); }
        protected override bool HasKeyboardFocusCore() { return Is(AccessibleStates.Focused); }
        protected override void SetFocusCore() { if (_list != null) About.Select(AccessibleSelection.TakeFocus); else _control.Owner.Focus(); }
        protected override Rect GetBoundingRectangleCore()
        {
            System.Drawing.Rectangle r = _window.Across(About.Bounds); double s = _window.Scale;
            return new Rect(r.X / s, r.Y / s, r.Width / s, r.Height / s);
        }
        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            switch (About.Role)
            {
                case AccessibleRole.StaticText: return AutomationControlType.Text;
                case AccessibleRole.PushButton: return AutomationControlType.Button;
                case AccessibleRole.CheckButton: return AutomationControlType.CheckBox;
                case AccessibleRole.Slider: return AutomationControlType.Slider;
                case AccessibleRole.ComboBox: return AutomationControlType.ComboBox;
                case AccessibleRole.List: return AutomationControlType.List;
                case AccessibleRole.ListItem: return AutomationControlType.ListItem;
                case AccessibleRole.Table: return AutomationControlType.Table;
                case AccessibleRole.Graphic: return AutomationControlType.Image;
                case AccessibleRole.SpinButton: return AutomationControlType.Spinner;
                case AccessibleRole.Text: return AutomationControlType.Edit;
                default: return AutomationControlType.Pane;
            }
        }

        // ---- what can be done with it: only what it says of itself

        protected override object GetProviderCore(Type t)
        {
            AccessibleObject a = About;
            bool on = t == typeof(IToggleProvider) ? a.Role == AccessibleRole.CheckButton
                    : t == typeof(IInvokeProvider) ? a.DefaultAction != null && a.Role != AccessibleRole.CheckButton
                    : t == typeof(IValueProvider) ? a.Value != null || a.Role == AccessibleRole.Text
                    : t == typeof(ISelectionProvider) ? a.Role == AccessibleRole.List
                    : t == typeof(ISelectionItemProvider) && a.Role == AccessibleRole.ListItem;
            return on ? this : null;
        }
        public void Invoke() { if (IsEnabled()) About.DoDefaultAction(); }
        public void Toggle() { Invoke(); }
        public ToggleState ToggleState { get { return Is(AccessibleStates.Checked) ? ToggleState.On : ToggleState.Off; } }
        TextBox Box { get { return _list == null ? _control.Owner as TextBox : null; } }
        public bool IsReadOnly { get { return Box == null || Box.ReadOnly || !IsEnabled(); } }
        public string Value { get { return About.Value ?? ""; } }
        public void SetValue(string value) { if (!IsReadOnly) Box.Text = value; }
        public bool CanSelectMultiple { get { return true; } }
        public bool IsSelectionRequired { get { return false; } }
        public IReadOnlyList<AutomationPeer> GetSelection()
        {
            var all = new List<AutomationPeer>();
            for (int i = 0; i < _control.GetChildCount(); i++) { AccessibleObject part = _control.GetChild(i); if (part != null && (part.State & AccessibleStates.Selected) != 0) all.Add(Item(i)); }
            return all;
        }
        public bool IsSelected { get { return Is(AccessibleStates.Selected); } }
        public ISelectionProvider SelectionContainer { get { return _list; } }
        public void Select() { About.Select(AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection); }
        public void AddToSelection() { About.Select(AccessibleSelection.AddSelection); }
        public void RemoveFromSelection() { About.Select(AccessibleSelection.RemoveSelection); }

        /// <summary>Tells the reader that the value or the state is another one. (What it was is not kept: a reader asks for what it is.)</summary>
        internal void Say(AccessibleEvents what)
        {
            if (what == AccessibleEvents.ValueChange) RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, null, Value);
            else if (About.Role == AccessibleRole.CheckButton) RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, null, ToggleState);
            else if (_list != null) RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, null, IsSelected);
        }
    }
}
