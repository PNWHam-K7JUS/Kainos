/*  consoleKainosColumn.cs

This file is part of Kainos, a program that implements a Software-Defined Radio.
Kainos is based on Thetis : https://github.com/ramdor/Thetis

Copyright (C) 2026 Justin Cron K7JUS

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Thetis
{
    // Kainos layout, stage 3: the right-hand column. A bar of toggle tabs at the top; each tab that is on shows
    // its panel in the column below (AetherSDR's applets): METERS, BAND, RX, TX.
    //
    // Three ways Thetis's controls come into the column, none of which changes Thetis's own code:
    //  - Kainos-drawn stand-ins bound to Thetis buttons, like the dock: band, mode and filter (drop-downs,
    //    KainosDropDown), the filter shift reset (KainosButtonGrid).
    //  - Thetis controls moved into the column as they are (filter width / shift / low / high; the AF, AGC,
    //    preamp, squelch, drive and tune controls) and moved back in Classic. Thetis decides whether each is
    //    shown (RX2 AF only with RX2 on, preamp or step attenuator...); the column only places them.
    //  - Thetis controls that Thetis places itself stay console controls and are pinned over the column: the
    //    meter container, the mode panel (phone / CW / digital / FM, whichever Thetis shows) and the VFO sync
    //    box (VFO SYNC: Thetis's box between its VFO A and B boxes, which are collapsed; the VFO tab replaces them).
    // Thetis's own panels that the column replaces are collapsed to zero size (not hidden). While Thetis's
    // display is collapsed (its Collapse menu), the dock and column step aside and Thetis lays out as usual.
    public partial class Console
    {
        private KainosColumn _kainosColumn;
        private KainosDropDown _kainosBandDrop, _kainosModeDrop, _kainosFilterDrop;
        private KainosButtonGrid _kainosShiftReset;
        private readonly Dictionary<Control, Size> _kainosCollapsed = new Dictionary<Control, Size>();
        private readonly Dictionary<Control, Func<Size, Size>> _kainosCollapseTo = new Dictionary<Control, Func<Size, Size>>();
        private readonly Dictionary<Control, KeyValuePair<Control, Point>> _kainosMovedIn = new Dictionary<Control, KeyValuePair<Control, Point>>();
        // what the column changes besides the place (GitHub #93): each moved control's size, and its labels' AutoSize
        // and alignment. Only the place used to be put back, so in Classic the labels (now column-wide) lay over their
        // sliders and the AGC box, and the sliders seemed to be gone.
        private readonly Dictionary<Control, Size> _kainosMovedSize = new Dictionary<Control, Size>();
        private readonly Dictionary<Label, KeyValuePair<bool, ContentAlignment>> _kainosMovedLabel = new Dictionary<Label, KeyValuePair<bool, ContentAlignment>>();
        private bool _kainosShown;
        private bool _kainosPlacing;
        private bool _kainosPartsOn;            // the dock and column are in place (off while Thetis's display is collapsed)

        // Setup > Appearance > Kainos keeps these (hidden boxes) so they are saved with the other options
        public string KainosColumnTabs = "meters,band,rx,tx";
        public string KainosMeterId = "";
        public event EventHandler KainosSettingsChanged;

        private Control[] kainosCollapseTargets
        {
            get
            {
                // the panels under the panadapter: DSP (the flags' DSP tab), VFO (split / copy / swap / zero beat / IF in
                // the dock, RIT / XIT on the flags, VAC in the dock), display and multi-RX (the panadapter's bar). And
                // RX2's strip, shown with RX2 on: its mode, filter and DSP are on flag B's tabs, its S meter on the flag,
                // and its pan, squelch, AGC and AGC gain in flag B's AUDIO and DSP drawers
                return new Control[] { panelBandHF, panelBandGEN, panelBandVHF, panelMode, panelFilter, grpMultimeter, grpMultimeterMenus, panelSoundControls,
                                       grpVFOA, grpVFOB, panelDSP, panelVFO, panelDisplay2, panelMultiRX,
                                       panelRX2RF, panelRX2DSP, panelRX2Filter, panelRX2Mode, panelRX2Display, panelRX2Mixer, panelRX2Power, grpRX2Meter,
                                       chkRX2Squelch, ptbRX2Squelch, picRX2Squelch };
            }
        }

        // the filter controls Thetis never moves (it only looks for the radio buttons inside panelFilter)
        private Control[] kainosFilterExtras
        {
            get { return new Control[] { lblFilterWidth, ptbFilterWidth, lblFilterShift, ptbFilterShift, lblFilterLow, udFilterLow, lblFilterHigh, udFilterHigh }; }
        }

        // RX: label / control rows (a control Thetis has hidden is left out)
        private Control[][] kainosRxRows
        {
            get
            {
                return new[]
                {
                    new Control[] { lblAF, ptbAF }, new Control[] { lblRX1AF, ptbRX1AF }, new Control[] { lblRX2AF, ptbRX2AF },
                    new Control[] { lblRF, ptbRF },
                    // udTXStepAttData: Thetis shows it over the S-ATT box while transmitting (ATT on TX). In the
                    // row it moves and sizes with that box; left out, it stayed where the column was when the
                    // transmission started and floated over other rows after a scroll (GitHub #105)
                    new Control[] { lblAGC, comboAGC, lblPreamp, comboPreamp, udRX1StepAttData, udTXStepAttData },
                    new Control[] { chkSquelch, ptbSquelch, picSquelch },
                };
            }
        }

        private Control[][] kainosTxRows
        {
            get { return new[] { new Control[] { lblPWR, ptbPWR }, new Control[] { lblTune, ptbTune } }; }
        }

        private Control[] kainosModePanels
        {
            get { return new Control[] { panelModeSpecificPhone, panelModeSpecificCW, panelModeSpecificDigital, panelModeSpecificFM }; }
        }

        private void kainosColumnOn()
        {
            if (_kainosColumn == null)
            {
                _kainosColumn = new KainosColumn(this);
                Controls.Add(_kainosColumn);

                KainosUI.RightClick = KainosFilterRightClick;      // right-clicking a filter button: edit it (GitHub #79)
                _kainosBandDrop = new KainosDropDown("BAND", KainosUI.Tone.Gold) { BeforeOpen = refreshKainosBandGrid };
                _kainosModeDrop = new KainosDropDown("MODE", KainosUI.Tone.Gold);
                _kainosFilterDrop = new KainosDropDown("FILTER", KainosUI.Tone.Ice);
                _kainosShiftReset = new KainosButtonGrid(1, KainosUI.Tone.Ice) { LabelFor = b => "Reset" };   // the skin's image button
                kainosAddVfoSection();          // the VFO faces: consoleKainosFlag.cs
                _kainosColumn.AddSection("sync", "VFO SYNC", kainosSyncMeasure, kainosSyncArrange);
                _kainosColumn.AddSection("meters", "METERS", kainosMetersMeasure, kainosMetersArrange);
                _kainosColumn.AddSection("band", "BAND", kainosBandMeasure, kainosBandArrange);
                _kainosColumn.AddSection("rx", "RX", w => kainosRowsHeight(kainosRxRows), r => kainosRowsArrange(kainosRxRows, r));
                _kainosColumn.AddSection("tx", "TX", kainosTxMeasure, kainosTxArrange);
                kainosAddMoreSections();        // EQ, KAINOS AUDIO, FREEDV, MEMORY: consoleKainosTabs.cs
                _kainosColumn.GlideEnded += kainosStandInsOff;
                _kainosColumn.GlideStarting += () => { if (_kainosLayout) kainosStandInPictures(); };
                _kainosColumn.TabsChanged += (s, e) =>
                {
                    KainosColumnTabs = _kainosColumn.TabState;
                    KainosSettingsChanged?.Invoke(this, EventArgs.Empty);
                    positionKainosColumn();
                };

                // the HF / GEN / VHF band panels are swapped by Thetis (its VHF+ / HF buttons)
                foreach (Control p in new Control[] { panelBandHF, panelBandGEN, panelBandVHF })
                    p.VisibleChanged += (s, e) => { if (_kainosLayout) { refreshKainosBandGrid(); positionKainosColumn(); } };
                // Thetis shows the mode panel of the current mode, and shows / hides some RX and TX controls
                foreach (Control c in kainosModePanels.Concat(kainosRxRows.SelectMany(r => r)).Concat(kainosTxRows.SelectMany(r => r)))
                    if (c != udTXStepAttData)       // shown and hidden at every key-up: it changes no row's height
                    c.VisibleChanged += (s, e) => { if (_kainosLayout && !_kainosPlacing) positionKainosColumn(); };

                // anything Thetis moves or resizes can change the free space on the right
                SizeChanged += (s, e) => positionKainosColumn();
                panelDisplay.SizeChanged += (s, e) => positionKainosColumn();
                foreach (Control c in Controls)
                    if (!(c is KainosColumn) && !(c is KainosDock))
                    {
                        c.LocationChanged += (s, e) => { if (_kainosLayout && !_kainosPlacing) positionKainosColumn(); };
                        c.VisibleChanged += (s, e) => { if (_kainosLayout && !_kainosPlacing) positionKainosColumn(); };     // RX2's panels under the panadapter
                    }

                // a meter container added in Setup, or floated / docked again: its tab comes and goes (GitHub #61)
                ControlAdded += (s, e) => { if (e.Control is ucMeter && _kainosLayout) BeginInvoke(new Action(positionKainosColumn)); };
                ControlRemoved += (s, e) => { if (e.Control is ucMeter && _kainosLayout) BeginInvoke(new Action(positionKainosColumn)); };

                Shown += (s, e) => { _kainosShown = true; if (_kainosLayout) BeginInvoke(new Action(kainosAttachMeter)); };
                // and everything drawn once more: a Kainos control that keeps its place and size (the info bar's Blobs /
                // Peak buttons) isn't repainted by the layout, and kept its old-scale picture (GitHub #27)
                KainosUI.ScaleChanged += (s, e) => { kainosUnfitPanels(); positionKainosColumn(); Invalidate(true); };
            }
            _kainosColumn.TabState = kainosAudioTabsFrom(KainosColumnTabs);     // KAINOS AUDIO split in two (#118)
            kainosUnfitPanels();        // a skin load can have set the mode panels' layout again
            kainosPartsOn();
            if (_kainosShown) kainosAttachMeter();
            positionKainosColumn();
        }

        private void kainosColumnOff()
        {
            if (_kainosColumn == null) return;
            kainosPartsOff();
            kainosDetachMeter();
            kainosRestoreDisplayLocation();
            ResizeConsole(h_delta, v_delta);     // Thetis puts the panadapter and its panels back
            // and Thetis lays its view out again, as its Collapse / Expand does: the borrowed AF, AGC, preamp and drive
            // controls go to its own places for them (the "basis" positions). Put back where they were when the column
            // took them, they could be out of date and sit off to the side, half behind the panadapter, until a
            // Collapse / Expand (the rest of GitHub #93, seen 2026-11-20).
            if (collapsedDisplay) CollapseDisplay(); else ExpandDisplay();
        }

        // moves and collapses (the parts of Kainos layout that take Thetis controls over)
        private void kainosPartsOn()
        {
            refreshKainosBandGrid();
            _kainosModeDrop.SetTargets(orderedButtons(panelMode));
            _kainosFilterDrop.SetTargets(orderedButtons(panelFilter).Where(b => b is RadioButton));
            _kainosShiftReset.SetTargets(new ButtonBase[] { btnFilterShiftReset });
            foreach (Control c in new Control[] { _kainosBandDrop, _kainosModeDrop, _kainosFilterDrop, _kainosShiftReset })
                if (c.Parent != _kainosColumn.Viewport) _kainosColumn.Viewport.Controls.Add(c);
            kainosMoveIn(kainosFilterExtras);
            kainosMoveIn(kainosRxRows.SelectMany(r => r));
            kainosMoveIn(kainosTxRows.SelectMany(r => r));
            // a bare check box (RX2's SQL) keeps 1 x 1: Thetis's skin sizes its button images from it, and can't at 0 x 0
            foreach (Control c in kainosCollapseTargets) kainosCollapse(c, c is CheckBox ? (Func<Size, Size>)(full => new Size(1, 1)) : null);
            kainosBarOn();          // the panadapter's bar: consoleKainosBar.cs
            lblPAProfile.Visible = false;       // the PA PROFILE tab: consoleKainosTabs.cs
            _kainosColumn.Visible = true;
            _kainosPartsOn = true;
        }

        private void kainosPartsOff()
        {
            _kainosPartsOn = false;
            kainosRestoreThetisMeters();
            _kainosColumn.Visible = false;
            kainosBarOff();
            setPAProfileLabelPos();
            foreach (KeyValuePair<Control, KeyValuePair<Control, Point>> kv in _kainosMovedIn.ToList())
            {
                kv.Key.ParentChanged -= kainosMovedParentChanged;
                if (kv.Key.Parent == _kainosColumn.Viewport)      // still ours (Thetis's collapse code moves some itself)
                {
                    kv.Value.Key.Controls.Add(kv.Key);
                    kv.Key.Location = kv.Value.Value;
                }
                // the size and the label settings the column changed, wherever the control is now (GitHub #93)
                Size sz;
                if (_kainosMovedSize.TryGetValue(kv.Key, out sz)) kv.Key.Size = sz;
                Label l = kv.Key as Label;
                KeyValuePair<bool, ContentAlignment> la;
                if (l != null && _kainosMovedLabel.TryGetValue(l, out la)) { l.TextAlign = la.Value; l.AutoSize = la.Key; }
            }
            _kainosMovedIn.Clear();
            _kainosMovedSize.Clear();
            _kainosMovedLabel.Clear();
            foreach (KeyValuePair<Control, Size> kv in _kainosCollapsed.ToList())
                kv.Key.Size = kv.Value;
            _kainosCollapsed.Clear();
            _kainosCollapseTo.Clear();
            kainosUnfitPanels();
            foreach (Control p in kainosModePanels) kainosUnpin(p);
            kainosUnpin(grpVFOBetween);
            if (_kainosMeter != null) kainosUnpin(_kainosMeter);
        }

        // ---- saving the moved controls (GitHub #91) ----
        // Thetis saves the console's controls by walking its own children, and one level into its GroupBoxTS and PanelTS
        // panels (SaveState / GetState). The controls moved into the column are deeper than that, so they weren't
        // saved: the Master AF slider (and the column's other RX / TX sliders) came back at their designer value after
        // every restart. These two add the moved controls that Thetis would have saved where they live in Classic.

        private IEnumerable<Control> kainosMovedSaveable()
        {
            foreach (KeyValuePair<Control, KeyValuePair<Control, Point>> kv in _kainosMovedIn.ToList())
            {
                Control c = kv.Key, home = kv.Value.Key;
                if (c == null || c.Parent == home) continue;        // at home: Thetis's own walk sees it (or not, as it would)
                bool savedThere = home == this || (home != null && home.Parent == this && (home.GetType() == typeof(GroupBoxTS) || home.GetType() == typeof(PanelTS)));
                if (!savedThere) continue;
                if (c.GetType() == typeof(GroupBoxTS) || c.GetType() == typeof(PanelTS)) { foreach (Control c2 in c.Controls) yield return c2; }
                else yield return c;
            }
        }

        // SaveState: the moved controls not already in the list
        private void kainosAddMovedState(List<string> a, List<string> alwaysSave)
        {
            HashSet<string> have = new HashSet<string>(a.Select(s => { int i = s.IndexOf('/'); return i < 0 ? s : s.Substring(0, i); }));
            foreach (Control c in kainosMovedSaveable())
                if (!string.IsNullOrEmpty(c.Name) && !have.Contains(c.Name)) addControlState(a, c, alwaysSave, true, true);
        }

        // GetState: the moved controls, so their saved values find them
        private void kainosAddMovedControls(Dictionary<string, Control> ctrls)
        {
            foreach (Control c in kainosMovedSaveable())
                if (!string.IsNullOrEmpty(c.Name) && !ctrls.ContainsKey(c.Name)) ctrls.Add(c.Name, c);
        }

        // Thetis controls into the column's viewport, remembering their own parent and place for Classic
        private void kainosMoveIn(IEnumerable<Control> controls)
        {
            foreach (Control c in controls)
            {
                if (c == null) continue;
                if (c.Parent != _kainosColumn.Viewport)
                {
                    _kainosMovedIn[c] = new KeyValuePair<Control, Point>(c.Parent, c.Location);
                    if (!_kainosMovedSize.ContainsKey(c)) _kainosMovedSize[c] = c.Size;
                    Label l = c as Label;
                    if (l != null && !_kainosMovedLabel.ContainsKey(l)) _kainosMovedLabel[l] = new KeyValuePair<bool, ContentAlignment>(l.AutoSize, l.TextAlign);
                    _kainosColumn.Viewport.Controls.Add(c);
                }
                c.ParentChanged -= kainosMovedParentChanged;
                c.ParentChanged += kainosMovedParentChanged;
            }
        }

        // Thetis puts some of these back itself (ExpandDisplay re-parents the AF, AGC and preamp controls, also at
        // start-up): take its parent and place as their home for Classic, and bring them back into the column
        private void kainosMovedParentChanged(object sender, EventArgs e)
        {
            Control c = (Control)sender;
            if (!_kainosPartsOn || _kainosColumn == null || c.Parent == _kainosColumn.Viewport || c.Parent == null) return;
            if (c == udTXStepAttData) return;       // Thetis took it to RX2's S-ATT box (transmitting on VFO B): leave it there
            _kainosMovedIn[c] = new KeyValuePair<Control, Point>(c.Parent, c.Location);
            BeginInvoke(new Action(() =>
            {
                if (!_kainosPartsOn || c.Parent == _kainosColumn.Viewport) return;
                _kainosMovedIn[c] = new KeyValuePair<Control, Point>(c.Parent, c.Location);
                _kainosColumn.Viewport.Controls.Add(c);
                positionKainosColumn();
            }));
        }

        // collapse to zero size (or the size 'to' gives for the full size); a resize or skin load that sizes it again
        // is caught and the new size kept for Classic
        private void kainosCollapse(Control c, Func<Size, Size> to = null)
        {
            to = to ?? (full => Size.Empty);
            _kainosCollapseTo[c] = to;
            if (!_kainosCollapsed.ContainsKey(c))
            {
                _kainosCollapsed[c] = c.Size;
                c.SizeChanged -= kainosCollapsedSizeChanged;
                c.SizeChanged += kainosCollapsedSizeChanged;
            }
            else if (c.Size != to(_kainosCollapsed[c])) _kainosCollapsed[c] = c.Size;
            c.Size = to(_kainosCollapsed[c]);
        }

        private void kainosCollapsedSizeChanged(object sender, EventArgs e)
        {
            Control c = (Control)sender;
            if (!_kainosPartsOn || !_kainosCollapsed.ContainsKey(c) || !_kainosCollapseTo.ContainsKey(c)) return;
            Func<Size, Size> to = _kainosCollapseTo[c];
            if (c.Size == to(_kainosCollapsed[c])) return;
            _kainosCollapsed[c] = c.Size;
            BeginInvoke(new Action(() =>
            {
                if (_kainosPartsOn && _kainosCollapsed.ContainsKey(c) && _kainosCollapseTo.ContainsKey(c)) c.Size = _kainosCollapseTo[c](_kainosCollapsed[c]);
            }));
        }

        private static IEnumerable<ButtonBase> orderedButtons(Control panel)
        {
            return panel.Controls.OfType<ButtonBase>().OrderBy(b => b.Top).ThenBy(b => b.Left);
        }

        private void refreshKainosBandGrid()
        {
            // the grid Thetis would show (Thetis's own choice: the Legacy Items "Hide band button grid" hides all three panels)
            Control p = _bands_VHF_selected ? panelBandVHF : _bands_GEN_selected ? panelBandGEN : panelBandHF;
            _kainosBandDrop.SetTargets(orderedButtons(p));
        }

        // The column runs down the right-hand side, below and above any Thetis panels that still reach into that
        // space (at narrow window sizes the VFO B box and the bottom panels can), and the panadapter gives way
        private void positionKainosColumn()
        {
            if (_kainosColumn == null || !_kainosLayout || _kainosPlacing) return;
            _kainosPlacing = true;
            try
            {
                // Thetis's collapsed display has its own layout: step aside, and come back when it's expanded
                if (collapsedDisplay)
                {
                    if (_kainosCompactOn) { _kainosPlacing = false; SetKainosCompact(false); _kainosPlacing = true; }
                    if (_kainosPartsOn) kainosPartsOff();
                    if (_kainosDock != null) _kainosDock.Visible = false;
                    return;
                }
                if (!_kainosPartsOn) { kainosPartsOn(); positionKainosDock(); }
                kainosSyncContainerTabs();
                if (_kainosCompactOn) { kainosHideThetisMeters(); kainosCompactPlace(); return; }    // consoleKainosCompact.cs

                int width = KainosUI.S(312);
                int x = ClientSize.Width - width - 4;
                int top = kainosMenuBottom + 4;
                int bottom = (statusStripMain.Visible ? statusStripMain.Top : ClientSize.Height) - 4;
                int mid = (top + bottom) / 2;
                kainosHideThetisMeters();
                foreach (Control c in Controls)
                {
                    if (c == _kainosColumn || c is KainosDock || c == panelDisplay || c == menuStrip1 || c == statusStripMain) continue;
                    if (c is ucMeter) continue;
                    if (c == _kainosMeter || c == grpVFOBetween || kainosModePanels.Contains(c)) continue;
                    if (_kainosCollapsed.ContainsKey(c)) continue;      // ours, collapsed (Thetis can size one again for a moment)
                    if (!c.Visible || c.Width == 0 || c.Height == 0) continue;
                    if (c.Right <= x || c.Left >= x + width) continue;
                    if (c.Bottom < mid) top = Math.Max(top, c.Bottom + 4);
                    else bottom = Math.Min(bottom, c.Top - 4);
                }
                _kainosColumn.SetBounds(x, top, width, Math.Max(80, bottom - top));
                _kainosColumn.SendToBack();
                kainosFitDisplay(x - 6);
                _kainosColumn.ArrangeSections();
            }
            finally
            {
                _kainosPlacing = false;
                if (_kainosLayout && _kainosPartsOn) kainosFreeMetersFront();      // consoleKainosFreeMeters.cs
            }
        }

        // the panadapter fills the space between the dock and the column, and from the menu down (the VFO boxes'
        // row is gone); its bottom stays where Thetis puts it (Classic puts its place back, and Thetis its size)
        private Point _kainosDisplayLocation = new Point(-1, -1);
        private void kainosFitDisplay(int right)
        {
            if (_kainosDisplayLocation.X < 0) _kainosDisplayLocation = panelDisplay.Location;
            if (_kainosCompactOn)
            {
                int left = KainosUI.S(6) + 2;       // beside the compact view's edge strip
                if (panelDisplay.Left != left) panelDisplay.Left = left;
            }
            else if (_kainosDock != null && _kainosDock.Visible)
            {
                int left = _kainosDock.Right + 6;
                if (panelDisplay.Left != left) panelDisplay.Left = left;
            }
            int w = Math.Max(200, right - panelDisplay.Left);
            if (panelDisplay.Width != w) panelDisplay.Width = w;
            int top = kainosMenuBottom + 4;
            int bottom = kainosDisplayBottom();
            int term = kainosTermDockHeight;
            if (term > 0 && bottom - term - KainosTermGap - top > 160) bottom -= term + KainosTermGap;      // the RTTY / CW / module terminal under it (consoleKainosTerminal.cs)
            if (bottom - top > 100 && (panelDisplay.Top != top || panelDisplay.Height != bottom - top))
                panelDisplay.SetBounds(panelDisplay.Left, top, panelDisplay.Width, bottom - top);

            // Thetis places the pan and zoom sliders (anchored to the top of the panel) for its own height: down by
            // what the panel has grown (the zoom buttons and info bar are anchored to the bottom and follow)
            int grown = panelDisplay.Height - (gr_display_size_basis.Height + v_delta);
            kainosSetTop(lblDisplayPan, lbl_displaypan_basis.Y + v_delta + grown);
            kainosSetTop(ptbDisplayPan, tb_displaypan_basis.Y + v_delta + grown);
            kainosSetTop(btnDisplayPanCenter, ptbDisplayPan.Top);
            kainosSetTop(lblDisplayZoom, lbl_display_zoom_basis.Y + v_delta + grown);
            kainosSetTop(ptbDisplayZoom, tb_display_zoom_basis.Y + v_delta + grown);
            positionKainosBar();
            kainosPlaceTermDock();
        }

        // with Thetis's panels under the panadapter collapsed, it reaches down to the status bar, or to the top of
        // whatever Thetis still shows under it (RX2's panels when RX2 is on)
        private int kainosDisplayBottom()
        {
            if (_kainosCompactOn) return (statusStripMain.Visible ? statusStripMain.Top : ClientSize.Height) - 4;     // the compact view: down to the status bar
            int thetis = gr_display_basis.Y + gr_display_size_basis.Height + v_delta;
            int bottom = (statusStripMain.Visible ? statusStripMain.Top : ClientSize.Height) - 4;
            foreach (Control c in Controls)
            {
                if (c == panelDisplay || c == statusStripMain || c == menuStrip1 || c is KainosColumn || c is KainosDock || c is IKainosTerminal || c is ucMeter) continue;
                if (_kainosCollapsed.ContainsKey(c) || c == _kainosMeter || c == grpVFOBetween || kainosModePanels.Contains(c)) continue;
                if (!c.Visible || c.Width == 0 || c.Height == 0 || c.Top < -10000) continue;
                if (c.Right <= panelDisplay.Left || c.Left >= panelDisplay.Right || c.Top < thetis - 2) continue;
                bottom = Math.Min(bottom, c.Top - 4);
            }
            return Math.Max(thetis, bottom);
        }

        private static void kainosSetTop(Control c, int top) { if (c.Top != top) c.Top = top; }

        internal void kainosRestoreDisplayLocation()
        {
            if (_kainosDisplayLocation.X >= 0)
            {
                panelDisplay.Location = _kainosDisplayLocation;
                // and its size, as Thetis's ExpandDisplay has it (GitHub #93): the Kainos layout makes it reach down to
                // the status bar, and ResizeConsole doesn't size it, so it stayed tall and the pan and zoom sliders
                // (placed from its top) sat on the waterfall, above the zoom buttons (anchored to its bottom)
                if (!collapsedDisplay)
                {
                    if (LegacyItemController.ExpandSpectrumToRight)
                        panelDisplay.Size = new Size(ClientSize.Width - gr_display_basis.X - 8, gr_display_size_basis.Height + v_delta);
                    else
                        panelDisplay.Size = new Size(gr_display_size_basis.Width + h_delta, gr_display_size_basis.Height + v_delta);
                }
                // the pan and zoom sliders where Thetis has them (its ExpandDisplay)
                kainosSetTop(lblDisplayPan, lbl_displaypan_basis.Y + v_delta);
                kainosSetTop(ptbDisplayPan, tb_displaypan_basis.Y + v_delta);
                kainosSetTop(btnDisplayPanCenter, ptbDisplayPan.Top);
                kainosSetTop(lblDisplayZoom, lbl_display_zoom_basis.Y + v_delta);
                kainosSetTop(ptbDisplayZoom, tb_display_zoom_basis.Y + v_delta);
            }
            _kainosDisplayLocation = new Point(-1, -1);
        }

        // pinned controls: placed over the column in console coordinates; parked off screen when their tab is off
        // or they are scrolled out of the column
        private void kainosPin(Control c, Rectangle viewportRect, bool sizeToWidth)
        {
            if (_kainosColumn.Gliding && kainosStandIn(c, viewportRect)) return;
            Rectangle vp = _kainosColumn.Viewport.Bounds;
            if (sizeToWidth && c.Width != viewportRect.Width) c.Width = viewportRect.Width;
            // the part of the panel inside the viewport: a panel lies over the column, so the column can't clip it. It
            // used to be hidden whenever any of it was out of view, so scrolling down to the AUDIO SCOPE took the TX
            // tab's mode panel away while its top was still on screen (GitHub #20); now it's cut to the visible part.
            // A meter container still goes all or nothing: it's a DirectX surface, which a window region may not clip.
            int top = viewportRect.Top, visTop = Math.Max(0, top), visBottom = Math.Min(vp.Height, top + c.Height);
            bool whole = top >= 0 && top + c.Height <= vp.Height && _kainosColumn.Visible;
            bool part = !(c is ucMeter) && _kainosColumn.Visible && visBottom > visTop;
            bool inView = whole || part;
            kainosClip(c, whole || !part ? Rectangle.Empty : new Rectangle(0, visTop - top, c.Width, visBottom - visTop));
            Point p = inView ? new Point(_kainosColumn.Left + vp.Left + viewportRect.Left, _kainosColumn.Top + vp.Top + viewportRect.Top)
                             : new Point(-20000, -20000);
            if (c.Location != p) c.Location = p;
            if (inView) c.BringToFront();
        }

        // a pinned panel's clip (kainosPin); Empty takes it off
        private readonly Dictionary<Control, Rectangle> _kainosClips = new Dictionary<Control, Rectangle>();
        private void kainosClip(Control c, Rectangle clip)
        {
            Rectangle old;
            if (!_kainosClips.TryGetValue(c, out old)) old = Rectangle.Empty;
            if (old == clip) return;
            Region was = c.Region;
            c.Region = clip.IsEmpty ? null : new Region(clip);
            if (was != null) was.Dispose();
            if (clip.IsEmpty) _kainosClips.Remove(c); else _kainosClips[c] = clip;
        }

        // While the column glides, a pinned panel (the meter, VFO SYNC, the TX tab's mode panel) is a picture of itself
        // inside the column: the real one lies over the column, so it can't be clipped at the column's edges (it was
        // hidden whenever part of it was out of view), and the meter draws on its own timer (it went blank while moved
        // every frame). The real panels come back when the glide ends.
        private readonly Dictionary<Control, PictureBox> _kainosStandIns = new Dictionary<Control, PictureBox>();
        // the last picture of each, and when its panel was put back: the meter only draws itself again with its next
        // reading, so for a moment after it's moved it shows its empty background. A glide that starts soon after the
        // last one uses the last picture instead of photographing the empty meter.
        private readonly Dictionary<Control, Bitmap> _kainosStandInPics = new Dictionary<Control, Bitmap>();
        private DateTime _kainosStandInsBack = DateTime.MinValue;

        // as a glide starts: a picture of each pinned panel that's on screen, settled and not covered (by a menu or
        // another window). It used to be taken once a second while the column was still, but PrintWindow of a DirectX
        // panel has Windows paint the whole window first, which held up the UI thread (the panadapter's cursor marks,
        // mouse moves) for 60-190 ms every second. A glide soon after the last one keeps the last picture, since a
        // moved meter shows its empty background until its next reading.
        private void kainosStandInPictures()
        {
            if (_kainosColumn == null || !_kainosColumn.Visible || WindowState == FormWindowState.Minimized) return;
            if ((DateTime.Now - _kainosStandInsBack).TotalMilliseconds < 1500) return;
            foreach (Control c in kainosModePanels.Concat(new Control[] { grpVFOBetween, kainosMeterFree ? null : _kainosMeter }))
            {
                if (c == null || !c.Visible || c.Left < -10000 || c.Width <= 0 || c.Height <= 0 || !c.IsHandleCreated) continue;
                // the middle of the part that shows: a panel cut at the column's edge (kainosClip) may not show its own middle
                Rectangle shows;
                if (!_kainosClips.TryGetValue(c, out shows)) shows = new Rectangle(0, 0, c.Width, c.Height);
                Point mid = c.PointToScreen(new Point(shows.Left + shows.Width / 2, shows.Top + shows.Height / 2));
                Control top = Control.FromChildHandle(kainosWindowFromPoint(mid));
                bool ours = false;
                for (Control t = top; t != null; t = t.Parent) if (t == c) { ours = true; break; }
                if (!ours) continue;
                // PrintWindow with PW_RENDERFULLCONTENT: the meter is drawn by DirectX, which a copy of the screen from
                // in here doesn't see (it came out as the meter's empty background)
                Bitmap bmp = new Bitmap(c.Width, c.Height);
                bool ok = false;
                try
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        IntPtr hdc = g.GetHdc();
                        try { ok = kainosPrintWindow(c.Handle, hdc, 2); }
                        finally { g.ReleaseHdc(hdc); }
                    }
                }
                catch { ok = false; }
                if (!ok) { bmp.Dispose(); continue; }
                Bitmap last;
                if (_kainosStandInPics.TryGetValue(c, out last)) last.Dispose();
                _kainosStandInPics[c] = bmp;
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PrintWindow")]
        private static extern bool kainosPrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "WindowFromPoint")]
        private static extern IntPtr kainosWindowFromPoint(Point p);

        private bool kainosStandIn(Control c, Rectangle viewportRect)
        {
            PictureBox pb;
            if (!_kainosStandIns.TryGetValue(c, out pb))
            {
                // its picture as it is on screen now (a panel that wasn't in view keeps the old way)
                // the picture taken while the column was still (a moved meter is blank until its next reading)
                Bitmap bmp;
                if (!_kainosStandInPics.TryGetValue(c, out bmp) || bmp.Size != c.Size) return false;
                pb = new PictureBox { Name = "kainosStandIn" + _kainosStandIns.Count, Image = bmp, Size = c.Size, BackColor = KainosUI.Surface, Enabled = false };
                _kainosColumn.Viewport.Controls.Add(pb);
                _kainosStandIns[c] = pb;
                c.Location = new Point(-20000, -20000);
            }
            if (pb.Location != viewportRect.Location) pb.Location = viewportRect.Location;
            return true;
        }

        private void kainosStandInsOff()
        {
            if (_kainosStandIns.Count == 0) return;
            foreach (PictureBox pb in _kainosStandIns.Values)
            {
                pb.Parent?.Controls.Remove(pb);
                pb.Image = null;            // kept in _kainosStandInPics for the next glide
                pb.Dispose();
            }
            _kainosStandIns.Clear();
            _kainosStandInsBack = DateTime.Now;
            _kainosColumn.ArrangeSections();
        }

        private void kainosUnpin(Control c)
        {
            // Thetis places these itself; a resize puts them back
            kainosClip(c, Rectangle.Empty);
            if (c.Left < -10000) c.Location = new Point(0, 0);
        }

        #region BAND

        private int kainosBandMeasure(int w)
        {
            return KainosDropDown.PreferredHeight + KainosUI.S(8) + KainosUI.S(24) * 3 + KainosUI.S(4) * 2;
        }

        private void kainosBandArrange(Rectangle r)
        {
            int gap = KainosUI.S(6), y = r.Top;
            int dw = (r.Width - gap * 2) / 3;
            _kainosBandDrop.SetBounds(r.Left, y, dw, KainosDropDown.PreferredHeight);
            _kainosModeDrop.SetBounds(r.Left + dw + gap, y, dw, KainosDropDown.PreferredHeight);
            _kainosFilterDrop.SetBounds(r.Left + (dw + gap) * 2, y, r.Width - (dw + gap) * 2, KainosDropDown.PreferredHeight);
            y += KainosDropDown.PreferredHeight + KainosUI.S(8);
            // width and shift sliders, each with its label, then low / high
            int row = KainosUI.S(24), lw = KainosUI.S(46);
            placeLabel(lblFilterWidth, r.Left, y, lw, row);
            ptbFilterWidth.SetBounds(r.Left + lw, y, r.Width - lw, row);
            y += row + KainosUI.S(4);
            placeLabel(lblFilterShift, r.Left, y, lw, row);
            int reset = KainosUI.S(48);
            ptbFilterShift.SetBounds(r.Left + lw, y, r.Width - lw - reset - 4, row);
            _kainosShiftReset.SetBounds(r.Right - reset, y, reset, row);
            y += row + KainosUI.S(4);
            int half = r.Width / 2;
            placeLabel(lblFilterLow, r.Left, y, lw, row);
            udFilterLow.SetBounds(r.Left + lw, y + 2, half - lw - 6, row - 4);
            placeLabel(lblFilterHigh, r.Left + half, y, lw, row);
            udFilterHigh.SetBounds(r.Left + half + lw, y + 2, half - lw, row - 4);
        }

        private static void placeLabel(Control l, int x, int y, int w, int h)
        {
            l.SetBounds(x, y, w, h);
            Label lbl = l as Label;
            if (lbl != null) { lbl.AutoSize = false; lbl.TextAlign = ContentAlignment.MiddleLeft; }
        }

        #endregion

        #region VFO SYNC

        // laid out for the column (consoleKainosSync.cs)
        private int kainosSyncMeasure(int w)
        {
            return kainosSyncLayout(w, false);
        }

        private void kainosSyncArrange(Rectangle r)
        {
            int h = kainosSyncLayout(r.Width, true);
            kainosPin(grpVFOBetween, new Rectangle(r.Left, r.Top, r.Width, h), false);
        }

        #endregion

        #region RX and TX rows

        // A row of Thetis controls: a label and slider become label above, slider full width; the AGC / preamp row
        // is two label + box pairs side by side; squelch is its check box above the slider
        private static bool kainosShown(Control c) { return c != null && c.Visible; }

        private int kainosRowHeight(Control[] row)
        {
            if (!row.Any(kainosShown)) return 0;
            if (row.Length == 2) return KainosUI.S(18) + KainosUI.S(26);
            if (row.Length == 3) return KainosUI.S(24) + KainosUI.S(26);      // squelch
            return KainosUI.S(26);
        }

        private int kainosRowsHeight(Control[][] rows)
        {
            int h = 0, gap = KainosUI.S(6);
            foreach (Control[] row in rows) { int rh = kainosRowHeight(row); if (rh > 0) h += rh + gap; }
            return Math.Max(0, h - gap);
        }

        private void kainosRowsArrange(Control[][] rows, Rectangle r)
        {
            int y = r.Top, gap = KainosUI.S(6);
            foreach (Control[] row in rows)
            {
                int rh = kainosRowHeight(row);
                if (rh == 0)
                {
                    foreach (Control c in row) c.Top = -30000;       // all hidden by Thetis: keep them clear
                    continue;
                }
                if (row.Length == 2)
                {
                    row[0].SetBounds(r.Left, y, r.Width, KainosUI.S(18));
                    Label l = row[0] as Label;
                    if (l != null) { l.AutoSize = false; l.TextAlign = ContentAlignment.MiddleLeft; }
                    row[1].SetBounds(r.Left, y + KainosUI.S(18), r.Width, KainosUI.S(26));
                }
                else if (row.Length == 3)
                {
                    row[0].SetBounds(r.Left, y, r.Width, KainosUI.S(22));
                    row[1].SetBounds(r.Left, y + KainosUI.S(24), r.Width, KainosUI.S(22));
                    row[2].SetBounds(r.Left + 8, y + KainosUI.S(24) + KainosUI.S(22), r.Width - 16, 3);
                }
                else
                {
                    // AGC: label + mode; preamp: label + whichever of the preamp box / step attenuator Thetis shows
                    int half = r.Width / 2, lw = KainosUI.S(52);
                    placeLabel(row[0], r.Left, y, lw, rh);
                    row[1].SetBounds(r.Left + lw, y + 2, half - lw - 6, rh - 4);
                    placeLabel(row[2], r.Left + half, y, lw, rh);
                    for (int i = 3; i < row.Length; i++) row[i].SetBounds(r.Left + half + lw, y + 2, half - lw, rh - 4);
                }
                y += rh + gap;
            }
        }

        private Control kainosModePanel { get { return kainosModePanels.FirstOrDefault(p => p.Visible); } }

        private int kainosTxMeasure(int w)
        {
            Control p = kainosModePanel;
            int rows = kainosRowsHeight(kainosTxRows);
            if (p == panelModeSpecificPhone) return rows + KainosUI.S(8) + kainosPhoneLayout(w, false);     // consoleKainosPhone.cs
            if (p == panelModeSpecificDigital) return rows + KainosUI.S(8) + kainosDigitalLayout(w, false); // consoleKainosDigital.cs
            if (p != null) kainosFitPanel(p, w);
            return rows + (p != null ? KainosUI.S(8) + p.Height : 0);
        }

        private void kainosTxArrange(Rectangle r)
        {
            kainosRowsArrange(kainosTxRows, r);
            int y = r.Top + kainosRowsHeight(kainosTxRows) + KainosUI.S(8);
            Control shown = kainosModePanel;
            foreach (Control p in kainosModePanels)
            {
                if (p == shown)
                {
                    if (p == panelModeSpecificPhone) kainosPhoneLayout(r.Width, true);
                    else if (p == panelModeSpecificDigital) kainosDigitalLayout(r.Width, true);
                    else kainosFitPanel(p, r.Width);
                    kainosPin(p, new Rectangle(r.Left, y, r.Width, p.Height), false);
                }
                else if (p.Left > -10000) p.Location = new Point(-20000, -20000);
            }
        }

        // The mode panels are laid out for 336 pixels; in a narrower column the panel and everything in it (place,
        // size and font) is scaled down to fit. The exact original values are kept and put back in Classic, after a
        // skin load and when the UI scale changes, so nothing drifts.
        private class KainosPanelFit
        {
            public float Factor;
            public readonly Dictionary<Control, KeyValuePair<Rectangle, Font>> Original = new Dictionary<Control, KeyValuePair<Rectangle, Font>>();
        }
        private readonly Dictionary<Control, KainosPanelFit> _kainosFits = new Dictionary<Control, KainosPanelFit>();

        private void kainosFitPanel(Control panel, int width)
        {
            KainosPanelFit fit;
            if (!_kainosFits.TryGetValue(panel, out fit))
            {
                fit = new KainosPanelFit { Factor = 1f };
                kainosRecord(panel, fit);
                _kainosFits[panel] = fit;
            }
            int w0 = fit.Original[panel].Key.Width;
            float f = Math.Min(1f, width / (float)Math.Max(1, w0));
            if (Math.Abs(f - fit.Factor) < 0.005f) return;
            fit.Factor = f;
            panel.SuspendLayout();
            foreach (KeyValuePair<Control, KeyValuePair<Rectangle, Font>> kv in fit.Original)
            {
                Rectangle b = kv.Value.Key;
                Font font = kv.Value.Value;
                if (kv.Key == panel) kv.Key.Size = new Size((int)Math.Round(b.Width * f), (int)Math.Round(b.Height * f));
                else kv.Key.SetBounds((int)Math.Round(b.X * f), (int)Math.Round(b.Y * f), (int)Math.Round(b.Width * f), (int)Math.Round(b.Height * f));
                if (font != null && f < 1f) kv.Key.Font = new Font(font.FontFamily, font.Size * f, font.Style, font.Unit);
                else if (font != null) kv.Key.Font = font;
            }
            panel.ResumeLayout();
        }

        private static void kainosRecord(Control c, KainosPanelFit fit)
        {
            fit.Original[c] = new KeyValuePair<Rectangle, Font>(c.Bounds, c.Font);
            foreach (Control child in c.Controls) kainosRecord(child, fit);
        }

        private void kainosUnfitPanels()
        {
            foreach (KeyValuePair<Control, KainosPanelFit> pf in _kainosFits)
            {
                if (pf.Value.Factor >= 0.999f) continue;
                pf.Key.SuspendLayout();
                foreach (KeyValuePair<Control, KeyValuePair<Rectangle, Font>> kv in pf.Value.Original)
                {
                    Rectangle b = kv.Value.Key;
                    if (kv.Key == pf.Key) kv.Key.Size = b.Size; else kv.Key.Bounds = b;
                    kv.Key.Font = kv.Value.Value;
                }
                pf.Key.ResumeLayout();
            }
            _kainosFits.Clear();
            kainosPhoneRestore();
            kainosDigitalRestore();
            kainosSyncRestore();
        }

        #endregion

        #region METERS

        // The METERS tab holds a Thetis meter container of its own (made the first time, an ANAN multimeter, the
        // meter OE3IDE's FTDX-5000 skin draws). It stays a docked container that MeterManager owns and saves; Kainos
        // only sizes it to the column and keeps it there, and turns it off in Classic.
        private ucMeter _kainosMeter;

        private void kainosAttachMeter()
        {
            if (!_kainosLayout || !_kainosShown) return;
            Dictionary<string, ucMeter> all = MeterManager.MeterContainers;
            if (string.IsNullOrEmpty(KainosMeterId) || all == null || !all.ContainsKey(KainosMeterId))
            {
                KainosMeterId = MeterManager.AddMeterContainer(1, false);
                KainosMeterType = MeterType.ANANMM.ToString();
                MeterManager.clsMeter m = MeterManager.MeterFromId(KainosMeterId);
                if (m != null)
                {
                    m.AddMeter(MeterType.ANANMM);
                    m.ZeroOut(true, true);
                    m.Rebuild();
                }
                MeterManager.NoTitle(KainosMeterId, true);
                MeterManager.AutoContainerHeight(KainosMeterId, true);
                KainosSettingsChanged?.Invoke(this, EventArgs.Empty);
                all = MeterManager.MeterContainers;
                BeginInvoke(new Action(() => kainosOfferFtdx(true)));     // once: OE3IDE's FTDX-5000 skin
            }
            if (all == null || !all.ContainsKey(KainosMeterId)) return;
            ucMeter uc = all[KainosMeterId];
            if (_kainosMeter != uc)
            {
                _kainosMeter = uc;
                kainosHookMeterMenu(uc);
                uc.LocationChanged += (s, e) => { if (_kainosLayout && !_kainosPlacing && !kainosMeterFree) positionKainosColumn(); };
                uc.SizeChanged += (s, e) => { if (_kainosLayout && !_kainosPlacing && !kainosMeterFree) positionKainosColumn(); };
            }
            kainosMeterEnable(kainosMeterFree || _kainosColumn.IsOn("meters"));      // out of the column (#97): always on
            positionKainosDock();       // and the column
        }

        // Thetis meter containers docked on the console (made in Setup > Appearance > Meters/Gadgets, or brought over
        // from Thetis) sit where Kainos layout puts the column and the panadapter: left where they were, they covered
        // the column and squeezed it to nothing, hiding the RX tab's volume and squelch (GitHub issue #1). So each gets
        // a tab of its own in the column ("METER 2", numbered as Setup lists them), sized to the column like the METERS
        // tab; it used to be hidden, so a container made in Setup was gone at the next start (GitHub #61). Its tab
        // off, or the compact view, hides it. Their show on RX / TX still applies (MeterManager shows and hides them).
        // Classic puts them back where they're docked: Kainos moves them, but their docked place and size (what Setup
        // and the saved settings hold) are left alone. Floating containers (their own windows) are left alone too.
        private readonly List<ucMeter> _kainosHiddenMeters = new List<ucMeter>();
        private readonly HashSet<ucMeter> _kainosPlacedMeters = new HashSet<ucMeter>();     // moved into the column
        private readonly HashSet<ucMeter> _kainosHookedMeters = new HashSet<ucMeter>();

        private static string kainosContainerKey(ucMeter m) { return KainosColumn.ContainerKeyPrefix + m.ID; }

        // a docked container of the user's (not the METERS tab's own)
        private bool kainosIsUserContainer(ucMeter m)
        {
            return m != null && !m.IsDisposed && m != _kainosMeter && m.ID != KainosMeterId && !m.Floating && m.Parent == this && !kainosIsFree(m);
        }

        // a tab for each docked container, and none for one deleted or floated since
        private void kainosSyncContainerTabs()
        {
            Dictionary<string, ucMeter> all = MeterManager.MeterContainers;
            if (all == null || _kainosColumn == null) return;
            List<ucMeter> ordered = all.Values.OrderBy(m => m.Sequence).ToList();
            HashSet<string> keep = new HashSet<string>();
            for (int i = 0; i < ordered.Count; i++)
            {
                ucMeter m = ordered[i];
                if (!kainosIsUserContainer(m)) continue;
                string key = kainosContainerKey(m);
                keep.Add(key);
                string notes = (m.Notes ?? "").Trim();
                string title = notes.Length > 0 ? notes.ToUpperInvariant() : "METER " + (i + 1).ToString();     // Setup's number
                if (title.Length > 14) title = title.Substring(0, 14);
                if (!_kainosColumn.HasSection(key))
                {
                    ucMeter c = m;
                    _kainosColumn.AddSection(key, title, w => kainosContainerMeasure(c, w), r => kainosContainerArrange(c, r));
                }
                else _kainosColumn.SetTitle(key, title);
                if (_kainosHookedMeters.Add(m))
                {
                    // shown / hidden on RX / TX, moved back to its docked place by Thetis, or resized: lay out again
                    EventHandler again = (s, e) => { if (_kainosLayout && !_kainosPlacing && !kainosIsFree(s as ucMeter)) positionKainosColumn(); };
                    m.VisibleChanged += again;
                    m.LocationChanged += again;
                    m.SizeChanged += again;
                }
            }
            foreach (string key in _kainosColumn.TabList.Select(t => t.Key).Where(k => k.StartsWith(KainosColumn.ContainerKeyPrefix) && !keep.Contains(k)).ToList())
                _kainosColumn.RemoveSection(key);
            foreach (ucMeter m in _kainosPlacedMeters.Where(m => !kainosIsUserContainer(m)).ToList())
            {
                _kainosPlacedMeters.Remove(m);      // floated or deleted: Thetis has it now
                if (!m.IsDisposed && !m.Floating) m.RestoreLocation();
            }
        }

        // shown in the column: its tab on, the column showing, and not in the compact view
        private bool kainosContainerInColumn(ucMeter m)
        {
            return !_kainosCompactOn && _kainosColumn != null && _kainosColumn.Visible && _kainosColumn.IsOn(kainosContainerKey(m));
        }

        private int kainosContainerMeasure(ucMeter m, int w)
        {
            if (!kainosIsUserContainer(m) || !m.MeterEnabled || m.HiddenByMacro) return 0;     // hidden on RX / TX just now
            // its height at width w, as the METERS tab's (GitHub #56)
            int h = m.Width > 0 ? (int)Math.Round(m.Height * (double)w / m.Width) : m.Height;
            return Math.Max(KainosUI.S(40), Math.Min(h, kainosContainerMaxHeight(w)));
        }

        // a container can hold many meters: up to one and a half times the column's width
        private static int kainosContainerMaxHeight(int w) { return (int)(w * 1.5f); }

        private void kainosContainerArrange(ucMeter m, Rectangle r)
        {
            if (!kainosIsUserContainer(m) || !m.MeterEnabled || m.HiddenByMacro) return;
            _kainosHiddenMeters.Remove(m);
            _kainosPlacedMeters.Add(m);
            if (!m.Visible) m.Visible = true;
            if (m.Height > kainosContainerMaxHeight(r.Width)) m.Height = kainosContainerMaxHeight(r.Width);
            kainosPin(m, r, true);
        }

        private void kainosHideThetisMeters()
        {
            foreach (ucMeter m in Controls.OfType<ucMeter>().ToList())
            {
                if (m == _kainosMeter || m.ID == KainosMeterId || m.Floating || !m.Visible) continue;
                if (kainosIsFree(m)) continue;                     // placed on the screen by the user (GitHub #97)
                if (kainosContainerInColumn(m)) continue;          // placed by its tab
                m.Visible = false;
                if (!_kainosHiddenMeters.Contains(m)) _kainosHiddenMeters.Add(m);
            }
        }

        private void kainosRestoreThetisMeters()
        {
            foreach (ucMeter m in _kainosPlacedMeters)
                if (!m.IsDisposed && !m.Floating && m.Parent == this) { kainosClip(m, Rectangle.Empty); m.RestoreLocation(); }
            _kainosPlacedMeters.Clear();
            foreach (ucMeter m in _kainosHiddenMeters)
                if (!m.IsDisposed && !m.Floating && m.Parent == this && m.MeterEnabled) m.Visible = true;
            _kainosHiddenMeters.Clear();
        }

        // by its id, as Kainos started in Classic hasn't attached it: MeterManager brings it back as it was saved, and on
        // TX / RX, and it has no title bar to move it by, so it sat over the console's top left (GitHub #70)
        private void kainosDetachMeter()
        {
            if (!string.IsNullOrEmpty(KainosMeterId) && MeterManager.MeterContainers != null && MeterManager.MeterContainers.ContainsKey(KainosMeterId))
                kainosMeterEnable(false);
        }

        // the METERS tab's container on or off. Off, MeterManager is told not to bring it back on TX / RX (GitHub #26)
        private void kainosMeterEnable(bool on)
        {
            MeterManager.KainosHoldOff(KainosMeterId, !on);
            if (_kainosMeter == null || _kainosMeter.MeterEnabled != on) MeterManager.enableContainer(KainosMeterId, on);
        }

        private int kainosMetersMeasure(int w)
        {
            if (_kainosMeter == null) return (int)(w * 0.55f);
            // the height it will have at width w: the container keeps its meters' shape, so its height goes with its
            // width. Measuring its height as it was (at the width before) let the column flip for ever when the sections
            // only just filled it (GitHub #56): no scroll bar, so wider, so the meter grew taller, so a scroll bar, so
            // narrower, so the meter shrank... and the meter's resize starts each new layout.
            int h = _kainosMeter.Width > 0 ? (int)Math.Round(_kainosMeter.Height * (double)w / _kainosMeter.Width) : _kainosMeter.Height;
            return Math.Max(KainosUI.S(40), Math.Min(h, kainosMeterMaxHeight(w)));
        }

        // a meter container can grow taller than its meters (issue #1: everything under it was pushed out of sight):
        // no more than three-quarters of the column's width
        private static int kainosMeterMaxHeight(int w) { return (int)(w * 0.75f); }

        private void kainosMetersArrange(Rectangle r)
        {
            if (_kainosMeter == null || string.IsNullOrEmpty(KainosMeterId)) return;
            bool on = _kainosColumn.IsOn("meters") && _kainosColumn.Visible;
            kainosMeterEnable(on);
            if (!on) return;
            _kainosHiddenMeters.Remove(_kainosMeter);
            if (!_kainosMeter.Visible) _kainosMeter.Visible = true;        // never one of the Thetis containers hidden above
            if (_kainosMeter.Height > kainosMeterMaxHeight(r.Width)) _kainosMeter.Height = kainosMeterMaxHeight(r.Width);
            kainosPin(_kainosMeter, r, true);
        }

        #endregion
    }

    // The column: a bar of toggle tabs, then a viewport with the panels of the tabs that are on, scrolled with
    // the mouse wheel if they don't all fit
    internal class KainosColumn : Panel
    {
        private class Section
        {
            public string Key, Title;
            public bool On, DefaultOn;
            public int Added;                   // the order the sections were added in (Reset order)
            public Func<int, int> Measure;
            public Action<Rectangle> Arrange;
            public RectangleF TabRect;
            public Rectangle HeaderRect;
        }

        private readonly Console _console;
        private readonly List<Section> _sections = new List<Section>();
        private int _scroll, _contentHeight;
        private Section _hoverTab;
        public readonly KainosViewport Viewport;
        // the order the user has put the tabs in (from the saved tab state); tabs it doesn't list follow, in the
        // order they were added. Some sections are added after the state is loaded, so it's applied again each time.
        private List<string> _order = new List<string>();
        // the saved tab state's items ("meters", "-band"), so a section added later (a meter container's) starts on or off
        // as it was saved
        private string[] _stateItems = new string[0];
        private readonly Dictionary<string, int> _addedAt = new Dictionary<string, int>();
        private int _nextAdded;
        // tabs not here just now (a meter container not loaded yet, or one / the METERS meter placed on the screen or
        // popped out, GitHub #97): their saved state ("-ctr:x") and the tab they sat before, so they're saved, and come
        // back, in the same place
        private readonly List<KeyValuePair<string, string>> _absent = new List<KeyValuePair<string, string>>();
        private static string stateKey(string item) { return item.TrimStart('-'); }
        // dragging a tab chip to a new place: the chip pressed, where, and where it would go (index in _sections)
        private Section _pressed, _dragging;
        private Point _pressAt;
        private int _dropAt = -1;
        public event EventHandler TabsChanged;
        public Action<string, ContextMenuStrip> TabMenuExtra;       // the console's own items for a tab (a meter container's)
        // the tabs on one row: as many as fit, in their order, then a chip saying how many more ("+4"); clicking it, or
        // the chevron chip after the last tab when they're all showing, switches. Saved with the tab state.
        private bool _oneRow;
        private RectangleF _toggleRect;
        private int _hidden;
        private bool _hoverToggle;
        private const string OneRowToken = "!onerow";
        public const string ContainerKeyPrefix = "ctr:";        // a docked meter container's tab: "ctr:" + its ID

        public KainosColumn(Console console)
        {
            _console = console;
            Name = "kainosColumn";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = KainosUI.Surface;
            Viewport = new KainosViewport(this);
            Controls.Add(Viewport);
            _bar = new KainosScrollBar(this) { Visible = false };
            Controls.Add(_bar);
            Application.AddMessageFilter(new KainosWheelFilter(this));
        }

        // ---- scrolling: a scroll bar down the right-hand side when the sections don't all fit, and the mouse wheel
        // anywhere over the column scrolls it (hold Ctrl to use the wheel on a slider or list instead; GitHub #4) ----
        private readonly KainosScrollBar _bar;
        internal int ScrollPos { get { return _scroll; } }
        internal int ContentHeight { get { return _contentHeight; } }
        internal int ViewHeight { get { return Viewport.Height; } }

        // the scroll bar: straight there
        internal void ScrollTo(int pos)
        {
            stopGlide();
            int before = _scroll;
            _scroll = Math.Max(0, Math.Min(pos, Math.Max(0, _contentHeight - Viewport.Height)));
            _glideTo = _scroll;
            if (_scroll != before) arrange(false);
        }

        // the mouse wheel glides there: each notch (or a touchpad's smaller steps, in proportion) moves the target,
        // and the column eases toward it about 60 times a second, moving the sections without measuring them again
        private Timer _glide;
        private int _glideTo;
        // gliding, or the scroll bar's thumb being dragged: either way the sections move every frame, so the meter and the
        // other pinned panels are swapped for pictures while it lasts (dragging the thumb moved the real ones, and the
        // DirectX meter showed itself at its old and new places at once; GitHub #48)
        public bool Gliding { get { return (_glide != null && _glide.Enabled) || _thumbDrag; } }
        private bool _thumbDrag;

        internal void ThumbDrag(bool on)
        {
            if (on == _thumbDrag) return;
            if (on) { stopGlide(); GlideStarting?.Invoke(); _thumbDrag = true; }
            else { _thumbDrag = false; GlideEnded?.Invoke(); }
        }
        public event Action GlideEnded, GlideStarting;

        private void stopGlide()
        {
            if (_glide == null || !_glide.Enabled) return;
            _glide.Stop();
            if (!_thumbDrag) GlideEnded?.Invoke();
        }

        internal void ScrollBy(int delta)
        {
            int from = _glide != null && _glide.Enabled ? _glideTo : _scroll;
            int max = Math.Max(0, _contentHeight - Viewport.Height);
            _glideTo = Math.Max(0, Math.Min(max, from - (int)Math.Round(delta / 120.0 * KainosUI.S(80))));
            if (_glideTo == _scroll) return;
            if (_glide == null || !_glide.Enabled) GlideStarting?.Invoke();
            if (_glide == null)
            {
                _glide = new Timer { Interval = 15 };
                _glide.Tick += (s, e) =>
                {
                    int diff = _glideTo - _scroll;
                    if (diff == 0) { stopGlide(); return; }
                    int step = (int)Math.Round(diff * 0.35);
                    if (step == 0) step = Math.Sign(diff);
                    _scroll += step;
                    arrange(false);
                    if (_scroll == _glideTo) stopGlide();
                };
            }
            _glide.Start();
        }

        public void AddSection(string key, string title, Func<int, int> measure, Action<Rectangle> arrange, bool defaultOn = true)
        {
            bool on = _stateItems.Contains(key) || (!_stateItems.Contains("-" + key) && defaultOn);
            int ab = _absent.FindIndex(a => stateKey(a.Key) == key);
            if (ab >= 0) { on = !_absent[ab].Key.StartsWith("-"); _absent.RemoveAt(ab); }
            // a tab back after being away (a meter from the screen) keeps the number it was added with, for Reset the order
            int added;
            if (!_addedAt.TryGetValue(key, out added)) { added = _nextAdded++; _addedAt[key] = added; }
            _sections.Add(new Section { Key = key, Title = title, On = on, DefaultOn = defaultOn, Measure = measure, Arrange = arrange, Added = added });
            applyOrder();
            Invalidate();
        }

        public bool HasSection(string key) { return _sections.Exists(x => x.Key == key); }

        // list (of keys, or of state items: "-key") with the absent tabs put back before the tab each sat
        // before; the last first, so one that sat before another absent tab finds it there
        private List<string> withAbsent(List<string> list, bool stateItems)
        {
            for (int i = _absent.Count - 1; i >= 0; i--)
            {
                string item = stateItems ? _absent[i].Key : stateKey(_absent[i].Key);
                string key = stateKey(_absent[i].Key);
                if (list.Any(x => stateKey(x) == key)) continue;
                int at = _absent[i].Value == null ? -1 : list.FindIndex(x => stateKey(x) == _absent[i].Value);
                if (at < 0) list.Add(item); else list.Insert(at, item);
            }
            return list;
        }

        // a section whose place isn't in the saved order (it was away when the order was saved) to the first tab
        public void ToTopIfUnplaced(string key)
        {
            Section s = _sections.Find(x => x.Key == key);
            if (s == null || _order.Contains(key)) return;
            if (_order.Count == 0) _order = _sections.Select(x => x.Key).ToList();
            moveTab(s, 0);
        }

        // a section that's gone (a meter container deleted or floated); its place in the saved order is kept
        public void RemoveSection(string key)
        {
            Section s = _sections.Find(x => x.Key == key);
            if (s == null) return;
            int at = _sections.IndexOf(s);
            if (_order.Count == 0) _order = _sections.Select(x => x.Key).ToList();     // keeps its place while it's away
            _absent.RemoveAll(a => stateKey(a.Key) == key);
            _absent.Add(new KeyValuePair<string, string>((s.On ? "" : "-") + key, at + 1 < _sections.Count ? _sections[at + 1].Key : null));
            _sections.Remove(s);
            _heights.Remove(s);
            if (_hoverTab == s) _hoverTab = null;
            if (_pressed == s) _pressed = null;
            if (_dragging == s) { _dragging = null; _dropAt = -1; }
            Invalidate();
        }

        public void SetTitle(string key, string title)
        {
            Section s = _sections.Find(x => x.Key == key);
            if (s == null || s.Title == title) return;
            s.Title = title;
            Invalidate();
        }

        private void applyOrder()
        {
            List<Section> sorted = _sections.OrderBy(s => { int i = _order.IndexOf(s.Key); return i < 0 ? int.MaxValue : i; }).ThenBy(s => s.Added).ToList();
            _sections.Clear();
            _sections.AddRange(sorted);
        }

        // moves a tab to index (in the current order), remembers the order, and lets the console save it and lay out
        private void moveTab(Section s, int index)
        {
            int from = _sections.IndexOf(s);
            if (from < 0) return;
            index = Math.Max(0, Math.Min(_sections.Count, index));
            if (index == from || index == from + 1) return;
            _sections.RemoveAt(from);
            if (index > from) index--;
            _sections.Insert(index, s);
            _order = withAbsent(_sections.Select(x => x.Key).ToList(), false);
            Invalidate();
            TabsChanged?.Invoke(this, EventArgs.Empty);
        }

        private void resetOrder()
        {
            _order = new List<string>();
            applyOrder();
            Invalidate();
            TabsChanged?.Invoke(this, EventArgs.Empty);
        }

        public bool IsOn(string key) { Section s = _sections.Find(x => x.Key == key); return s != null && s.On; }

        // the tabs (key, title), and turning one on or off as a click on it would (the setup wizard)
        public IEnumerable<KeyValuePair<string, string>> TabList { get { return _sections.Select(x => new KeyValuePair<string, string>(x.Key, x.Title)).ToList(); } }
        public void SetOn(string key, bool on)
        {
            Section s = _sections.Find(x => x.Key == key);
            if (s == null || s.On == on) return;
            s.On = on;
            Invalidate();
            TabsChanged?.Invoke(this, EventArgs.Empty);
        }

        // "meters,band,-rx": tabs that are on, and "-" before the ones turned off, in the order they're shown; a tab
        // not listed (new in this version of Kainos) starts as its section says, after the others
        public string TabState
        {
            get
            {
                // a tab that isn't here just now keeps its saved state, in its place
                List<string> items = withAbsent(_sections.Select(s => (s.On ? "" : "-") + s.Key).ToList(), true);
                return string.Join(",", items.Concat(_oneRow ? new[] { OneRowToken } : new string[0]));
            }
            set
            {
                string[] items = (value ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                _oneRow = items.Contains(OneRowToken);
                items = items.Where(i => i != OneRowToken).ToArray();
                _stateItems = items;
                _absent.Clear();
                for (int i = 0; i < items.Length; i++)
                    if (!HasSection(stateKey(items[i])))
                        _absent.Add(new KeyValuePair<string, string>(items[i], i + 1 < items.Length ? stateKey(items[i + 1]) : null));
                foreach (Section s in _sections)
                    s.On = items.Contains(s.Key) || (!items.Contains("-" + s.Key) && s.DefaultOn);
                _order = items.Select(i => i.TrimStart('-')).ToList();
                applyOrder();
                Invalidate();
            }
        }

        private int tabBarHeight()
        {
            layoutTabs();
            float bottom = 0;
            foreach (Section s in _sections) bottom = Math.Max(bottom, s.TabRect.Bottom);
            bottom = Math.Max(bottom, _toggleRect.Bottom);
            return (int)bottom + KainosUI.S(8);
        }

        private void layoutTabs()
        {
            float pad = KainosUI.S(8), gap = KainosUI.S(4), h = KainosUI.S(24), x = pad, y = pad;
            using (Graphics g = CreateGraphics())
            using (Font f = tabFont())
            {
                float[] widths = _sections.Select(s => g.MeasureString(s.Title, f).Width + KainosUI.S(16)).ToArray();
                _hidden = 0;
                if (_oneRow)
                {
                    // as many as fit, leaving room for the "+N" chip if any are left over
                    float more = g.MeasureString("+" + _sections.Count + " \u25BE", f).Width + KainosUI.S(14);
                    bool all = widths.Sum() + gap * Math.Max(0, widths.Length - 1) + gap + KainosUI.S(30) <= Width - 2 * pad;
                    for (int i = 0; i < _sections.Count; i++)
                    {
                        float room = Width - pad - (all ? KainosUI.S(30) + gap : more + gap);
                        if (_hidden == 0 && (x + widths[i] <= room || x == pad))
                        {
                            _sections[i].TabRect = new RectangleF(x, y, widths[i], h);
                            x += widths[i] + gap;
                        }
                        else { _sections[i].TabRect = RectangleF.Empty; _hidden++; }
                    }
                    float tw = _hidden > 0 ? more : KainosUI.S(30);
                    _toggleRect = new RectangleF(x, y, tw, h);
                    return;
                }
                for (int i = 0; i < _sections.Count; i++)
                {
                    float w = widths[i];
                    if (x + w > Width - pad && x > pad) { x = pad; y += h + gap; }
                    _sections[i].TabRect = new RectangleF(x, y, w, h);
                    x += w + gap;
                }
                // the chevron that puts them on one row, after the last tab
                float cw = KainosUI.S(30);
                if (x + cw > Width - pad && x > pad) { x = pad; y += h + gap; }
                _toggleRect = new RectangleF(x, y, cw, h);
            }
        }

        public bool TabsOnOneRow
        {
            get { return _oneRow; }
            set
            {
                if (_oneRow == value) return;
                _oneRow = value;
                Invalidate();
                TabsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private static Font tabFont() { return new Font("Segoe UI", Math.Max(8f, KainosUI.S(10)), FontStyle.Bold, GraphicsUnit.Pixel); }

        // lays out the panels of the tabs that are on (called by the console after it places the column)
        // the sections' heights from the last full layout, for moving them while scrolling
        private readonly Dictionary<Section, int> _heights = new Dictionary<Section, int>();
        private Size _heightsFor = Size.Empty;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hWnd, IntPtr rect, IntPtr region, uint flags);

        public void ArrangeSections() { arrange(true); }

        private void arrange(bool remeasure)
        {
            // scrolling: the same sections at the same sizes, moved; drawn once when they're all in place
            if (!remeasure && _heightsFor == Size && _sections.All(x => !x.On || _heights.ContainsKey(x)) && Viewport.IsHandleCreated)
            {
                int pad0 = KainosUI.S(8), header0 = KainosUI.S(24), gap0 = KainosUI.S(10);
                int w0 = Viewport.Width - pad0 * 2;
                _scroll = Math.Max(0, Math.Min(_scroll, _contentHeight - Viewport.Height));
                SendMessage(Viewport.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);         // WM_SETREDRAW off
                try
                {
                    int y0 = -_scroll;
                    foreach (Section x in _sections)
                    {
                        if (!x.On) continue;
                        int h = _heights[x];
                        x.HeaderRect = new Rectangle(pad0, y0, w0, header0);
                        try { x.Arrange(new Rectangle(pad0, y0 + header0, w0, h)); } catch (Exception ex) { logSection(x, "arrange", ex); }
                        y0 += header0 + h + gap0;
                    }
                }
                finally { SendMessage(Viewport.Handle, 0x000B, (IntPtr)1, IntPtr.Zero); }
                // erase and repaint the viewport and everything in it, now (a plain repaint left the old pixels behind)
                RedrawWindow(Viewport.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100);   // INVALIDATE | ERASE | ALLCHILDREN | UPDATENOW
                _bar.Refresh();
                return;
            }

            int top = tabBarHeight();
            int viewH = Math.Max(0, Height - top), barW = KainosUI.S(16);
            int pad = KainosUI.S(8), header = KainosUI.S(24), gap = KainosUI.S(10);
            // one section failing must not blank the rest of the column (issue #1): it's measured as empty and logged
            Dictionary<Section, int> heights = new Dictionary<Section, int>();
            Func<int, int> measureAll = width =>
            {
                heights.Clear();
                int sum = 0;
                foreach (Section s in _sections)
                {
                    if (!s.On) continue;
                    int h = 0;
                    try { h = Math.Max(0, s.Measure(width)); } catch (Exception ex) { logSection(s, "measure", ex); }
                    heights[s] = h;
                    sum += header + h + gap;
                }
                return sum;
            };
            int viewW = Width - 1;
            int total = measureAll(viewW - pad * 2);
            bool scrolls = total > viewH;
            if (scrolls) { viewW -= barW; total = measureAll(viewW - pad * 2); }      // room for the scroll bar
            int w = viewW - pad * 2;
            Viewport.SetBounds(1, top, viewW, viewH);
            _bar.SetBounds(1 + viewW, top, Width - 1 - viewW, viewH);
            if (_bar.Visible != scrolls) _bar.Visible = scrolls;
            _contentHeight = total;
            _scroll = Math.Max(0, Math.Min(_scroll, total - Viewport.Height));
            _heights.Clear();
            foreach (KeyValuePair<Section, int> kv in heights) _heights[kv.Key] = kv.Value;
            _heightsFor = Size;
            int y = -_scroll;
            foreach (Section s in _sections)
            {
                if (!s.On)
                {
                    s.HeaderRect = Rectangle.Empty;
                    try { s.Arrange(new Rectangle(pad, -30000, w, 0)); } catch (Exception ex) { logSection(s, "hide", ex); }
                    continue;
                }
                int h = heights[s];
                s.HeaderRect = new Rectangle(pad, y, w, header);
                try { s.Arrange(new Rectangle(pad, y + header, w, h)); } catch (Exception ex) { logSection(s, "arrange", ex); }
                y += header + h + gap;
            }
            Invalidate();
            Viewport.Invalidate();
            _bar.Invalidate();
        }

        private static readonly HashSet<string> _logged = new HashSet<string>();
        private static void logSection(Section s, string what, Exception ex)
        {
            string key = s.Key + what + ex.GetType().Name;
            if (!_logged.Add(key)) return;           // once each
            try
            {
                string path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenHPSDR", "Kainos-x64", "KainosErrors.txt");
                System.IO.File.AppendAllText(path, DateTime.Now.ToString("u") + "  column " + s.Key + " " + what + ": " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }


        internal void PaintHeaders(Graphics g)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (Font f = new Font("Segoe UI", Math.Max(8f, KainosUI.S(11)), FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush b = new SolidBrush(KainosUI.Ice))
            using (Pen line = new Pen(KainosUI.Line))
            using (Brush dim = new SolidBrush(KainosUI.Faint))
            {
                foreach (Section s in _sections)
                {
                    if (!s.On || s.HeaderRect.IsEmpty) continue;
                    g.DrawString(s.Title, f, s == _hDragging ? dim : b, s.HeaderRect.Left, s.HeaderRect.Top + KainosUI.S(5));
                    g.DrawLine(line, s.HeaderRect.Left, s.HeaderRect.Bottom - 3, s.HeaderRect.Right, s.HeaderRect.Bottom - 3);
                }
                if (_hDragging != null && _hDropAt >= 0)
                    using (Pen p = new Pen(KainosUI.GoldHi, Math.Max(2f, KainosUI.S(2))))
                        g.DrawLine(p, KainosUI.S(8), _hDropY, Viewport.Width - KainosUI.S(8), _hDropY);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (KainosWheelFilter.ColumnScrolls()) ScrollBy(e.Delta); if (e is HandledMouseEventArgs) ((HandledMouseEventArgs)e).Handled = true; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_pressed != null && e.Button == MouseButtons.Left)
            {
                if (_dragging == null && (Math.Abs(e.X - _pressAt.X) > KainosUI.S(6) || Math.Abs(e.Y - _pressAt.Y) > KainosUI.S(6)))
                {
                    _dragging = _pressed;
                    Cursor = Cursors.SizeAll;
                }
                if (_dragging != null)
                {
                    int at = dropIndex(e.Location);
                    if (at != _dropAt) { _dropAt = at; Invalidate(); }
                    return;
                }
            }
            Section h = _sections.Find(s => s.TabRect.Contains(e.Location));
            bool ht = _toggleRect.Contains(e.Location);
            if (h != _hoverTab || ht != _hoverToggle) { _hoverTab = h; _hoverToggle = ht; Cursor = h != null || ht ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        // where a dragged chip would go: before the chip under the pointer (after it, past its middle), or at the
        // end of the row it's on
        private int dropIndex(Point p)
        {
            float h = _sections.Count > 0 ? _sections[0].TabRect.Height : 0;
            for (int i = 0; i < _sections.Count; i++)
            {
                RectangleF r = _sections[i].TabRect;
                if (r.IsEmpty) continue;                // hidden (the tabs on one row)
                if (p.Y < r.Top - KainosUI.S(4) || p.Y > r.Bottom + KainosUI.S(4)) continue;
                if (p.X < r.Left + r.Width / 2) return i;
                bool lastOnRow = i == _sections.Count - 1 || _sections[i + 1].TabRect.IsEmpty || _sections[i + 1].TabRect.Top > r.Top;
                if (lastOnRow) return i + 1;
            }
            return p.Y < (_sections.Count > 0 ? _sections[0].TabRect.Top : 0) ? 0 : _sections.Count;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Section pressed = _pressed, dragged = _dragging;
            int at = _dropAt;
            _pressed = _dragging = null;
            _dropAt = -1;
            Cursor = Cursors.Default;
            if (e.Button != MouseButtons.Left || pressed == null) return;
            if (dragged != null) { if (at >= 0) moveTab(dragged, at); Invalidate(); return; }
            if (!pressed.TabRect.Contains(e.Location)) return;
            pressed.On = !pressed.On;                  // a click: open or close the tab
            TabsChanged?.Invoke(this, EventArgs.Empty);
        }

        // ---- dragging a section by its title in the column (the viewport passes its mouse here) ----
        private Section _hPressed, _hDragging;
        private Point _hPressAt;
        private int _hDropAt = -1, _hDropY;

        private Section headerAt(Point p) { return _sections.Find(s => s.On && !s.HeaderRect.IsEmpty && s.HeaderRect.Contains(p)); }

        internal bool OverHeader(Point p) { return headerAt(p) != null; }
        internal bool HeaderBusy { get { return _hPressed != null; } }

        internal void HeaderDown(Point p, MouseButtons b)
        {
            Section s = headerAt(p);
            if (s == null) return;
            if (b == MouseButtons.Right) { tabMenu(s, PointToClient(Viewport.PointToScreen(p))); return; }
            if (b != MouseButtons.Left) return;
            _hPressed = s;
            _hPressAt = p;
            _hDragging = null;
        }

        internal void HeaderMove(Point p, MouseButtons b)
        {
            if (_hPressed == null || b != MouseButtons.Left) return;
            if (_hDragging == null && Math.Abs(p.Y - _hPressAt.Y) + Math.Abs(p.X - _hPressAt.X) > KainosUI.S(6)) _hDragging = _hPressed;
            if (_hDragging == null) return;
            // before the first open section whose title is below the pointer, or after the last
            List<Section> open = _sections.Where(s => s.On && !s.HeaderRect.IsEmpty).ToList();
            Section before = open.FirstOrDefault(s => s.HeaderRect.Top + s.HeaderRect.Height / 2 > p.Y);
            int at = before != null ? _sections.IndexOf(before) : _sections.Count;
            int y = before != null ? before.HeaderRect.Top - KainosUI.S(4) : _contentHeight - _scroll - KainosUI.S(4);
            if (at != _hDropAt || y != _hDropY) { _hDropAt = at; _hDropY = y; Viewport.Invalidate(); }
        }

        internal void HeaderUp(Point p, MouseButtons b)
        {
            Section dragged = _hDragging;
            int at = _hDropAt;
            _hPressed = _hDragging = null;
            _hDropAt = -1;
            Viewport.Invalidate();
            if (dragged != null && at >= 0) moveTab(dragged, at);
        }

        private void tabMenu(Section s, Point at)
        {
            ContextMenuStrip menu = new ContextMenuStrip { Renderer = new KainosToolStripRenderer(), BackColor = KainosUI.Raised, ForeColor = KainosUI.Text, ShowImageMargin = false };
            int i = _sections.IndexOf(s);
            Action<string, bool, Action> add = (text, enabled, act) =>
            {
                ToolStripMenuItem item = new ToolStripMenuItem(text) { Enabled = enabled, ForeColor = KainosUI.Text };
                item.Click += (o, a) => act();
                menu.Items.Add(item);
            };
            add("Move up", i > 0, () => moveTab(s, i - 1));
            add("Move down", i < _sections.Count - 1, () => moveTab(s, i + 2));
            add("Move to the top", i > 0, () => moveTab(s, 0));
            add("Move to the bottom", i < _sections.Count - 1, () => moveTab(s, _sections.Count));
            menu.Items.Add(new ToolStripSeparator());
            add("Reset the order", _order.Count > 0, resetOrder);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem one = new ToolStripMenuItem("Tabs on one row") { Checked = _oneRow, ForeColor = KainosUI.Text };
            one.Click += (o, a) => TabsOnOneRow = !_oneRow;
            menu.Items.Add(one);
            TabMenuExtra?.Invoke(s.Key, menu);
            menu.Closed += (o, a) => BeginInvoke(new Action(menu.Dispose));
            menu.Show(this, at);
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverTab = null; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (_toggleRect.Contains(e.Location) && e.Button == MouseButtons.Left) { TabsOnOneRow = !_oneRow; return; }
            Section s = _sections.Find(x => x.TabRect.Contains(e.Location));
            if (s == null) return;
            if (e.Button == MouseButtons.Right) { tabMenu(s, e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            _pressed = s;                               // a click (on release) or the start of a drag
            _pressAt = e.Location;
            _dragging = null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (Pen p = new Pen(KainosUI.Line)) g.DrawLine(p, 0, 0, 0, Height);
            int top = tabBarHeight();
            using (Font f = tabFont())
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                foreach (Section s in _sections)
                {
                    if (s.TabRect.IsEmpty) continue;        // hidden (the tabs on one row)
                    Color border = s.On ? KainosUI.Gold : KainosUI.Line, fore = s.On ? KainosUI.GoldHi : (s == _hoverTab ? KainosUI.Dim : KainosUI.Faint);
                    using (System.Drawing.Drawing2D.GraphicsPath path = KainosUI.RoundedRect(s.TabRect, s.TabRect.Height / 2f))
                    {
                        if (s.On) using (Brush b = new SolidBrush(KainosUI.Selected)) g.FillPath(b, path);
                        using (Pen p = new Pen(border)) g.DrawPath(p, path);
                    }
                    using (Brush b = new SolidBrush(s == _dragging ? KainosUI.Faint : fore)) g.DrawString(s.Title, f, b, s.TabRect, sf);
                }
                if (!_toggleRect.IsEmpty)
                {
                    // "+4 \u25BE" (more hidden: click to show them all), "\u25BE" on one row with none hidden, "\u25B4" all showing
                    string t = _oneRow ? (_hidden > 0 ? "+" + _hidden + " \u25BE" : "\u25BE") : "\u25B4";
                    bool lit = _oneRow && _sections.Any(x => x.On && x.TabRect.IsEmpty);      // an open tab is among the hidden
                    using (System.Drawing.Drawing2D.GraphicsPath path = KainosUI.RoundedRect(_toggleRect, _toggleRect.Height / 2f))
                    {
                        if (_hoverToggle) using (Brush b = new SolidBrush(KainosUI.Selected)) g.FillPath(b, path);
                        using (Pen p = new Pen(lit ? KainosUI.Gold : KainosUI.Line)) g.DrawPath(p, path);
                    }
                    using (Brush b = new SolidBrush(lit ? KainosUI.GoldHi : _hoverToggle ? KainosUI.Text : KainosUI.Dim)) g.DrawString(t, f, b, _toggleRect, sf);
                }
                if (_dragging != null && _dropAt >= 0 && _sections.Count > 0)
                {
                    // after the chip before the gap when the gap ends a row, otherwise before the chip after it
                    bool after = _dropAt > 0 && (_dropAt == _sections.Count || _sections[_dropAt].TabRect.IsEmpty || _sections[_dropAt].TabRect.Top > _sections[_dropAt - 1].TabRect.Top);
                    RectangleF r = after ? _sections[_dropAt - 1].TabRect : _sections[_dropAt].TabRect;
                    float x = after ? r.Right + KainosUI.S(2) : r.Left - KainosUI.S(2);
                    using (Pen p = new Pen(KainosUI.GoldHi, Math.Max(2f, KainosUI.S(2)))) g.DrawLine(p, x, r.Top - 1, x, r.Bottom + 1);
                }
            }
            using (Pen p = new Pen(KainosUI.Line)) g.DrawLine(p, 0, top - 1, Width, top - 1);
        }
    }

    // The column's scroll bar, in the Kainos colours: drag the thumb, or click above or below it to move a page
    internal class KainosScrollBar : Control
    {
        private readonly KainosColumn _column;
        private bool _hover, _dragging;
        private int _dragFrom, _scrollFrom;

        public KainosScrollBar(KainosColumn column)
        {
            _column = column;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = KainosUI.Surface;
        }

        private RectangleF thumb
        {
            get
            {
                int content = Math.Max(1, _column.ContentHeight), view = _column.ViewHeight;
                float pad = KainosUI.S(3);
                float track = Height - pad * 2;
                float h = Math.Max(KainosUI.S(30), track * Math.Min(1f, view / (float)content));
                float range = Math.Max(1, content - view);
                float y = pad + (track - h) * Math.Min(1f, _column.ScrollPos / range);
                return new RectangleF(pad, y, Width - pad * 2, h);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (Brush track = new SolidBrush(KainosUI.Bg)) g.FillRectangle(track, 0, 0, Width, Height);
            RectangleF t = thumb;
            using (System.Drawing.Drawing2D.GraphicsPath path = KainosUI.RoundedRect(t, t.Width / 2f))
            using (Brush b = new SolidBrush(_dragging ? KainosUI.Gold : _hover ? KainosUI.Dim : KainosUI.Line))
                g.FillPath(b, path);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            RectangleF t = thumb;
            if (e.Y >= t.Top && e.Y <= t.Bottom) { _dragging = true; _dragFrom = e.Y; _scrollFrom = _column.ScrollPos; Capture = true; _column.ThumbDrag(true); }
            else _column.ScrollTo(_column.ScrollPos + (e.Y < t.Top ? -1 : 1) * (int)(_column.ViewHeight * 0.9));
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            float track = Height - KainosUI.S(6) - thumb.Height;
            if (track <= 0) return;
            float perPixel = Math.Max(0, _column.ContentHeight - _column.ViewHeight) / track;
            _column.ScrollTo(_scrollFrom + (int)((e.Y - _dragFrom) * perPixel));
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
            Capture = false;
            _column.ThumbDrag(false);
            Invalidate();
        }

        // the mouse let go somewhere we didn't hear about (another window took it): the drag is over
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture) return;
            _dragging = false;
            _column.ThumbDrag(false);
            Invalidate();
        }
    }

    // The mouse wheel over the right-hand column scrolls the column, whatever is under the pointer; with Ctrl held it
    // goes to the slider or list under the pointer as usual (GitHub #4). Or the other way round (Setup > Appearance >
    // Kainos > Mouse wheel; genmce on #4): the wheel goes to a slider, list, drop-down or number under the pointer and
    // scrolls the column anywhere else, and Ctrl+wheel always scrolls the column.
    internal partial class KainosWheelFilter : IMessageFilter
    {
        public static bool AdjustFirst;
        private readonly KainosColumn _column;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point p);

        public KainosWheelFilter(KainosColumn column) { _column = column; }

        public bool PreFilterMessage(ref Message m)
        {
            const int WM_MOUSEWHEEL = 0x020A;
            if (m.Msg != WM_MOUSEWHEEL || !_column.Visible || _column.IsDisposed) return false;
            bool ctrl = (Control.ModifierKeys & Keys.Control) != 0;
            if (ctrl && !AdjustFirst) return false;
            // over the column's area of the main window: the column itself, or a Thetis panel Kainos places over it
            // (the TX tab's phone panel, the VFO SYNC panel ...), which isn't the column's child
            Point at = Cursor.Position;
            if (!_column.RectangleToScreen(_column.ClientRectangle).Contains(at)) return false;
            Control c = Control.FromChildHandle(WindowFromPoint(at));
            if (c == null || c.FindForm() != _column.FindForm()) return false;      // another window over it (a flag, a menu)
            if (AdjustFirst && !ctrl && usesWheel(c)) return false;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xffff);
            _column.ScrollBy(delta);
            return true;
        }
    }

    partial class KainosWheelFilter
    {
        // A wheel turn that reaches the column's own area after the control under the pointer had it (Windows passes a
        // wheel message a control leaves unhandled up to its parent, and the sliders leave it): the column scrolls
        // only if the filter above would have scrolled it, so Ctrl+wheel on a slider (or the wheel, with "adjust
        // first") moves the slider and not the column as well (GitHub #32)
        internal static bool ColumnScrolls()
        {
            bool ctrl = (Control.ModifierKeys & Keys.Control) != 0;
            bool adjust = ctrl != AdjustFirst;          // Ctrl adjusts, or (adjust first) the wheel alone does
            return !(adjust && usesWheel(Control.FromChildHandle(WindowFromPoint(Cursor.Position))));
        }

        // a control (or the control it's part of, like a number box's text) that does something with the wheel
        private static bool usesWheel(Control c)
        {
            for (; c != null; c = c.Parent)
                if (c is PrettyTrackBar || c is TrackBar || c is KainosSlider || c is KainosUpDown || c is UpDownBase || c is ComboBox
                    || c is ListBox || c is KainosKiwiList || c is KainosSpotList || c is KainosMemoryList || c is KainosFlagView)
                    return true;
                else if (c is KainosColumn) return false;
            return false;
        }
    }

    // the scrolling area under the tab bar; it clips the controls the column has moved in
    internal class KainosViewport : Panel
    {
        private readonly KainosColumn _column;

        public KainosViewport(KainosColumn column)
        {
            _column = column;
            Name = "kainosViewport";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = KainosUI.Surface;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            _column.PaintHeaders(e.Graphics);
        }

        // a section's title can be dragged to move the section (or right-clicked for the tab menu)
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _column.HeaderDown(e.Location, e.Button); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _column.HeaderUp(e.Location, e.Button); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _column.HeaderMove(e.Location, e.Button);
            Cursor = _column.HeaderBusy ? Cursors.SizeNS : _column.OverHeader(e.Location) ? Cursors.SizeAll : Cursors.Default;
        }

        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (KainosWheelFilter.ColumnScrolls()) _column.ScrollBy(e.Delta); if (e is HandledMouseEventArgs) ((HandledMouseEventArgs)e).Handled = true; }
    }

    // A drop-down bound to a set of Thetis buttons (band, mode or filter): it shows its caption and the button
    // that is on; a click lists the buttons (the one that is on ticked) and choosing one is a real click on it. A
    // right click is a right click on the button that is on (the filter's opens Thetis's filter editor).
    internal class KainosDropDown : Control
    {
        public static int PreferredHeight { get { return KainosUI.S(30); } }

        private readonly string _caption;
        private readonly KainosUI.Tone _tone;
        private List<ButtonBase> _targets = new List<ButtonBase>();
        private readonly Func<ComboBox> _comboSource;   // or bound to a Thetis combo box (display mode, PA profile)
        private ComboBox _comboHooked;
        private ComboBox _combo
        {
            get
            {
                if (_comboSource == null) return null;
                ComboBox c = _comboSource();
                if (c != null && c != _comboHooked)
                {
                    _comboHooked = c;
                    c.SelectedIndexChanged += changed;
                    c.EnabledChanged += changed;
                    c.TextChanged += changed;
                }
                return c;
            }
        }
        private bool _isCombo { get { return _comboSource != null; } }
        private bool _hover, _open;
        private static readonly System.Reflection.MethodInfo _onClick = typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.MethodInfo _onMouseDown = typeof(Control).GetMethod("OnMouseDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.MethodInfo _onMouseUp = typeof(Control).GetMethod("OnMouseUp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        public Action BeforeOpen;       // e.g. the band list: which grid (HF, VHF, GEN) is current

        public KainosDropDown(string caption, KainosUI.Tone tone)
        {
            _caption = caption;
            _tone = tone;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = KainosUI.Surface;
            Cursor = Cursors.Hand;
        }

        public KainosDropDown(ComboBox combo) : this(() => combo, null) { }

        public KainosDropDown(Func<ComboBox> combo, string caption) : this(caption, KainosUI.Tone.Ice)
        {
            _comboSource = combo;
            ComboBox c = _combo;        // hooks it now if it's there
        }

        public void SetTargets(IEnumerable<ButtonBase> targets)
        {
            foreach (ButtonBase t in _targets) { t.TextChanged -= changed; t.VisibleChanged -= changed; if (t is RadioButton) ((RadioButton)t).CheckedChanged -= changed; }
            _targets = targets.ToList();
            foreach (ButtonBase t in _targets) { t.TextChanged += changed; t.VisibleChanged += changed; if (t is RadioButton) ((RadioButton)t).CheckedChanged += changed; }
            Invalidate();
        }

        private void changed(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) BeginInvoke(new Action(Invalidate)); else Invalidate();
        }

        private static string label(ButtonBase b) { return b.Text.Replace("&&", "&"); }
        private IEnumerable<ButtonBase> shown { get { return _targets.Where(t => KainosUI.OwnVisible(t) && label(t).Length > 0); } }
        private ButtonBase current { get { return shown.FirstOrDefault(t => t is RadioButton && ((RadioButton)t).Checked); } }
        private string currentText
        {
            get
            {
                if (_isCombo) { ComboBox cb = _combo; return cb != null && cb.Text.Length > 0 ? cb.Text : null; }
                ButtonBase c = current;
                return c != null ? label(c) : null;
            }
        }

        // the most UI scale it's drawn at (0: no limit); the bar under the panadapter stops at KainosUI.BarMaxScale
        public float MaxScale;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (KainosUI.Capped(MaxScale)) paintDropDown(e.Graphics);
        }

        private void paintDropDown(Graphics g)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color accent = _tone == KainosUI.Tone.Gold ? KainosUI.Gold : KainosUI.Ice;
            using (System.Drawing.Drawing2D.GraphicsPath path = KainosUI.RoundedRect(r, KainosUI.S(4)))
            {
                using (Brush b = new SolidBrush(_open ? KainosUI.Selected : KainosUI.Raised)) g.FillPath(b, path);
                using (Pen p = new Pen(_hover || _open ? accent : KainosUI.Line)) g.DrawPath(p, path);
            }
            float pad = KainosUI.S(7);
            bool caption = _caption != null && Height >= KainosUI.S(28);
            if (caption)
                using (Font cap = new Font("Segoe UI", Math.Max(7f, KainosUI.S(9)), FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush b = new SolidBrush(KainosUI.Faint))
                    g.DrawString(_caption, cap, b, pad - 2, KainosUI.S(1));
            string value = currentText;
            using (Font f = new Font("Segoe UI", Math.Max(9f, KainosUI.S(caption ? 13 : 12)), FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush b = new SolidBrush(value != null ? accent : KainosUI.Faint))
            using (StringFormat sf = new StringFormat { LineAlignment = caption ? StringAlignment.Far : StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(value ?? "-", f, b, new RectangleF(pad - 2, 0, Width - pad - KainosUI.S(16), Height - (caption ? KainosUI.S(2) : 0)), sf);
            // the chevron
            float cx = Width - KainosUI.S(11), cy = Height / 2f + (caption ? KainosUI.S(3) : KainosUI.S(1)), cw = KainosUI.S(4);
            using (Pen p = new Pen(KainosUI.Dim, Math.Max(1f, KainosUI.S(1.5f))))
                g.DrawLines(p, new[] { new PointF(cx - cw, cy - cw / 2), new PointF(cx, cy + cw / 2), new PointF(cx + cw, cy - cw / 2) });
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right && !_isCombo)
            {
                ButtonBase c = current;
                if (c == null || !c.Enabled) return;
                if (KainosUI.RightClick != null && KainosUI.RightClick(c)) return;
                MouseEventArgs m = new MouseEventArgs(MouseButtons.Right, 1, 1, 1, 0);
                _onMouseDown.Invoke(c, new object[] { m });
                _onMouseUp.Invoke(c, new object[] { m });
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            BeforeOpen?.Invoke();
            ContextMenuStrip menu = new ContextMenuStrip
            {
                Renderer = new KainosToolStripRenderer(),
                BackColor = KainosUI.Raised,
                ForeColor = KainosUI.Text,
                ShowImageMargin = false,
                ShowCheckMargin = true,
                Font = new Font("Segoe UI", Math.Max(9f, KainosUI.S(13)), FontStyle.Regular, GraphicsUnit.Pixel),
                MinimumSize = new Size(Width, 0),
            };
            ComboBox combo = _combo;
            if (combo != null && combo.Enabled)
                for (int i = 0; i < combo.Items.Count; i++)
                {
                    int index = i;
                    string text = combo.GetItemText(combo.Items[i]);
                    ToolStripMenuItem item = new ToolStripMenuItem(text) { Checked = i == combo.SelectedIndex || (combo.SelectedIndex < 0 && text == combo.Text), ForeColor = KainosUI.Text };
                    item.Click += (s, a) => { if (combo.SelectedIndex != index) combo.SelectedIndex = index; };
                    menu.Items.Add(item);
                }
            foreach (ButtonBase t in shown)
            {
                ButtonBase target = t;
                ToolStripMenuItem item = new ToolStripMenuItem(label(t))
                {
                    Checked = t is RadioButton && ((RadioButton)t).Checked,
                    Enabled = t.Enabled,
                    ForeColor = KainosUI.Text,
                };
                item.Click += (s, a) => KainosUI.Press(target);
                menu.Items.Add(item);
            }
            menu.Closed += (s, a) => { _open = false; Invalidate(); BeginInvoke(new Action(menu.Dispose)); };
            _open = true;
            Invalidate();
            if (menu.Items.Count == 0) { _open = false; menu.Dispose(); return; }
            menu.Show(this, new Point(0, Height));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            // let the column scroll
            base.OnMouseWheel(e);
            KainosViewport v = Parent as KainosViewport;
            if (v != null) typeof(Control).GetMethod("OnMouseWheel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(v, new object[] { e });
        }
    }

    // A grid of Kainos-drawn buttons bound to Thetis buttons (radio buttons, check boxes or plain buttons): a click
    // is a real click on the Thetis button, a right click its right click, and each shows the Thetis button's text,
    // state and enabled / visible state
    internal class KainosButtonGrid : Control
    {
        private class Cell { public ButtonBase Target; public RectangleF Rect; }

        // the text to show for a button (default: the Thetis button's own text)
        public Func<ButtonBase, string> LabelFor = b => b.Text.Replace("&&", "&");

        private readonly int _columns;
        private readonly KainosUI.Tone _tone;
        private List<Cell> _cells = new List<Cell>();
        private Cell _hover;

        private static readonly System.Reflection.MethodInfo _onClick = typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.MethodInfo _onMouseDown = typeof(Control).GetMethod("OnMouseDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.MethodInfo _onMouseUp = typeof(Control).GetMethod("OnMouseUp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        public KainosButtonGrid(int columns, KainosUI.Tone tone)
        {
            _columns = columns;
            _tone = tone;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = KainosUI.Surface;
        }

        public void SetTargets(IEnumerable<ButtonBase> targets)
        {
            foreach (Cell c in _cells) unhook(c.Target);
            _cells = targets.Select(t => new Cell { Target = t }).ToList();
            foreach (Cell c in _cells) hook(c.Target);
            Invalidate();
        }

        private void hook(ButtonBase t)
        {
            t.TextChanged += changed; t.EnabledChanged += changed; t.VisibleChanged += changed;
            if (t is RadioButton) ((RadioButton)t).CheckedChanged += changed;
            if (t is CheckBox) ((CheckBox)t).CheckedChanged += changed;
        }

        private void unhook(ButtonBase t)
        {
            t.TextChanged -= changed; t.EnabledChanged -= changed; t.VisibleChanged -= changed;
            if (t is RadioButton) ((RadioButton)t).CheckedChanged -= changed;
            if (t is CheckBox) ((CheckBox)t).CheckedChanged -= changed;
        }

        private void changed(object sender, EventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) BeginInvoke(new Action(Invalidate)); else Invalidate();
        }

        // a Thetis button counts as shown unless it was hidden itself (its panel is collapsed, not hidden)
        // the button's own Visible (Thetis's Legacy Items can hide the whole mode / filter panel; GitHub issue #6)
        private bool shown(ButtonBase t) { return KainosUI.OwnVisible(t) && LabelFor(t).Length > 0; }

        private List<Cell> shownCells() { return _cells.Where(c => shown(c.Target)).ToList(); }

        public int PreferredHeight(int width)
        {
            int rows = (shownCells().Count + _columns - 1) / _columns;
            return rows == 0 ? 0 : rows * KainosUI.S(26) + (rows - 1) * KainosUI.S(4);
        }

        private static bool isOn(ButtonBase t)
        {
            RadioButton r = t as RadioButton;
            if (r != null) return r.Checked;
            CheckBox c = t as CheckBox;
            return c != null && c.Checked;
        }

        // the most UI scale it's drawn at (0: no limit); the bar under the panadapter stops at KainosUI.BarMaxScale
        public float MaxScale;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (KainosUI.Capped(MaxScale)) paintGrid(e);
        }

        private void paintGrid(PaintEventArgs e)
        {
            List<Cell> cells = shownCells();
            float gap = KainosUI.S(4), h = Math.Min(KainosUI.S(26), Height), w = (Width - gap * (_columns - 1)) / (float)_columns;
            foreach (Cell c in _cells) c.Rect = RectangleF.Empty;
            for (int i = 0; i < cells.Count; i++)
            {
                Cell c = cells[i];
                c.Rect = new RectangleF((i % _columns) * (w + gap), (i / _columns) * (h + gap), w, h);
                // the label no taller than the button allows: one laid over a Thetis button (the info bar's Blobs / Peak)
                // keeps Thetis's height while the UI scale grows (GitHub #27)
                KainosUI.DrawButton(e.Graphics, c.Rect, LabelFor(c.Target), isOn(c.Target), c.Target.Enabled, c == _hover, _tone, Math.Min(Math.Max(9f, KainosUI.S(12)), Math.Max(7f, h * 0.6f)));
            }
        }

        private Cell hit(Point p) { return _cells.Find(c => !c.Rect.IsEmpty && c.Rect.Contains(p)); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cell h = hit(e.Location);
            if (h != _hover) { _hover = h; Cursor = h != null ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = null; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Cell c = hit(e.Location);
            if (c == null || !c.Target.Enabled) return;
            if (e.Button == MouseButtons.Left) KainosUI.Press(c.Target);
            else if (e.Button == MouseButtons.Right && !(KainosUI.RightClick != null && KainosUI.RightClick(c.Target)))
            {
                MouseEventArgs m = new MouseEventArgs(MouseButtons.Right, 1, 1, 1, 0);
                _onMouseDown.Invoke(c.Target, new object[] { m });
                _onMouseUp.Invoke(c.Target, new object[] { m });
            }
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            // let the column scroll
            base.OnMouseWheel(e);
            KainosViewport v = Parent as KainosViewport;
            if (v != null) typeof(Control).GetMethod("OnMouseWheel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(v, new object[] { e });
        }
    }
}
