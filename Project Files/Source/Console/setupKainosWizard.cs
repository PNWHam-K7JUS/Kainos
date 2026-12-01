/*  setupKainosWizard.cs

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
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Thetis
{
    // The setup wizard's side of Setup: its own two settings (whether it has run, and the country / licence class),
    // the button to run it again, and reading and applying its answers through Setup's own controls, so Thetis's
    // handlers (the N2ADR preset's filter pins, the I/O board, the PA) run exactly as if the boxes were clicked.
    public partial class Setup
    {
        private TextBoxTS txtKainosWizard, txtKainosLicence;
        private CheckBoxTS chkKainosModelChecked;       // the one-time radio model check has run (KainosCheckRadioModel)
        private CheckBoxTS chkKainosVacMuteChecked;     // the one-time "mute will mute VAC" switch-on has run (KainosCheckVacMute)
        // light mode (consoleKainosSupport.cs): the box, and the frame rate and 3D it replaced; the update check's
        // "last=yyyy-mm-dd;skip=version"
        private CheckBoxTS chkKainosLightMode;
        private CheckBoxTS chkKainosBrightText;
        private CheckBoxTS chkKainosFahrenheit;          // the HL2's temperature in the status bar in °F (GitHub #28)

        internal bool KainosFahrenheit
        {
            get { return chkKainosFahrenheit != null && chkKainosFahrenheit.Checked; }
            set { if (chkKainosFahrenheit != null) chkKainosFahrenheit.Checked = value; }
        }
        private TextBoxTS txtKainosLightSaved, txtKainosUpdate;

        // called from the Kainos appearance page's setup (setupKainosUI.cs)
        private void addKainosWizardControls(TabPage page)
        {
            txtKainosWizard = new TextBoxTS { Name = "txtKainosWizard", Visible = false, Text = "" };       // "", "done", "later", "skipped"
            txtKainosLicence = new TextBoxTS { Name = "txtKainosLicence", Visible = false, Text = "" };     // country|licence class
            page.Controls.Add(txtKainosWizard);
            page.Controls.Add(txtKainosLicence);
            chkKainosModelChecked = new CheckBoxTS { Name = "chkKainosModelChecked", Visible = false, Checked = false };
            page.Controls.Add(chkKainosModelChecked);
            chkKainosVacMuteChecked = new CheckBoxTS { Name = "chkKainosVacMuteChecked", Visible = false, Checked = false };
            page.Controls.Add(chkKainosVacMuteChecked);

            ButtonTS run = new ButtonTS { Name = "btnKainosWizard", Text = "Run setup wizard...", Location = new Point(8, 316), Size = new Size(160, 26) };
            toolTip1.SetToolTip(run, "Set Kainos up for your radio (Hermes Lite 2, ANAN, BrickSDR and other HPSDR radios): callsign, grid square,\r\n" +
                "licence class, the radio model and (for a Hermes Lite 2) which boards it has.");
            run.Click += (s, e) => console.KainosRunWizard(false);
            page.Controls.Add(run);

            chkKainosFahrenheit = new CheckBoxTS { Name = "chkKainosFahrenheit", Text = "Temperature in °F (the radio's, in the status bar)", Location = new Point(180, 344), AutoSize = true };
            toolTip1.SetToolTip(chkKainosFahrenheit, "Shows the Hermes Lite 2's temperature in the status bar in Fahrenheit rather than Celsius.\r\n" +
                "A click on the temperature in the status bar switches it too.");
            page.Controls.Add(chkKainosFahrenheit);

            // GitHub #94 (WB2QLL): Kainos's secondary text near white
            chkKainosBrightText = new CheckBoxTS { Name = "chkKainosBrightText", Text = "Brighter text (captions, tabs, buttons and hints near white)", Location = new Point(180, 368), AutoSize = true };
            toolTip1.SetToolTip(chkKainosBrightText, "Kainos's secondary text (the column's captions and tab names, unlit buttons, hints and status lines)\r\n" +
                "in near white instead of grey, for anyone who finds the grey hard to read. A window that's already open\r\n" +
                "may need closing and opening again.");
            chkKainosBrightText.CheckedChanged += (s, e) =>
            {
                if (initializing) return;
                KainosUI.SetBrightText(chkKainosBrightText.Checked);
                console.Invalidate(true);
            };
            page.Controls.Add(chkKainosBrightText);

            chkKainosLightMode = new CheckBoxTS { Name = "chkKainosLightMode", Text = "Light mode (for slower PCs: no 3D, 20 frames a second)", Location = new Point(180, 320), AutoSize = true };
            toolTip1.SetToolTip(chkKainosLightMode, "Turns the 3D panadapter off and lowers the display to 20 frames a second, so Kainos runs well on an\r\n" +
                "older or slower PC. Turning it off puts your frame rate and 3D back.");
            chkKainosLightMode.CheckedChanged += (s, e) => { if (!initializing) console.KainosSetLightMode(chkKainosLightMode.Checked, false); };
            page.Controls.Add(chkKainosLightMode);
            txtKainosLightSaved = new TextBoxTS { Name = "txtKainosLightSaved", Visible = false, Text = "" };
            txtKainosUpdate = new TextBoxTS { Name = "txtKainosUpdate", Visible = false, Text = "" };
            page.Controls.Add(txtKainosLightSaved);
            page.Controls.Add(txtKainosUpdate);

            addKainosBandPlanControls(page);
            addKainosSpotSourceControls(page);
        }

        // ---- Kainos's own spot sources (GitHub #129, W3UB): the SPOTS tab's DX and POTA switches, here too so the
        // Classic layout can turn them off and keep only a logger's spots over TCI. Not saved here: the console keeps
        // them with the rest of its spot settings (txtKainosSpots); the boxes show its state whenever Setup is shown ----
        private CheckBoxTS chkKainosSpotsDx, chkKainosSpotsPota;
        private bool _kainosSpotSync;

        private void addKainosSpotSourceControls(TabPage page)
        {
            GroupBoxTS grp = new GroupBoxTS { Name = "grpKainosSpots", Text = "Kainos spots", Location = new Point(560, 312), Size = new Size(166, 84) };
            chkKainosSpotsDx = new CheckBoxTS { Name = "chkKainosSpotsDx", Text = "DX cluster / RBN", Location = new Point(12, 22), AutoSize = true };
            chkKainosSpotsPota = new CheckBoxTS { Name = "chkKainosSpotsPota", Text = "POTA activators", Location = new Point(12, 48), AutoSize = true };
            toolTip1.SetToolTip(chkKainosSpotsDx, "Kainos's own spots from the DX cluster (or RBN) chosen on the SPOTS tab.\r\n" +
                "Untick both to see only the spots your logger sends over TCI (Setup > Serial/Network/Midi CAT > Network).");
            toolTip1.SetToolTip(chkKainosSpotsPota, "Kainos's own spots of POTA activators (from pota.app).\r\n" +
                "Untick both to see only the spots your logger sends over TCI.");
            chkKainosSpotsDx.CheckedChanged += (s, e) => { if (!_kainosSpotSync && !initializing) console.KainosSetSpotSource(true, chkKainosSpotsDx.Checked); };
            chkKainosSpotsPota.CheckedChanged += (s, e) => { if (!_kainosSpotSync && !initializing) console.KainosSetSpotSource(false, chkKainosSpotsPota.Checked); };
            grp.Controls.Add(chkKainosSpotsDx);
            grp.Controls.Add(chkKainosSpotsPota);
            page.Controls.Add(grp);
            // the SPOTS tab can change them while Setup is closed
            VisibleChanged += (s, e) => { if (Visible) kainosSpotSourcesShow(); };
            page.Enter += (s, e) => kainosSpotSourcesShow();
        }

        private void kainosSpotSourcesShow()
        {
            if (chkKainosSpotsDx == null) return;
            _kainosSpotSync = true;
            try
            {
                chkKainosSpotsDx.Checked = KainosSpotting.ClusterOn;
                chkKainosSpotsPota.Checked = KainosSpotting.PotaOn;
            }
            finally { _kainosSpotSync = false; }
        }

        // ---- the licence-aware band plan: on or off, and the country and licence class (shared with the wizard,
        // kept in txtKainosLicence) ----
        private CheckBoxTS chkKainosBandPlan;
        private ComboBox comboKainosCountry, comboKainosLicence;     // not saved themselves: txtKainosLicence is
        private bool _kainosLicenceSync;

        private void addKainosBandPlanControls(TabPage page)
        {
            GroupBoxTS grp = new GroupBoxTS { Name = "grpKainosBandPlan", Text = "Band plan (Kainos layout)", Location = new Point(446, 8), Size = new Size(280, 298) };
            chkKainosBandPlan = new CheckBoxTS { Name = "chkKainosBandPlan", Text = "Show where I may transmit, along the\r\ntop of the panadapter", Location = new Point(12, 22), Size = new Size(270, 34), Checked = true };
            chkKainosBandPlan.CheckedChanged += (s, e) => { if (!initializing) kainosBandPlanApply(); };
            grp.Controls.Add(chkKainosBandPlan);
            grp.Controls.Add(new LabelTS { Name = "lblKainosBPCountry", Text = "Country", Location = new Point(12, 66), AutoSize = true });
            comboKainosCountry = new ComboBox { Name = "comboKainosBPCountry", DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(96, 62), Size = new Size(180, 21) };
            comboKainosCountry.Items.Add("");
            foreach (var c in KainosLicences.Countries) comboKainosCountry.Items.Add(c.Key);
            grp.Controls.Add(new LabelTS { Name = "lblKainosBPLicence", Text = "Licence class", Location = new Point(12, 96), AutoSize = true });
            comboKainosLicence = new ComboBox { Name = "comboKainosBPLicence", DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(96, 92), Size = new Size(180, 21) };
            comboKainosCountry.SelectedIndexChanged += (s, e) =>
            {
                string keep = comboKainosLicence.Text;
                comboKainosLicence.Items.Clear();
                comboKainosLicence.Items.AddRange(KainosLicences.ClassesFor(comboKainosCountry.Text));
                if (comboKainosLicence.Items.Count > 0) comboKainosLicence.SelectedIndex = Math.Max(0, comboKainosLicence.Items.IndexOf(keep));
                kainosLicenceFromCombos();
            };
            comboKainosLicence.SelectedIndexChanged += (s, e) => kainosLicenceFromCombos();
            grp.Controls.Add(comboKainosCountry);
            grp.Controls.Add(comboKainosLicence);
            LabelTS legend = new LabelTS
            {
                Name = "lblKainosBPLegend",
                Text = "Gold: all modes (phone too)\r\nIce: CW and data\r\nViolet: CW only\r\nRed: out of privileges (in the band, but not yours)\r\nGrey: band edges only\r\n\r\n" +
                       "Privileges are built in for the United States and Canada; elsewhere the band edges are shown. It's a guide: " +
                       "always check your own licence.",
                Location = new Point(12, 126), Size = new Size(268, 166),
            };
            grp.Controls.Add(legend);
            page.Controls.Add(grp);
            txtKainosLicence.TextChanged += (s, e) => kainosLicenceToCombos();
        }

        private void kainosLicenceFromCombos()
        {
            // while the settings load, the lists (saved too) mustn't overwrite the licence: it's the one that counts,
            // and the lists are set from it afterwards (applyKainosUI)
            if (_kainosLicenceSync || initializing) return;
            string v = comboKainosCountry.Text + "|" + (comboKainosLicence.Items.Count > 0 ? comboKainosLicence.Text : "");
            if (txtKainosLicence.Text != v) txtKainosLicence.Text = v;      // its TextChanged applies it
        }

        internal void kainosLicenceToCombos()
        {
            _kainosLicenceSync = true;
            try
            {
                string[] lic = (txtKainosLicence.Text ?? "").Split('|');
                comboKainosCountry.SelectedIndex = Math.Max(0, comboKainosCountry.Items.IndexOf(lic[0]));
                if (lic.Length > 1 && comboKainosLicence.Items.IndexOf(lic[1]) >= 0) comboKainosLicence.SelectedIndex = comboKainosLicence.Items.IndexOf(lic[1]);
            }
            finally { _kainosLicenceSync = false; }
            kainosBandPlanApply();
        }

        // to the console (also from applyKainosUI at startup)
        internal void kainosBandPlanApply()
        {
            string[] lic = (txtKainosLicence.Text ?? "").Split('|');
            console.KainosBandPlanOn = chkKainosBandPlan.Checked;
            console.KainosBandPlanSet(lic[0], lic.Length > 1 ? lic[1] : "");
        }

        internal bool KainosLight
        {
            get { return chkKainosLightMode != null && chkKainosLightMode.Checked; }
            set { if (chkKainosLightMode != null && chkKainosLightMode.Checked != value) chkKainosLightMode.Checked = value; }
        }
        internal string KainosLightSaved { get { return txtKainosLightSaved.Text; } set { txtKainosLightSaved.Text = value; } }
        internal int KainosDisplayFps
        {
            get { return (int)udDisplayFPS.Value; }
            set { udDisplayFPS.Value = Math.Max(udDisplayFPS.Minimum, Math.Min(udDisplayFPS.Maximum, value)); }
        }
        private string updateField(string key)
        {
            foreach (string kv in (txtKainosUpdate.Text ?? "").Split(';'))
                if (kv.StartsWith(key + "=")) return kv.Substring(key.Length + 1);
            return "";
        }
        private void setUpdateField(string key, string value)
        {
            string other = key == "last" ? "skip" : "last";
            txtKainosUpdate.Text = key + "=" + value + ";" + other + "=" + updateField(other);
        }
        internal string KainosUpdateLastCheck { get { return updateField("last"); } set { setUpdateField("last", value); } }
        internal string KainosUpdateSkip { get { return updateField("skip"); } set { setUpdateField("skip", value); } }

        internal string KainosWizardState
        {
            get { return txtKainosWizard != null ? txtKainosWizard.Text : "done"; }
            set { if (txtKainosWizard != null) txtKainosWizard.Text = value; }
        }

        // Once: Kainos 1.0.0 to 1.0.9 started a fresh install as HERMES (Thetis's default), not HERMES LITE, so anyone who
        // didn't change it has been running their HL2 with Hermes's hardware handling. Moves them to HERMES LITE once;
        // after that the model is left alone, so a deliberate change sticks. True if it changed it.
        internal bool KainosCheckRadioModel()
        {
            if (chkKainosModelChecked == null || chkKainosModelChecked.Checked) return false;
            chkKainosModelChecked.Checked = true;
            bool change = comboRadioModel.Text == "HERMES";
            if (change) select(comboRadioModel, "HERMES LITE");     // saved with the options as usual (it runs during start-up)
            return change && comboRadioModel.Text == "HERMES LITE";
        }

        // Once (GitHub #19): an HL2 is usually heard through VAC, and Thetis's "Mute will mute VAC 1/2" options start off,
        // so MUTE (the VFO flags, the audio tab, anywhere) left the audio playing. New installs now start with both on;
        // this switches them on once for existing installs, after which unticking them in Setup > Audio > Options sticks.
        internal void KainosCheckVacMute()
        {
            if (chkKainosVacMuteChecked == null || chkKainosVacMuteChecked.Checked) return;
            chkKainosVacMuteChecked.Checked = true;
            chkVAC1WillMute.Checked = true;     // saved with the options as usual (it runs during start-up)
            chkVAC2WillMute.Checked = true;
        }

        // Alt RX, the HL2 I/O board's receive-only input, for a band (GitHub #7): the band's "Alt Rx" box on Setup >
        // General > Ant/Filters > Antenna. Ticking it runs Thetis's own handler (ProcessAlexAntCheckBox), which sets
        // the band's receive-only antenna and switches the I/O board through Alex.UpdateAlexAntSelection.
        private CheckBoxTS kainosAltRxBox(Band band)
        {
            int idx = (int)band - (int)Band.B160M;
            if (_AlexRxOnlyAntCheckBoxes == null || idx < 0 || idx >= _AlexRxOnlyAntCheckBoxes.Length) return null;
            return _AlexRxOnlyAntCheckBoxes[idx][0];
        }
        internal bool KainosHasAltRx(Band band) { CheckBoxTS c = kainosAltRxBox(band); return c != null && c.Enabled; }
        internal bool KainosAltRx(Band band) { CheckBoxTS c = kainosAltRxBox(band); return c != null && c.Checked; }
        internal void KainosSetAltRx(Band band, bool on)
        {
            CheckBoxTS c = kainosAltRxBox(band);
            if (c != null && c.Checked != on) c.Checked = on;
        }

        internal KainosWizardAnswers KainosWizardRead()
        {
            string[] lic = (txtKainosLicence.Text ?? "").Split('|');
            return new KainosWizardAnswers
            {
                Model = comboRadioModel.Text,
                Board = Audio.LastRadioHardware,
                Models = comboRadioModel.Items.Cast<object>().Select(o => comboRadioModel.GetItemText(o)).ToList(),
                Callsign = _rade != null ? _rade.Callsign.Text : "",
                Grid = _rade != null ? _rade.Grid.Text : "",
                Country = lic[0],
                Licence = lic.Length > 1 ? lic[1] : "",
                N2adr = chkHERCULES.Checked,
                IoBoard = chkHL2IOBoardPresent.Checked,
                Pa = chkApolloTuner.Checked,
                BandVolts = chkHL2BandVolts.Checked,
                Ext10MHz = chkExt10MHz.Checked,
                Cl2 = chkCl2Enable.Checked,
                Cl2Freq = udCl2Freq.Value,
                TxLatency = udTxBufferLat.Value,
                PttHang = udPTTHang.Value,
                AudioOn = chkAudioEnableVAC.Checked,
                AudioHost = comboAudioDriver2.Text,
                AudioOut = comboAudioOutput2.Text,
                AudioIn = comboAudioInput2.Text,
                Layout = comboKainosLayout.SelectedIndex,
                UIScale = comboKainosUIScale.Text,
                LightMode = KainosLight,
            };
        }

        internal void KainosWizardApply(KainosWizardAnswers a)
        {
            // the radio model first: the HL2's own settings (I/O board, band volts ...) are on its HL2 Options page,
            // which Setup only shows for a Hermes Lite
            select(comboRadioModel, a.Model);
            if (_rade != null)
            {
                if (_rade.Callsign.Text != a.Callsign) _rade.Callsign.Text = a.Callsign;
                if (_rade.Grid.Text != a.Grid) _rade.Grid.Text = a.Grid;
            }
            txtKainosLicence.Text = a.Country + "|" + a.Licence;
            if (a.IsHl2)        // the HL2's own options (the same boxes mean other things on other radios)
            {
                setChecked(chkHERCULES, a.N2adr);
                setChecked(chkHL2IOBoardPresent, a.IoBoard);
                setChecked(chkApolloTuner, a.Pa);
                setChecked(chkHL2BandVolts, a.BandVolts);
                setChecked(chkExt10MHz, a.Ext10MHz);
                setChecked(chkCl2Enable, a.Cl2);
                setValue(udCl2Freq, a.Cl2Freq);
                setValue(udTxBufferLat, a.TxLatency);
                setValue(udPTTHang, a.PttHang);
            }

            // audio: the system first (Setup then lists its devices), then the devices, then VAC 1 on or off
            if (a.AudioOn)
            {
                select(comboAudioDriver2, a.AudioHost);
                select(comboAudioOutput2, a.AudioOut);
                select(comboAudioInput2, a.AudioIn);
            }
            setChecked(chkAudioEnableVAC, a.AudioOn);

            if (a.Layout >= 0 && comboKainosLayout.SelectedIndex != a.Layout) comboKainosLayout.SelectedIndex = a.Layout;
            select(comboKainosUIScale, a.UIScale);
            KainosLight = a.LightMode;
            KainosWizardState = "done";
            SaveOptions();
        }

        private static void setChecked(CheckBox c, bool on) { if (c.Checked != on) c.Checked = on; }

        private static void select(ComboBox c, string text)
        {
            if (string.IsNullOrEmpty(text) || c.Text == text) return;
            for (int i = 0; i < c.Items.Count; i++)
                if (c.GetItemText(c.Items[i]) == text) { c.SelectedIndex = i; return; }
        }

        private static void setValue(NumericUpDown u, decimal v)
        {
            v = Math.Max(u.Minimum, Math.Min(u.Maximum, v));
            if (u.Value != v) u.Value = v;
        }
    }
}
