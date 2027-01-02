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

using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The app's icon: on Settings › About its colors drift (LiveIcon), one drift after the other for as long as it is seen
    /// (Endless); in the setup window it stands still.
    /// </summary>
    sealed class AppIcon : Control
    {
        readonly Bitmap _image = UiUtil.LoadEmbeddedImage("RgbManagerForMsiLaptops.App.app.ico");
        readonly int[] _atRest, _now;
        readonly Endless _motion;
        double _phase;

        public AppIcon(bool moves)
        {
            _atRest = _image.GetPixels(); _now = new int[_atRest.Length];
            if (moves) _motion = new Endless(this, seconds => Show(seconds % LiveIcon.Drift / LiveIcon.Drift));
        }

        void Show(double phase)
        {
            if (phase == _phase) return;
            _phase = phase;
            _image.SetPixels(LiveIcon.At(_atRest, phase, _now));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            e.Graphics.DrawImage(_image, ClientRectangle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { if (_motion != null) _motion.Dispose(); _image.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
