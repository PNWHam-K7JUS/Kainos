/*  consoleKainosFreeMeters.cs

This file is part of Kainos, a program that implements a Software Defined Radio.

Copyright (C) 2026 Justin Cron, K7JUS

This program is free software; you can redistribute it and/or modify it under the terms of the GNU General Public
License as published by the Free Software Foundation; either version 2 of the License, or (at your option) any later
version.

This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied
warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU General Public License for more details.

You should have received a copy of the GNU General Public License along with this program; if not, write to the Free
Software Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.
*/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Thetis
{
    // GitHub #97 (NR4A), #100 (F6HQY): a meter container of the user's (METER 2 ...) taken out of the right-hand column
    // and left on the console wherever it's dragged (by its title bar, as in Classic), over the panadapter. Right-click
    // its tab: "Place it on the screen"; right-click the container: "Back into the Kainos column". Its place is Thetis's
    // own docked place, so Classic and the saved settings keep it too. Floating containers (their own windows) were
    // already left alone.
    public partial class Console
    {
        private readonly HashSet<string> _kainosFreeIds = new HashSet<string>();
        private ContextMenuStrip _kainosFreeMenu;
        private ucMeter _kainosFreeMenuFor;

        // the ids of the containers out of the column, comma separated (saved in Setup's hidden txtKainosFreeMeters)
        public string KainosFreeMeters
        {
            get { return string.Join(",", _kainosFreeIds); }
            set
            {
                _kainosFreeIds.Clear();
                foreach (string id in (value ?? "").Split(',')) if (id.Trim().Length > 0) _kainosFreeIds.Add(id.Trim());
                if (_kainosLayout) positionKainosColumn();
            }
        }

        private bool kainosIsFree(ucMeter m)
        {
            return m != null && !m.IsDisposed && m.ID != null && _kainosFreeIds.Contains(m.ID) && m != _kainosMeter && m.ID != KainosMeterId;
        }

        private void kainosSetFree(ucMeter m, bool free)
        {
            if (m == null || m.IsDisposed || m.ID == null) return;
            if (free)
            {
                if (!_kainosFreeIds.Add(m.ID)) return;
                // left where it is now (in the column), as its docked place: drag it from there
                Point at = m.Location;
                if (at.X < 0 || at.Y < 0 || at.X > ClientSize.Width - KainosUI.S(40) || at.Y > ClientSize.Height - KainosUI.S(40))
                    at = new Point(panelDisplay.Left + KainosUI.S(40), panelDisplay.Top + KainosUI.S(40));
                kainosClip(m, Rectangle.Empty);
                _kainosPlacedMeters.Remove(m);
                _kainosHiddenMeters.Remove(m);
                m.DockedLocation = at;
                m.DockedSize = m.Size;
                m.Delta = new Point(HDelta, VDelta);       // as Thetis does when a docked container is dragged
                m.RestoreLocation();
                if (m.MeterEnabled && !m.HiddenByMacro) m.Visible = true;
            }
            else
            {
                if (!_kainosFreeIds.Remove(m.ID)) return;
                if (m.Floating) MeterManager.KainosDock(m.ID);     // popped out into its own window: onto the console first
                if (_kainosFreeMenu != null) kainosFreeMenuSet(m, null, _kainosFreeMenu);
            }
            KainosRaiseSettingsChanged();
            positionKainosColumn();
            if (!free && _kainosColumn != null)
            {
                _kainosColumn.SetOn(kainosContainerKey(m), true);       // its tab back, open
                positionKainosColumn();
            }
        }

        // ---- the METERS tab's own meter (the big one) ----
        // Out of the column it has a title bar to drag it by (in the column it has none), no METERS tab, and its own
        // right-click menu (meter type, the FTDX-5000 skin) with "Back into the Kainos column". "meters" in the list.
        private const string KainosFreeMainKey = "meters";
        private bool kainosMeterFree { get { return _kainosFreeIds.Contains(KainosFreeMainKey); } }

        internal void kainosSetMeterFree(bool free)
        {
            if (free == kainosMeterFree) return;
            if (free)
            {
                _kainosFreeIds.Add(KainosFreeMainKey);
                ucMeter m = _kainosMeter;
                if (m != null && !m.IsDisposed && !m.Floating)
                {
                    if (m.Parent != this) Controls.Add(m);      // out of the compact view's edge window
                    Point at = m.Location;
                    if (at.X < 0 || at.Y < 0 || at.X > ClientSize.Width - KainosUI.S(40) || at.Y > ClientSize.Height - KainosUI.S(40))
                        at = new Point(panelDisplay.Left + KainosUI.S(40), panelDisplay.Top + KainosUI.S(40));
                    kainosClip(m, Rectangle.Empty);
                    m.DockedLocation = at;
                    m.DockedSize = m.Size;
                    m.Delta = new Point(HDelta, VDelta);
                    m.RestoreLocation();
                }
            }
            else
            {
                _kainosFreeIds.Remove(KainosFreeMainKey);
                // popped out into its own window (its title bar's float button): onto the console first
                if (_kainosMeter != null && _kainosMeter.Floating) MeterManager.KainosDock(KainosMeterId);
            }
            kainosMeterFreeSync();
            KainosRaiseSettingsChanged();
            positionKainosColumn();
            if (!free && _kainosColumn != null) { _kainosColumn.SetOn("meters", true); positionKainosColumn(); }
        }

        // the METERS tab there or not, and the meter's title bar, as kainosMeterFree says; true if anything changed
        private bool kainosMeterFreeSync()
        {
            if (_kainosColumn == null) return false;
            bool free = kainosMeterFree, changed = false;
            if (free && _kainosColumn.HasSection("meters")) { _kainosColumn.RemoveSection("meters"); changed = true; }
            else if (!free && !_kainosColumn.HasSection("meters"))
            {
                _kainosColumn.AddSection("meters", "METERS", kainosMetersMeasure, kainosMetersArrange);
                _kainosColumn.ToTopIfUnplaced("meters");        // the order saved while it was out has no place for it
                changed = true;
            }
            ucMeter m = _kainosMeter;
            if (m != null && !m.IsDisposed && !string.IsNullOrEmpty(KainosMeterId))
            {
                if (m.NoControls == free) { MeterManager.NoTitle(KainosMeterId, !free); changed = true; }
                if (_kainosMeterMenu != null) kainosFreeMenuSet(m, _kainosMeterMenu, null);       // its title bar too
                // popped out into its own window with the title bar's float button: Thetis's window has it now (taking it
                // back onto the console left that window empty and black); its dock button brings it back on the screen
                if (free && !m.Floating)
                {
                    kainosMeterEnable(true);
                    if (m.Parent != this) Controls.Add(m);
                    kainosClip(m, Rectangle.Empty);
                    if (m.Left < -10000) m.RestoreLocation();
                    if (m.MeterEnabled && !m.HiddenByMacro && !m.Visible) m.Visible = true;
                    if (m.Visible) m.BringToFront();
                }
            }
            return changed;
        }

        // after each layout: the free containers on top of the panadapter, unclipped, with their right-click menu
        private void kainosFreeMetersFront()
        {
            if (_kainosColumn != null && _kainosColumn.TabMenuExtra == null) _kainosColumn.TabMenuExtra = kainosContainerTabMenu;
            if (kainosMeterFreeSync()) BeginInvoke(new Action(positionKainosColumn));
            Dictionary<string, ucMeter> all = MeterManager.MeterContainers;
            if (all == null || _kainosFreeIds.Count == 0) return;
            foreach (string id in _kainosFreeIds)
            {
                ucMeter m;
                if (!all.TryGetValue(id, out m) || !kainosIsFree(m) || m.Floating || m.Parent != this) continue;
                kainosClip(m, Rectangle.Empty);
                if (m.Left < -10000) m.RestoreLocation();       // parked off screen by the column before it was freed
                kainosFreeMenuOn(m);
                if (m.Visible) m.BringToFront();
            }
        }

        private void kainosFreeMenuOn(ucMeter m)
        {
            if (_kainosFreeMenu == null)
            {
                _kainosFreeMenu = new ContextMenuStrip { Renderer = new KainosToolStripRenderer(), BackColor = KainosUI.Raised, ForeColor = KainosUI.Text, ShowImageMargin = false };
                _kainosFreeMenu.Opening += (s, e) =>
                {
                    Control src = _kainosFreeMenu.SourceControl;
                    while (src != null && !(src is ucMeter)) src = src.Parent;
                    _kainosFreeMenuFor = src as ucMeter;
                    if (!_kainosLayout || !kainosIsFree(_kainosFreeMenuFor)) { e.Cancel = true; return; }
                    _kainosFreeMenu.Items.Clear();
                    ucMeter m2 = _kainosFreeMenuFor;
                    _kainosFreeMenu.Items.Add(new ToolStripMenuItem("Back into the Kainos column", null, (o, a) => kainosSetFree(m2, false)) { ForeColor = KainosUI.Text });
                    _kainosFreeMenu.Items.Add(new ToolStripMenuItem("Meter settings...", null,
                        (o, a) => { if (!IsSetupFormNull) SetupForm.ShowMultiMeterSetupTab(m2.ID); }) { ForeColor = KainosUI.Text });
                };
            }
            // on the container and each part of it (its title bar too: a short container is mostly title bar while the
            // pointer is over it), where Thetis has no menu of its own
            kainosFreeMenuSet(m, _kainosFreeMenu, null);
        }

        private static void kainosFreeMenuSet(Control c, ContextMenuStrip menu, ContextMenuStrip from)
        {
            if (c.ContextMenuStrip == from) c.ContextMenuStrip = menu;
            foreach (Control k in c.Controls) kainosFreeMenuSet(k, menu, from);
        }

        // the column's tab menu, for a container's tab
        private void kainosContainerTabMenu(string key, ContextMenuStrip menu)
        {
            if (key == "meters" && _kainosMeter != null)
            {
                menu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem big = new ToolStripMenuItem("Place it on the screen (out of the column)") { ForeColor = KainosUI.Text };
                big.ToolTipText = "Leaves the meter on the console over the panadapter: drag it by its title bar (point at its\r\n" +
                    "top edge) and size it by its bottom-right corner. Right-click it to put it back in the column.";
                big.Click += (o, a) => kainosSetMeterFree(true);
                menu.Items.Add(big);
                return;
            }
            if (key == null || !key.StartsWith(KainosColumn.ContainerKeyPrefix)) return;
            string id = key.Substring(KainosColumn.ContainerKeyPrefix.Length);
            Dictionary<string, ucMeter> all = MeterManager.MeterContainers;
            ucMeter m;
            if (all == null || !all.TryGetValue(id, out m)) return;
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem item = new ToolStripMenuItem("Place it on the screen (out of the column)") { ForeColor = KainosUI.Text };
            item.ToolTipText = "Leaves this meter container on the console over the panadapter: drag it by its title bar\r\n" +
                "(point at its top edge). Right-click it to put it back in the column.";
            item.Click += (o, a) => kainosSetFree(m, true);
            menu.Items.Add(item);
        }
    }
}
