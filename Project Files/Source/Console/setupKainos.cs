/*  setupKainos.cs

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
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace Thetis
{
    // One side (receive or transmit) of the AetherVoice settings on Setup > DSP > AetherVoice.
    internal class AetherVoiceSetupControls
    {
        public GroupBoxTS Group;
        public CheckBoxTS Enable;
        public ComboBoxTS Mode;
        public NumericUpDownTS BodyDrive, BodyTune, BodyMix;              // dB, Hz, %
        public NumericUpDownTS ClarityTune, ClarityHarmonics, ClarityMix; // Hz, dB, %

        public NumericUpDownTS[] UpDowns
        {
            get { return new[] { BodyDrive, BodyTune, BodyMix, ClarityTune, ClarityHarmonics, ClarityMix }; }
        }

        public Control[] All
        {
            get { return new Control[] { Enable, Mode, BodyDrive, BodyTune, BodyMix, ClarityTune, ClarityHarmonics, ClarityMix }; }
        }
    }

    // Kainos additions to the Setup window. The controls are built in code rather than in
    // setup.designer.cs so that merging new Thetis releases doesn't conflict with them.
    // They use the Thetis 'TS' control types, so getOptions/saveOptions persist them by name.
    public partial class Setup
    {
        // Cancel puts back the controls changed since the last save. Kainos's hidden txtKainos... boxes aren't Setup
        // edits: each mirrors state the console owns (the installed modules, RTTY / CW settings, the column's tabs...),
        // updated as it changes. Put back, they no longer matched the console, and the stale copy was saved at exit:
        // a module installed from Setup and then Cancel was forgotten at the next start, and its folder removed.
        private void kainosKeepHiddenState()
        {
            m_lstUpdatedControls.RemoveAll(n => n != null && (n.StartsWith("txtKainos", StringComparison.Ordinal) || n == "txtAetherStripRX"));
        }

        private TabPage tpDSPAetherVoice;
        private AetherVoiceSetupControls _aetherVoiceRX;
        private AetherVoiceSetupControls _aetherVoiceTX;
        // AetherRX strip settings (AetherStrip.Serialize text), kept in a hidden TextBoxTS so the
        // Setup options save and restore them like every other setting
        private TextBoxTS txtAetherStripRX;
        private bool _syncingStripRX;

        // The AetherVoice window (frmAetherVoice) reads and writes these controls directly, so the
        // window, this tab and the console AV button always agree and save the same way.
        internal AetherVoiceSetupControls AetherVoiceRX { get { return _aetherVoiceRX; } }
        internal AetherVoiceSetupControls AetherVoiceTX { get { return _aetherVoiceTX; } }

        // called from the constructor straight after InitializeComponent, before saved options are restored
        private void addKainosControls()
        {
            addAetherVoiceTab();
            addRadeTab();
            addNnrTab();           // setupKainosNnr.cs: NNR neural noise reduction
            addKainosUITab();      // setupKainosUI.cs
            addKainosCivTab();     // setupKainosCiv.cs: amplifier band switching over CI-V
            addKainosModulesTab(); // setupKainosModules.cs: downloadable modules
            addRecordingKainosOption();
            addKeepVacOption();
        }

        // Setup > Audio > Recording, "During playback temporarily": Kainos Audio as well as Thetis's own processing, on by
        // default, so a recording plays out on transmit as it was recorded (GitHub #41). The group's rows are drawn a
        // little closer to fit a sixth.
        private CheckBoxTS chkRecording_disable_kainos, chkRecording_fullLevel;

        private void addRecordingKainosOption()
        {
            chkRecording_disable_kainos = new CheckBoxTS
            {
                Name = "chkRecording_disable_kainos",
                Text = "Disable Kainos Audio",
                Checked = true,
                AutoSize = true,
                UseVisualStyleBackColor = true
            };
            toolTip1.SetToolTip(chkRecording_disable_kainos, "Turns the Kainos Audio chain (gate, EQ, compressor, AetherVoice, plug-in ...) off while a\r\n" +
                "recording plays out on transmit, so it goes out as it was recorded.");
            CheckBoxTS[] rows = { chkRecording_disable_txeq, chkRecording_disable_comp, chkRecording_disable_cfc,
                                  chkRecording_disable_phase, chkRecording_disable_leveler, chkRecording_disable_kainos };
            for (int i = 0; i < rows.Length; i++) rows[i].Location = new Point(6, 15 + 20 * i);
            groupBoxTS65.Controls.Add(chkRecording_disable_kainos);
            chkRecording_disable_kainos.CheckedChanged += chkRecording_disable_during_playback;

            // GitHub #63: QuickRecord's PLAY at full level (clsAudioRecordPlayback.QuickPlayFullLevel), under TX Gain
            chkRecording_fullLevel = new CheckBoxTS
            {
                Name = "chkRecording_fullLevel",
                Text = "Full level",
                Checked = true,
                AutoSize = true,
                Location = new Point(6, 48),
                UseVisualStyleBackColor = true
            };
            toolTip1.SetToolTip(chkRecording_fullLevel, "PLAY (QuickRecord) brings the recording up to full level: the whole recording is\r\n" +
                "scaled so its loudest moment is just below full scale, so it drives the transmitter as a microphone would, but\r\n" +
                "sounds as it was recorded. TX gain applies on top. Off: it plays at the level it was recorded.");
            chkRecording_fullLevel.CheckedChanged += (s, e) => { if (!initializing) console.ARP.QuickPlayFullLevel = chkRecording_fullLevel.Checked; };
            groupBoxTS66.Controls.Add(chkRecording_fullLevel);
        }

        // Setup > Transmit: keep VAC 1 and VAC 2 on or off as they are when the TX profile changes, rather than taking
        // the on/off saved in the new profile (GitHub #59: changing mode to AM loaded a profile saved with VAC off). Off by
        // default, so profiles behave as they do in Thetis. The VACs' other settings still come from the profile.
        private CheckBoxTS chkKainosKeepVacOnOff;

        private bool kainosKeepVacOnOff { get { return chkKainosKeepVacOnOff != null && chkKainosKeepVacOnOff.Checked; } }

        private void addKeepVacOption()
        {
            chkKainosKeepVacOnOff = new CheckBoxTS
            {
                Name = "chkKainosKeepVacOnOff",
                Text = "Keep VAC on/off when the TX profile changes",
                Checked = false,
                AutoSize = true,
                UseVisualStyleBackColor = true
            };
            toolTip1.SetToolTip(chkKainosKeepVacOnOff, "VAC 1 and VAC 2 stay on (or off) when another TX profile loads, for example when a\r\n" +
                "mode change switches between your SSB, AM, FM and digital profiles. Their other settings still come from the profile,\r\n" +
                "and VAC on/off no longer counts as a change to the profile.");
            // the two "Restore VAC device details" rows move up a little to make room underneath them
            chkRestoreVAC1DeviceDetailsFromTXProfile.Top = 248;
            chkRestoreVAC2DeviceDetailsFromTXProfile.Top = 270;
            chkKainosKeepVacOnOff.Location = new Point(chkRestoreVAC1DeviceDetailsFromTXProfile.Left, 292);
            tpTransmit.Controls.Add(chkKainosKeepVacOnOff);
            addRxFilterFollowsTxOption();
            addSpaceHoldOption();
        }

        // GitHub #122: hold the spacebar to transmit (consoleKainosSpaceHold.cs). Under SpaceBar Control, with PTT/MOX
        // only. Off by default.
        private CheckBoxTS chkKainosSpaceHold;

        private void addSpaceHoldOption()
        {
            GroupBoxTS grp = new GroupBoxTS { Name = "grpKainosSpaceHold", Text = "SpaceBar PTT", Location = new Point(525, 224), Size = new Size(168, 48) };
            chkKainosSpaceHold = new CheckBoxTS
            {
                Name = "chkKainosSpaceHold",
                Text = "Hold to talk",
                Checked = false,
                AutoSize = true,
                Location = new Point(6, 20),
                UseVisualStyleBackColor = true
            };
            toolTip1.SetToolTip(chkKainosSpaceHold, "With SpaceBar Control on PTT/MOX: hold the spacebar to transmit, let go to stop\r\n" +
                "(instead of a tap to start and another to stop). The key's auto-repeat is ignored.\r\n" +
                "For safety, TX also stops if Kainos loses the focus while you hold it.");
            grp.Controls.Add(chkKainosSpaceHold);
            tpKeyboard.Controls.Add(grp);
            chkKainosSpaceHold.CheckedChanged += (s, e) => kainosSpaceHoldApply();
            radSpaceBarPTT.CheckedChanged += (s, e) => kainosSpaceHoldApply();
            kainosSpaceHoldApply();
        }

        private void kainosSpaceHoldApply()
        {
            if (chkKainosSpaceHold == null) return;
            chkKainosSpaceHold.Enabled = radSpaceBarPTT.Checked;
            if (console != null) console.KainosSpaceHold = chkKainosSpaceHold.Checked && radSpaceBarPTT.Checked;
        }

        // GitHub #119 (NI2M): choosing a TX profile sets RX1's filter to the profile's TX filter (Low / High), so
        // switching between narrow and wide profiles needn't be followed by setting the RX filter by hand. Off by default.
        // USB and DIGU as they are; LSB and DIGL mirrored below the dial; AM / SAM / DSB symmetric to the TX High.
        private CheckBoxTS chkKainosRxFollowsTx;

        private void addRxFilterFollowsTxOption()
        {
            chkKainosRxFollowsTx = new CheckBoxTS
            {
                Name = "chkKainosRxFollowsTx",
                Text = "RX filter follows the TX profile's TX filter",
                Checked = false,
                AutoSize = true,
                UseVisualStyleBackColor = true
            };
            toolTip1.SetToolTip(chkKainosRxFollowsTx, "When a TX profile loads, RX1's filter is set to the profile's TX filter (Low / High), so your receive\r\n" +
                "bandwidth matches what you transmit. SSB, digital and AM; other modes keep their filter. Changing the RX filter\r\n" +
                "afterwards still works as usual.");
            // the column moves up a few pixels to make room for one more row
            chkRestoreVAC1DeviceDetailsFromTXProfile.Top = 244;
            chkRestoreVAC2DeviceDetailsFromTXProfile.Top = 264;
            chkKainosKeepVacOnOff.Top = 284;
            chkRecoverPAProfileFromTXProfile.Top = 304;
            chkKainosRxFollowsTx.Location = new Point(chkRestoreVAC1DeviceDetailsFromTXProfile.Left, 324);
            tpTransmit.Controls.Add(chkKainosRxFollowsTx);
            chkKainosRxFollowsTx.CheckedChanged += (s, e) => { if (chkKainosRxFollowsTx.Checked) kainosRxFilterFromTx(); };
        }

        // after a TX profile has loaded (comboTXProfileName_SelectedIndexChanged)
        private void kainosRxFilterFromTx()
        {
            if (chkKainosRxFollowsTx == null || !chkKainosRxFollowsTx.Checked || initializing || console == null) return;
            console.KainosRx1FilterFromTx((int)udTXFilterLow.Value, (int)udTXFilterHigh.Value);
        }

        #region AetherVoice

        private void addAetherVoiceTab()
        {
            tpDSPAetherVoice = new TabPage("AetherVoice")
            {
                Name = "tpDSPAetherVoice",
                BackColor = SystemColors.Control,
                Padding = new Padding(3)
            };

            // receive: names are unchanged from the first release so saved settings carry over
            _aetherVoiceRX = buildAetherVoiceGroup("RX", "AetherVoice exciter - Receive", "Enable on receive (voice modes only)", 8);
            toolTip1.SetToolTip(_aetherVoiceRX.Enable, "Adds low-end body and high-end clarity to received voice, on every receiver.\r\n" +
                "It is bypassed automatically in CW, digital, DRM and SPEC modes so it never affects decoders.");
            _aetherVoiceTX = buildAetherVoiceGroup("TX", "AetherVoice exciter - Transmit (saved in each TX profile)", "Enable on transmit (voice modes only)", 208);
            toolTip1.SetToolTip(_aetherVoiceTX.Enable, "Adds low-end body and high-end clarity to your transmitted voice. It runs after the TX EQ and\r\n" +
                "before the leveler, CFC, compressor, TX filter and ALC, so the TX filter removes anything outside your bandwidth.\r\n" +
                "It is bypassed automatically in CW and digital modes. These settings are saved in each TX profile.");

            LabelTS note = avLabel("AetherVoice is ported from AetherSDR.\r\n\r\n" +
                "For knobs, open Kainos Audio from the menu bar (the Exciter page), or right-click the AV button on the console.\r\n\r\n" +
                "High Drive, Harmonics or Mix settings raise the level. On receive, lower the Mix or the volume if the audio distorts. " +
                "On transmit, the leveler and ALC follow it; test into a dummy load and check your signal on a second receiver first.", 450, 16);
            note.AutoSize = false;
            note.Size = new Size(264, 220);
            tpDSPAetherVoice.Controls.Add(note);

            txtAetherStripRX = new TextBoxTS { Name = "txtAetherStripRX", Visible = false, Text = AetherStrip.DefaultsSerialized() };
            txtAetherStripRX.TextChanged += (s, e) =>
            {
                hookAetherStripRX();
                if (!_syncingStripRX) console.AetherStripRX.Deserialize(txtAetherStripRX.Text);
            };
            tpDSPAetherVoice.Controls.Add(txtAetherStripRX);

            foreach (Control c in _aetherVoiceRX.All) hookChanged(c, aetherVoiceRX_Changed);
            foreach (Control c in _aetherVoiceTX.All) hookChanged(c, aetherVoiceTX_Changed);

            tcDSP.Controls.Add(tpDSPAetherVoice);
        }

        private AetherVoiceSetupControls buildAetherVoiceGroup(string side, string title, string enableText, int y)
        {
            AetherVoiceSetupControls s = new AetherVoiceSetupControls();
            s.Group = new GroupBoxTS
            {
                Name = "grpAetherVoice" + side,
                Text = title,
                Location = new Point(8, y),
                Size = new Size(430, 190)
            };
            s.Enable = new CheckBoxTS
            {
                Name = "chkAetherVoice" + side,
                Text = enableText,
                Location = new Point(14, 20),
                AutoSize = true
            };
            s.Mode = new ComboBoxTS
            {
                Name = "comboAetherVoice" + side + "Mode",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(120, 44),
                Size = new Size(110, 21)
            };
            s.Mode.Items.AddRange(new object[] { "Aphex", "Behringer" });
            s.Mode.SelectedIndex = 0;
            toolTip1.SetToolTip(s.Mode, "Aphex: warm, asymmetric shaping with even and odd harmonics, and Big Bottom low-end saturation.\r\n" +
                "Behringer: brighter, symmetric shaping with odd harmonics, and a low-end compressor instead of saturation.");

            s.Group.Controls.Add(s.Enable);
            s.Group.Controls.Add(avLabel("Mode", 14, 47));
            s.Group.Controls.Add(s.Mode);

            // Body: the low band ("Poo" in AetherSDR); Clarity: the high band ("Doo")
            s.Group.Controls.Add(avLabel("Body (low band)", 14, 78, true));
            s.Group.Controls.Add(avLabel("Clarity (high band)", 224, 78, true));
            s.BodyDrive = avUpDown("udAetherVoice" + side + "BodyDrive", 0, 24, 0, 0.5m, 1, 120, 100,
                "How hard the low band is driven: saturation depth in Aphex mode, compression in Behringer mode.");
            s.BodyTune = avUpDown("udAetherVoice" + side + "BodyTune", 50, 160, 100, 5, 0, 120, 126,
                "Corner frequency of the low band.");
            s.BodyMix = avUpDown("udAetherVoice" + side + "BodyMix", 0, 100, 50, 5, 0, 120, 152,
                "How much of the processed low band is added to the original audio.");
            s.ClarityTune = avUpDown("udAetherVoice" + side + "ClarityTune", 1000, 10000, 5000, 100, 0, 340, 100,
                "Corner frequency of the high band: harmonics are generated above this frequency.");
            s.ClarityHarmonics = avUpDown("udAetherVoice" + side + "ClarityHarmonics", 0, 24, 6, 0.5m, 1, 340, 126,
                "How hard the high band is driven into the harmonic generator ('Air' in the AetherVoice window).");
            s.ClarityMix = avUpDown("udAetherVoice" + side + "ClarityMix", 0, 100, 50, 5, 0, 340, 152,
                "How much of the generated harmonics is added to the original audio.");
            s.Group.Controls.Add(avLabel("Drive (dB)", 26, 102));
            s.Group.Controls.Add(avLabel("Tune (Hz)", 26, 128));
            s.Group.Controls.Add(avLabel("Mix (%)", 26, 154));
            s.Group.Controls.Add(avLabel("Tune (Hz)", 236, 102));
            s.Group.Controls.Add(avLabel("Harmonics (dB)", 236, 128));
            s.Group.Controls.Add(avLabel("Mix (%)", 236, 154));
            foreach (NumericUpDownTS ud in s.UpDowns) s.Group.Controls.Add(ud);

            tpDSPAetherVoice.Controls.Add(s.Group);
            return s;
        }

        // the tab is built before Setup has its console, so the RX strip is connected on first use
        private bool _aetherStripRXHooked;
        internal void hookAetherStripRX()
        {
            if (_aetherStripRXHooked || console == null) return;
            _aetherStripRXHooked = true;
            console.AetherStripRX.Changed += (s, e) =>
            {
                _syncingStripRX = true;
                txtAetherStripRX.Text = console.AetherStripRX.Serialize();
                _syncingStripRX = false;
            };
        }

        private static void hookChanged(Control c, EventHandler h)
        {
            if (c is CheckBoxTS) ((CheckBoxTS)c).CheckedChanged += h;
            else if (c is ComboBoxTS) ((ComboBoxTS)c).SelectedIndexChanged += h;
            else if (c is NumericUpDownTS) ((NumericUpDownTS)c).ValueChanged += h;
        }

        private LabelTS avLabel(string text, int x, int y, bool bold = false)
        {
            LabelTS l = new LabelTS
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true
            };
            if (bold) l.Font = new Font(l.Font, FontStyle.Bold);
            return l;
        }

        private NumericUpDownTS avUpDown(string name, decimal min, decimal max, decimal value, decimal increment, int decimals,
            int x, int y, string tooltip)
        {
            NumericUpDownTS ud = new NumericUpDownTS
            {
                Name = name,
                Minimum = min,
                Maximum = max,
                Value = value,
                Increment = increment,
                DecimalPlaces = decimals,
                TinyStep = false,
                Location = new Point(x, y),
                Size = new Size(64, 20)
            };
            toolTip1.SetToolTip(ud, tooltip);
            return ud;
        }

        private void aetherVoiceRX_Changed(object sender, EventArgs e)
        {
            if (initializing) return;
            applyAetherVoiceRX();
        }

        private void aetherVoiceTX_Changed(object sender, EventArgs e)
        {
            if (initializing) return;
            applyAetherVoiceTX();
        }

        // called from ForceAllEvents at startup, and whenever a setting changes
        private void applyAetherVoice()
        {
            hookAetherStripRX();
            applyAetherVoiceRX();
            applyAetherVoiceTX();
            console.AetherStripTX.ApplyAll();
            console.AetherStripRX.ApplyAll();
        }

        // the AetherRX BYPASS button also bypasses AetherVoice RX
        internal void ApplyAetherVoiceRXFromStrip()
        {
            applyAetherVoiceRX();
        }

        // the AetherTX BYPASS button also bypasses AetherVoice TX
        internal void ApplyAetherVoiceTXFromStrip()
        {
            applyAetherVoiceTX();
        }

        // pushes the receive settings to every receiver (RX1, RX1 sub, RX2, RX2 sub)
        private void applyAetherVoiceRX()
        {
            AetherVoiceSetupControls s = _aetherVoiceRX;
            int mode = Math.Max(0, s.Mode.SelectedIndex);
            for (int thread = 0; thread < 2; thread++)
            {
                for (int subrx = 0; subrx < 2; subrx++)
                {
                    RadioDSPRX rx = console.radio.GetDSPRX(thread, subrx);
                    rx.RXAetherVoiceMode = mode;
                    rx.SetRXAetherVoiceBody((double)s.BodyDrive.Value, (double)s.BodyTune.Value, (double)s.BodyMix.Value / 100.0);
                    rx.SetRXAetherVoiceClarity((double)s.ClarityTune.Value, (double)s.ClarityHarmonics.Value, (double)s.ClarityMix.Value / 100.0);
                    rx.RXAetherVoiceOn = s.Enable.Checked && !console.AetherStripRX.Bypass;
                }
            }
            console.AetherVoiceRXChanged(s.Enable.Checked);
        }

        private void applyAetherVoiceTX()
        {
            AetherVoiceSetupControls s = _aetherVoiceTX;
            RadioDSPTX tx = console.radio.GetDSPTX(0);
            tx.TXAetherVoiceMode = Math.Max(0, s.Mode.SelectedIndex);
            tx.SetTXAetherVoiceBody((double)s.BodyDrive.Value, (double)s.BodyTune.Value, (double)s.BodyMix.Value / 100.0);
            tx.SetTXAetherVoiceClarity((double)s.ClarityTune.Value, (double)s.ClarityHarmonics.Value, (double)s.ClarityMix.Value / 100.0);
            tx.TXAetherVoiceOn = s.Enable.Checked && !console.AetherStripTX.Bypassed;
        }

        #endregion

        #region AetherVoice TX profile

        // TX profile columns. They are added to the TX profile table the first time they are needed,
        // so databases created by Thetis or earlier Kainos builds keep working; a profile without
        // values loads with AetherVoice off and the default settings.
        private const string AV_TX_ENABLED = "AetherVoiceTXEnabled";
        private const string AV_TX_MODE = "AetherVoiceTXMode";
        private static readonly string[] AV_TX_VALUES = { "AetherVoiceTXBodyDrive", "AetherVoiceTXBodyTune", "AetherVoiceTXBodyMix",
            "AetherVoiceTXClarityTune", "AetherVoiceTXClarityHarmonics", "AetherVoiceTXClarityMix" };
        private static readonly decimal[] AV_TX_DEFAULTS = { 0, 100, 50, 5000, 6, 50 };
        private static readonly string[] AV_TX_LABELS = { "Body Drive", "Body Tune", "Body Mix", "Clarity Tune", "Clarity Harmonics", "Clarity Mix" };

        // the whole AetherTX channel strip, as AetherStripTX.Serialize() text
        private const string AV_TX_STRIP = "AetherStripTX";

        private static string profileStrip(DataRow dr)
        {
            return profileHas(dr, AV_TX_STRIP) ? Convert.ToString(dr[AV_TX_STRIP]) : null;
        }

        private static void ensureAetherVoiceTXColumns(DataTable t)
        {
            if (!t.Columns.Contains(AV_TX_STRIP)) t.Columns.Add(AV_TX_STRIP, typeof(string));
            if (!t.Columns.Contains(AV_TX_ENABLED)) t.Columns.Add(AV_TX_ENABLED, typeof(bool));
            if (!t.Columns.Contains(AV_TX_MODE)) t.Columns.Add(AV_TX_MODE, typeof(int));
            foreach (string col in AV_TX_VALUES)
                if (!t.Columns.Contains(col)) t.Columns.Add(col, typeof(double));
        }

        private static bool profileHas(DataRow dr, string col)
        {
            return dr.Table.Columns.Contains(col) && dr[col] != DBNull.Value;
        }

        private static bool profileEnabled(DataRow dr) { return profileHas(dr, AV_TX_ENABLED) && Convert.ToBoolean(dr[AV_TX_ENABLED]); }
        private static int profileMode(DataRow dr) { return profileHas(dr, AV_TX_MODE) ? Convert.ToInt32(dr[AV_TX_MODE]) : 0; }
        private static decimal profileValue(DataRow dr, int i)
        {
            return profileHas(dr, AV_TX_VALUES[i]) ? (decimal)Convert.ToDouble(dr[AV_TX_VALUES[i]]) : AV_TX_DEFAULTS[i];
        }

        // updateTXProfileInDB
        private void saveAetherVoiceTXProfile(DataRow dr)
        {
            ensureAetherVoiceTXColumns(dr.Table);
            AetherVoiceSetupControls s = _aetherVoiceTX;
            dr[AV_TX_ENABLED] = s.Enable.Checked;
            dr[AV_TX_MODE] = Math.Max(0, s.Mode.SelectedIndex);
            NumericUpDownTS[] uds = s.UpDowns;
            for (int i = 0; i < uds.Length; i++) dr[AV_TX_VALUES[i]] = (double)uds[i].Value;
            dr[AV_TX_STRIP] = console.AetherStripTX.Serialize();
        }

        // loadTXProfile
        private void loadAetherVoiceTXProfile(DataRow dr)
        {
            AetherVoiceSetupControls s = _aetherVoiceTX;
            NumericUpDownTS[] uds = s.UpDowns;
            for (int i = 0; i < uds.Length; i++)
                uds[i].Value = Math.Max(uds[i].Minimum, Math.Min(uds[i].Maximum, profileValue(dr, i)));
            s.Mode.SelectedIndex = profileMode(dr) == 1 ? 1 : 0;
            s.Enable.Checked = profileEnabled(dr);
            console.AetherStripTX.Deserialize(profileStrip(dr));   // a profile without it loads with the strip off
        }

        // checkTXProfileChanged2
        private bool aetherVoiceTXProfileDiffers(DataRow dr)
        {
            AetherVoiceSetupControls s = _aetherVoiceTX;
            if (profileEnabled(dr) != s.Enable.Checked) return true;
            if (profileMode(dr) != Math.Max(0, s.Mode.SelectedIndex)) return true;
            NumericUpDownTS[] uds = s.UpDowns;
            for (int i = 0; i < uds.Length; i++)
                if (profileValue(dr, i) != uds[i].Value) return true;
            return console.AetherStripTX.Differs(profileStrip(dr));
        }

        // getTXProfileChangeReport
        private string aetherVoiceTXProfileReport(DataRow dr)
        {
            AetherVoiceSetupControls s = _aetherVoiceTX;
            string report = "";
            if (profileEnabled(dr) != s.Enable.Checked)
                report += "AetherVoice TX enabled: " + profileEnabled(dr) + " -> " + s.Enable.Checked + Environment.NewLine;
            if (profileMode(dr) != Math.Max(0, s.Mode.SelectedIndex))
                report += "AetherVoice TX mode changed" + Environment.NewLine;
            NumericUpDownTS[] uds = s.UpDowns;
            for (int i = 0; i < uds.Length; i++)
                if (profileValue(dr, i) != uds[i].Value)
                    report += "AetherVoice TX " + AV_TX_LABELS[i] + ": " + profileValue(dr, i) + " -> " + uds[i].Value + Environment.NewLine;
            if (console.AetherStripTX.Differs(profileStrip(dr)))
                report += "Kainos Audio transmit settings changed" + Environment.NewLine;
            return report;
        }

        // highlightTXProfileSaveItems
        private void highlightAetherVoiceTXProfileItems(bool bHighlight)
        {
            foreach (Control c in _aetherVoiceTX.All)
                Common.HightlightControl(c, bHighlight);
        }

        #endregion
    }
}
