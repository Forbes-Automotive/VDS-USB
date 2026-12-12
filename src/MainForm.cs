// VDS-USB - main window. Same functions and numbering as the DOS VDS-PRO, plus memory dumps.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Management;
using System.Text;
using System.Windows.Forms;

namespace VdsUsb
{
    class MainForm : Form
    {
        public const string Version = "1.1.0";

        readonly Config cfg;
        readonly Worker worker;
        ProtocolLog log;

        ComboBox cbPort, cbAddr;
        Button bConnect, bDisconnect, bRun, bStop;
        Label lStatus;
        ListBox lbFunc;
        FlowLayoutPanel pParams;
        TableLayoutPanel pValues;
        Label[] valueLabels = new Label[4];
        TextBox tOut, tTrace;
        ToolStripStatusLabel sInfo;
        int func = 1;

        // parameter controls of the selected function (created per function)
        NumericUpDown nA, nB, nC;
        ComboBox cbMem;
        CheckBox chkA;
        TextBox tData;
        volatile int liveGroup = 1;

        // 40 / 41: cluster patches and key learning
        CheckBox chkSweep, chkClock, chkWelcome, chkKeys;
        ComboBox cbBus;
        TextBox tOdo, tClk, tSkc;
        Label lImg;

        // 42: comfort module and door settings
        List<CheckBox> optBoxes;
        Label lComfort;
        ComfortSettings comfort;          // last read (data only; read/written on the worker thread)
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000 };

        public MainForm()
        {
            cfg = Config.Load();
            Text = "VDS-USB " + Version + " - KW1281 diagnostics (VDS-PRO for USB K-line cables)";
            Width = 1100; Height = 780;
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            Font = new Font("Segoe UI", 9f);

            BuildUi();
            worker = new Worker(cfg);
            worker.OnInfo = s => Ui(() => Info(s));
            worker.OnError = s => Ui(() => { Info(s); Out("\r\n*** " + s + "\r\n", false); SetConnected(false); });
            worker.OnLinkLost = () => Ui(() => SetConnected(false));
            worker.OnBusy = b => Ui(() => { UseWaitCursor = b; });

            RefreshPorts();
            SelectFunction(0);
            SetConnected(false);
            FormClosing += delegate { worker.StopLoop(); worker.Quit(); if (log != null) log.Dispose(); SaveCfg(); };
            KeyDown += OnKey;
        }

        // ------------------------------------------------------------------ UI construction

        void BuildUi()
        {
            MenuStrip menu = new MenuStrip();
            ToolStripMenuItem mFile = new ToolStripMenuItem("&Commands");
            mFile.DropDownItems.Add("Log &open...", null, delegate { OpenLog(); });
            mFile.DropDownItems.Add("Log c&lose", null, delegate { CloseLog(); });
            mFile.DropDownItems.Add("Log &comment...", null, delegate { LogComment(); });
            mFile.DropDownItems.Add(new ToolStripSeparator());
            mFile.DropDownItems.Add("Open &dumps folder", null, delegate { Directory.CreateDirectory(cfg.DumpRoot); Process.Start("explorer.exe", cfg.DumpRoot); });
            mFile.DropDownItems.Add(new ToolStripSeparator());
            mFile.DropDownItems.Add("E&xit   (Alt+X)", null, delegate { Close(); });
            ToolStripMenuItem mCfg = new ToolStripMenuItem("Con&figuration");
            mCfg.DropDownItems.Add("&Connection, protocol, display, log...", null, delegate { ShowSettings(); });
            ToolStripMenuItem mHelp = new ToolStripMenuItem("&Help");
            mHelp.DropDownItems.Add("&USB cable tips", null, delegate { MessageBox.Show(this, CableTips, "USB K-line cable"); });
            mHelp.DropDownItems.Add("&About", null, delegate { MessageBox.Show(this, About, "About VDS-USB"); });
            menu.Items.Add(mFile); menu.Items.Add(mCfg); menu.Items.Add(mHelp);

            // top bar
            FlowLayoutPanel top = new FlowLayoutPanel();
            top.Dock = DockStyle.Top; top.Height = 40; top.Padding = new Padding(4, 6, 4, 0);
            top.Controls.Add(new Label { Text = "Port:", AutoSize = true, Margin = new Padding(0, 6, 2, 0) });
            cbPort = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
            top.Controls.Add(cbPort);
            Button bRef = new Button { Text = "Refresh", Width = 70 };
            bRef.Click += delegate { RefreshPorts(); };
            top.Controls.Add(bRef);
            top.Controls.Add(new Label { Text = "   Address word:", AutoSize = true, Margin = new Padding(0, 6, 2, 0) });
            cbAddr = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 300 };
            cbAddr.Items.AddRange(Tables.Addresses);
            cbAddr.Text = cfg.StartAddress.ToString("X2");
            foreach (string s in Tables.Addresses) if (s.StartsWith(cfg.StartAddress.ToString("X2"))) cbAddr.Text = s;
            top.Controls.Add(cbAddr);
            bConnect = new Button { Text = "Connect", Width = 80 };
            bConnect.Click += delegate { Connect(); };
            top.Controls.Add(bConnect);
            bDisconnect = new Button { Text = "Disconnect (06)", Width = 110 };
            bDisconnect.Click += delegate { Disconnect(); };
            top.Controls.Add(bDisconnect);
            lStatus = new Label { AutoSize = true, Margin = new Padding(10, 6, 0, 0), Font = new Font(Font, FontStyle.Bold) };
            top.Controls.Add(lStatus);

            // left: functions
            lbFunc = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, Font = new Font("Consolas", 10f) };
            lbFunc.Items.AddRange(Tables.Functions);
            lbFunc.SelectedIndexChanged += delegate { SelectFunction(lbFunc.SelectedIndex); };
            lbFunc.DoubleClick += delegate { RunFunction(); };

            // right: params, values, output
            pParams = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 70, Padding = new Padding(4), WrapContents = true };
            FlowLayoutPanel pButtons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(4, 0, 4, 0) };
            bRun = new Button { Text = "Run  (F5)", Width = 100, Height = 28 };
            bRun.Click += delegate { RunFunction(); };
            bStop = new Button { Text = "Stop  (Esc)", Width = 100, Height = 28 };
            bStop.Click += delegate { StopFunction(); };
            pButtons.Controls.Add(bRun); pButtons.Controls.Add(bStop);

            pValues = new TableLayoutPanel { Dock = DockStyle.Top, Height = 70, ColumnCount = 4, RowCount = 1 };
            for (int i = 0; i < 4; i++)
            {
                pValues.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
                valueLabels[i] = new Label
                {
                    Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Consolas", 18f, FontStyle.Bold), Text = "-", Margin = new Padding(2)
                };
                pValues.Controls.Add(valueLabels[i], i, 0);
            }

            tOut = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 10f), BackColor = Color.White };

            Panel right = new Panel { Dock = DockStyle.Fill };
            right.Controls.Add(tOut);
            right.Controls.Add(pValues);
            right.Controls.Add(pButtons);
            right.Controls.Add(pParams);

            SplitContainer split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 330, FixedPanel = FixedPanel.Panel1 };
            split.Panel1.Controls.Add(lbFunc);
            split.Panel2.Controls.Add(right);

            // bottom: protocol trace
            tTrace = new TextBox { Dock = DockStyle.Bottom, Height = 150, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 8.5f), BackColor = Color.FromArgb(245, 245, 245) };
            Splitter sp = new Splitter { Dock = DockStyle.Bottom, Height = 4 };

            StatusStrip st = new StatusStrip();
            sInfo = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            st.Items.Add(sInfo);

            Controls.Add(split);
            Controls.Add(sp);
            Controls.Add(tTrace);
            Controls.Add(top);
            Controls.Add(menu);
            Controls.Add(st);
            MainMenuStrip = menu;
        }

        // ------------------------------------------------------------------ helpers

        void Ui(Action a)
        {
            if (IsDisposed) return;
            try { if (InvokeRequired) BeginInvoke(a); else a(); } catch (InvalidOperationException) { }
        }

        void Info(string s) { sInfo.Text = s; TraceLine("; " + s); }

        void TraceLine(string s)
        {
            if (tTrace.TextLength > 60000) tTrace.Text = tTrace.Text.Substring(30000);
            tTrace.AppendText(s + "\r\n");
        }

        void Out(string s, bool clear)
        {
            if (clear) tOut.Text = s; else tOut.AppendText(s);
        }

        void OutW(string s, bool clear) { Ui(() => Out(s, clear)); }
        void InfoW(string s) { Ui(() => Info(s)); }

        Kw1281 S { get { return worker.Session; } }

        bool Connected { get { return worker.Session != null && worker.Session.Connected; } }

        void SetConnected(bool on)
        {
            bConnect.Enabled = !on;
            bDisconnect.Enabled = on;
            cbPort.Enabled = !on;
            Kw1281 s = worker.Session;
            if (on && s != null)
                lStatus.Text = string.Format("Connected: ${0:X2} {1} Bd", s.Address, s.BaudUsed);
            else
                lStatus.Text = "Not connected";
            lStatus.ForeColor = on ? Color.DarkGreen : Color.DarkRed;
        }

        void SaveCfg() { try { cfg.Save(); } catch (Exception) { } }

        int ParseAddress()
        {
            string t = cbAddr.Text.Trim();
            if (t.StartsWith("$")) t = t.Substring(1);
            int sp = t.IndexOfAny(new char[] { ' ', '-' });
            if (sp > 0) t = t.Substring(0, sp);
            int a;
            if (!int.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out a) || a < 0 || a > 0x7F)
                throw new FormatException("Address word must be hex 00..7F");
            return a;
        }

        // ------------------------------------------------------------------ ports

        class PortItem
        {
            public string Name, Desc;
            public override string ToString() { return Desc.Length > 0 ? Name + "  -  " + Desc : Name; }
        }

        void RefreshPorts()
        {
            Dictionary<string, string> desc = new Dictionary<string, string>();
            try
            {
                using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'"))
                    foreach (ManagementObject o in q.Get())
                    {
                        string n = (o["Name"] ?? "").ToString();
                        int i = n.LastIndexOf("(COM");
                        if (i < 0) continue;
                        string port = n.Substring(i + 1).TrimEnd(')');
                        desc[port] = n.Substring(0, i).Trim();
                    }
            }
            catch (Exception) { }
            cbPort.Items.Clear();
            string[] names = SerialPort.GetPortNames();
            Array.Sort(names, (x, y) => PortNum(x).CompareTo(PortNum(y)));
            foreach (string n in names)
            {
                string d;
                cbPort.Items.Add(new PortItem { Name = n, Desc = desc.TryGetValue(n, out d) ? d : "" });
            }
            for (int i = 0; i < cbPort.Items.Count; i++)
                if (((PortItem)cbPort.Items[i]).Name == cfg.ComPort) cbPort.SelectedIndex = i;
            if (cbPort.SelectedIndex < 0)   // prefer a USB serial adapter
                for (int i = 0; i < cbPort.Items.Count; i++)
                {
                    string d = ((PortItem)cbPort.Items[i]).Desc.ToUpperInvariant();
                    if (d.Contains("USB") || d.Contains("FTDI") || d.Contains("CH340")) { cbPort.SelectedIndex = i; break; }
                }
            if (cbPort.SelectedIndex < 0 && cbPort.Items.Count > 0) cbPort.SelectedIndex = 0;
            Info(cbPort.Items.Count + " COM port(s) found.");
        }

        static int PortNum(string n) { int v; return int.TryParse(n.Replace("COM", ""), out v) ? v : 999; }

        // ------------------------------------------------------------------ connect / disconnect

        void EnsureSession(string port)
        {
            Kw1281 s = worker.Session;
            if (s != null && s.Io.PortName == port) return;
            if (s != null) { s.End(); s.Io.Dispose(); worker.Session = null; }
            KLine io = new KLine(port, cfg.BaudList[0], cfg.KLineEcho, cfg.Dtr, cfg.Rts);
            s = new Kw1281(io, cfg);
            s.OnInfo = InfoW;
            s.OnBlock = (dir, b) =>
            {
                string line = string.Format("{0} {1}   {2}", dir, b.Hex(), Block.TitleName(b.Title));
                Ui(() => TraceLine(line));
                ProtocolLog l = log;
                if (l != null) l.WriteBlock(dir, b);
            };
            worker.Session = s;
        }

        void Connect()
        {
            PortItem pi = cbPort.SelectedItem as PortItem;
            if (pi == null) { MessageBox.Show(this, "No COM port selected. Plug in the USB K-line cable and press Refresh."); return; }
            int addr;
            try { addr = ParseAddress(); } catch (FormatException ex) { MessageBox.Show(this, ex.Message); return; }
            cfg.ComPort = pi.Name;
            if (addr != 0) cfg.StartAddress = addr;
            SaveCfg();
            string port = pi.Name;
            if (addr == 0) { AutoTest(port); return; }
            Out(string.Format("Make connection: control unit ${0:X2}, port {1}\r\n", addr, port), true);
            worker.Post(() =>
            {
                EnsureSession(port);
                ControlUnitId id = S.Connect(addr);
                Ui(() =>
                {
                    SetConnected(true);
                    Out(id.ToString(), false);
                    if (log != null) log.Text("Connected $" + addr.ToString("X2") + ": " + id.PartNumber + " " + id.Component);
                    PrefillFromId();
                });
            });
        }

        void Disconnect()
        {
            worker.StopLoop();
            worker.Post(() =>
            {
                Kw1281 s = worker.Session;
                if (s != null) { s.End(); s.Io.Dispose(); worker.Session = null; }
                Ui(() => { SetConnected(false); Info("Connection closed."); });
            });
        }

        void AutoTest(string port)
        {
            Out("00 - Automatic test: checking stored error messages of all systems\r\n\r\n", true);
            worker.Post(() =>
            {
                int total = 0, found = 0;
                int savedRetries = cfg.ConnectRetries;
                cfg.ConnectRetries = 1;
                try
                {
                    foreach (string entry in Tables.Addresses)
                    {
                        if (worker.Cancel) { OutW("Stopped.\r\n", false); break; }
                        int a = Convert.ToInt32(entry.Substring(0, 2), 16);
                        if (a == 0) continue;
                        EnsureSession(port);
                        try
                        {
                            ControlUnitId id = S.Connect(a);
                            found++;
                            List<Block> f = S.ReadFaults();
                            total += Format.CountFaults(f);
                            OutW(string.Format("Control unit ${0:X2}, {1} :\r\n  {2} {3}\r\n", a, entry.Substring(5), id.PartNumber, id.Component)
                                + Indent(Format.Faults(f)) + "\r\n", false);
                            S.End();
                        }
                        catch (KLineException) { OutW(string.Format("Control unit ${0:X2}: no answer\r\n", a), false); }
                    }
                }
                finally { cfg.ConnectRetries = savedRetries; }
                if (found == 0)
                    OutW("\r\nCould not get an answer from control unit(s) during the automatic test.\r\nCheck for loose or defective cables.\r\n", false);
                OutW(string.Format("\r\nTest finished: {0} errors identified.\r\n", total), false);
                Ui(() => SetConnected(false));
            });
        }

        static string Indent(string s) { return "  " + s.Replace("\r\n", "\r\n  ").TrimEnd(' '); }

        /// <summary>The login that opens memory reads on this module type (0 = none known).</summary>
        int KnownLogin()
        {
            Kw1281 s = worker.Session;
            int a = s != null && s.Connected ? s.Address : cfg.StartAddress;
            if (a == 0x46 || a == 0x35) return 19283;
            if (a == 0x09) return 21318;
            return 0;
        }

        /// <summary>"NAK 00 01" plus a hint: wrong memory type, too many bytes, or no login.</summary>
        string NakText(List<Block> r)
        {
            string d = "";
            foreach (Block x in r) if (x.IsNak && x.Data.Length > 0) d = " " + Format.HexBytes(x.Data);
            Kw1281 s = worker.Session;
            string why = s != null && s.LoggedIn ? "wrong memory type, address or byte count" : "no login yet (11), wrong memory type or byte count";
            return "NAK" + d + ": " + why;
        }

        void PrefillFromId()
        {
            Kw1281 s = worker.Session;
            if (s == null || s.Id == null || !s.Id.HasCoding) return;
            if (func == 7 && nA != null) { nA.Value = Math.Min(nA.Maximum, s.Id.Coding); nB.Value = Math.Min(nB.Maximum, s.Id.Wsc); }
            if (func == 10 && nC != null) nC.Value = Math.Min(nC.Maximum, s.Id.Wsc);
            if (func == 11 && nC != null && KnownLogin() == 0) nC.Value = Math.Min(nC.Maximum, s.Id.Wsc);
        }

        // ------------------------------------------------------------------ function parameter panels

        NumericUpDown Num(string label, decimal min, decimal max, decimal val, bool hex, int width)
        {
            pParams.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(6, 7, 2, 0) });
            NumericUpDown n = new NumericUpDown { Minimum = min, Maximum = max, Value = val, Hexadecimal = hex, Width = width };
            pParams.Controls.Add(n);
            return n;
        }

        void Btn(string text, Action a)
        {
            Button b = new Button { Text = text, AutoSize = true };
            b.Click += delegate { a(); };
            pParams.Controls.Add(b);
        }

        void Note(string text)
        {
            pParams.Controls.Add(new Label { Text = text, AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(8, 7, 2, 0) });
        }

        void SelectFunction(int index)
        {
            if (index < 0) return;
            if (lbFunc.SelectedIndex != index) { lbFunc.SelectedIndex = index; return; }
            if (worker != null && worker.Looping) StopFunction();
            func = int.Parse(Tables.Functions[index].Substring(0, 2));
            pParams.SuspendLayout();
            pParams.Controls.Clear();
            nA = nB = nC = null; cbMem = null; chkA = null; tData = null;
            chkSweep = chkClock = chkWelcome = chkKeys = null; cbBus = null; tOdo = tClk = tSkc = null; lImg = null;
            optBoxes = null; lComfort = null;
            pParams.Height = func == 40 ? 128 : func == 41 ? 100 : func == 42 ? 300 : 70;
            pParams.AutoScroll = func == 42;
            pValues.Visible = (func == 4 || func == 8) && cfg.HugeMWDisplay;
            long wsc = (S != null && S.Id != null) ? S.Id.Wsc : 0;
            switch (func)
            {
                case 3: Note("Each Run steps to the next actuator."); break;
                case 4:
                case 8:
                    nA = Num("Group:", 0, 255, liveGroup, false, 60);
                    nA.ValueChanged += delegate { liveGroup = (int)nA.Value; };
                    Note("Runs continuously - change the group while running. Esc stops.");
                    break;
                case 5: Note("Read the faults (02) first, as in VDS-PRO."); break;
                case 7:
                    nA = Num("Coding:", 0, 32767, 0, false, 80);
                    nB = Num("Workshop code (WSC):", 0, 131071, wsc, false, 80);
                    break;
                case 9: nA = Num("Channel:", 0, 255, 1, false, 60); break;
                case 10:
                    nA = Num("Channel:", 0, 99, 1, false, 60);
                    nB = Num("Value:", 0, 65535, 0, false, 80);
                    nC = Num("WSC:", 0, 131071, wsc, false, 80);
                    Btn("Read", () => Adapt(0)); Btn("Test", () => Adapt(1)); Btn("Save", () => Adapt(2));
                    Note("Channel 0 = delete learned values.");
                    break;
                case 11:
                    nA = Num("Login code:", 0, 65535, KnownLogin(), false, 80);
                    nC = Num("WSC:", 0, 131071, KnownLogin() != 0 ? 222 : wsc, false, 80);
                    Note("Comfort 46 / locking 35: 19283, central electrics 09: 21318 (WSC 222) opens memory reads.");
                    break;
                case 20: case 21: case 22: case 25: case 26:
                    nA = Num("Address $", 0, 0xFFFF, 0, true, 80);
                    nB = Num("Bytes:", 1, 255, 8, false, 60);
                    if (func == 25) Note("Repeats until Esc.");
                    if (func == 22 && KnownLogin() != 0) Note("This module keeps its EEPROM on 26 (serial EEPROM), not 22.");
                    if (func == 26) Note("Comfort, locking and central electrics modules: login 11 first, 8 bytes max.");
                    break;
                case 23: case 27:
                    nA = Num("Address $", 0, 0xFFFF, 0, true, 80);
                    nB = Num("Value $", 0, 0xFF, 0, true, 60);
                    Note("Writes ONE byte into the module's EEPROM.");
                    break;
                case 24: nA = Num("Value $", 0, 0xFFFF, 0, true, 80); break;
                case 30:
                    pParams.Controls.Add(new Label { Text = "Memory:", AutoSize = true, Margin = new Padding(6, 7, 2, 0) });
                    cbMem = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
                    cbMem.Items.AddRange(new object[] { "ROM / EEPROM  (title 03)", "Serial EEPROM  (title 19)", "RAM  (title 01)" });
                    cbMem.SelectedIndex = KnownLogin() != 0 ? 1 : 0;
                    pParams.Controls.Add(cbMem);
                    nA = Num("From $", 0, 0xFFFF, 0, true, 70);
                    nB = Num("To $", 0, 0xFFFF, KnownLogin() != 0 ? 0x07FF : 0xFFFF, true, 70);
                    nC = Num("Bytes/request:", 1, 64, cfg.MemChunk, false, 50);
                    Note("Saves a .bin + .map for REA/Ghidra. Login (11) first if refused.");
                    break;
                case 31:
                    chkA = new CheckBox { Text = "Include ROM / EEPROM / RAM (slow: tens of minutes)", AutoSize = true, Checked = true, Margin = new Padding(6, 6, 2, 0) };
                    pParams.Controls.Add(chkA);
                    Note("ID, faults, groups 0-255, adaptation 1-99, memory -> one folder.");
                    break;
                case 99:
                    nA = Num("Title $", 0, 0xFF, 0x09, true, 60);
                    pParams.Controls.Add(new Label { Text = "Data (hex):", AutoSize = true, Margin = new Padding(6, 7, 2, 0) });
                    tData = new TextBox { Width = 250 };
                    pParams.Controls.Add(tData);
                    break;
                case 40: BuildPatchPanel(); break;
                case 42: BuildComfortPanel(); break;
                case 41:
                    pParams.Controls.Add(new Label { Text = "SKC (login code):", AutoSize = true, Margin = new Padding(6, 7, 2, 0) });
                    tSkc = new TextBox { Width = 60, UseSystemPasswordChar = true, MaxLength = 5 };
                    pParams.Controls.Add(tSkc);
                    Btn("From EEPROM dump...", SkcFromFile);
                    nA = Num("Keys to learn:", 1, 8, 2, false, 45);
                    pParams.SetFlowBreak(nA, true);
                    Btn("Check gate", () => KeyLearn(false));
                    Btn("Learn keys", () => KeyLearn(true));
                    Note("Connect to 17. No engine ECU: load a patch with key learning ticked (40) first.");
                    break;
            }
            pParams.ResumeLayout();
            PrefillFromId();
        }

        // ------------------------------------------------------------------ running functions

        bool NeedConnection()
        {
            if (Connected) return true;
            MessageBox.Show(this, "Connect to a control unit first.", "Not connected");
            return false;
        }

        bool Confirm(string what)
        {
            return MessageBox.Show(this, what + "\r\n\r\nContinue?", "Attention !", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        void StopFunction()
        {
            worker.StopLoop();
            Info("Stopped.");
        }

        void RunFunction()
        {
            if (func == 6) { Disconnect(); return; }
            if (!NeedConnection()) return;
            int a = nA != null ? (int)nA.Value : 0;
            int b = nB != null ? (int)nB.Value : 0;
            long c = nC != null ? (long)nC.Value : 0;
            switch (func)
            {
                case 1:
                    Out("01 - Control unit identification\r\n", true);
                    worker.Post(() => OutW(S.ReadId().ToString(), false));
                    break;
                case 2:
                    Out("02 - Stored error messages\r\n", true);
                    worker.Post(() =>
                    {
                        string t = Format.Faults(S.ReadFaults());
                        OutW(t, false);
                        if (log != null) log.Text("Faults: " + t.Replace("\r\n", " | "));
                    });
                    break;
                case 3:
                    worker.Post(() =>
                    {
                        List<Block> r = S.ActuatorStep();
                        string t = "Actuator diagnosis: ";
                        foreach (Block x in r)
                            t += x.IsNak ? "end / not allowed" : (x.Data.Length >= 2 ? string.Format("{0:D5}", (x.Data[0] << 8) | x.Data[1]) : Format.HexBytes(x.Data));
                        if (r.Count == 0) t += "(ACK)";
                        OutW(t + "\r\n", false);
                    });
                    break;
                case 4:
                case 8:
                    StartGroups(func == 4);
                    break;
                case 5:
                    if (!S.FaultsRead)
                    {
                        MessageBox.Show(this, "The error messages have not yet been checked,\r\nit cannot be deleted.\r\nPlease check error messages first (function 02).", "Attention !");
                        return;
                    }
                    worker.Post(() =>
                    {
                        List<Block> r = S.ClearFaults();
                        bool nak = false;
                        foreach (Block x in r) if (x.IsNak) nak = true;
                        OutW(nak ? "Error messages NOT deleted !\r\n" : "Error messages deleted.\r\n", false);
                    });
                    break;
                case 7:
                    if (!Confirm(string.Format("Encode control unit with coding {0:D5}, WSC {1:D5}.", a, b))) return;
                    worker.Post(() =>
                    {
                        List<Block> r = S.Code(a, b);
                        OutW("07 - Encode\r\n" + Format.Blocks(r) + (S.Id != null ? S.Id.ToString() : ""), true);
                    });
                    break;
                case 9:
                    worker.Post(() => OutW(string.Format("09 - Channel {0}: ", a) + Format.Blocks(S.SingleValue(a)), false));
                    break;
                case 10: Adapt(0); break;
                case 11:
                    worker.Post(() =>
                    {
                        List<Block> r = S.Login(a, c);
                        bool nak = false;
                        foreach (Block x in r) if (x.IsNak) nak = true;
                        OutW(string.Format("LOGIN    : {0}, workshop {1}  ->  {2}\r\n", a, c, nak ? "REFUSED (NAK)" : "accepted"), false);
                    });
                    break;
                case 20: MemRead(0x01, a, b, false); break;
                case 21: MemRead(0x03, a, b, false); break;
                case 22: MemRead(0x03, a, b, false); break;
                case 25: MemRead(0x01, a, b, true); break;
                case 26: MemRead(0x19, a, b, false); break;
                case 23:
                case 27:
                    int fn = func;
                    byte title = (byte)(fn == 23 ? 0x0C : 0x1A);
                    if (!Confirm(string.Format("Write ${0:X2} to EEPROM address ${1:X4} (title {2:X2}).\r\nA wrong value can disable the module.", b, a, title))) return;
                    worker.Post(() => OutW(string.Format("{0} W {1:D5} ${1:X4} : PS = ${2:X2}\r\n", fn, a, b) + Format.Blocks(S.WriteMemory(title, a, (byte)b)), false));
                    break;
                case 24:
                    worker.Post(() => OutW(string.Format("24 - User function ${0:X4}\r\n", a) + Format.Blocks(S.UserFunction(a)), false));
                    break;
                case 30: DumpMemory(); break;
                case 31: FullDump(); break;
                case 40: UploadPatch(); break;
                case 41: KeyLearn(false); break;
                case 42: ComfortRead(); break;
                case 99:
                    byte[] data;
                    try { data = ParseHex(tData.Text); } catch (FormatException) { MessageBox.Show(this, "Data must be hex bytes, e.g. 01 00 40"); return; }
                    if (!Confirm(string.Format("Send raw block title ${0:X2} data [{1}].", a, Format.HexBytes(data)))) return;
                    worker.Post(() => OutW(Format.Blocks(S.Raw((byte)a, data)), false));
                    break;
            }
        }

        static byte[] ParseHex(string s)
        {
            List<byte> l = new List<byte>();
            foreach (string p in s.Split(new char[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                l.Add(Convert.ToByte(p.TrimStart('$'), 16));
            return l.ToArray();
        }

        void StartGroups(bool basic)
        {
            Out("", true);
            int[] last = new int[] { -1 };
            worker.StartLoop(() =>
            {
                int g = liveGroup;
                if (last[0] >= 0 && g != last[0] && cfg.NewMWGroupPreAck) S.KeepAlive();
                last[0] = g;
                List<Block> r = S.ReadGroup(g, basic);
                StringBuilder sb = new StringBuilder();
                sb.AppendFormat("{0} - {1}   View group: {2:D3}   {3:HH:mm:ss.ff}\r\n\r\n", basic ? "04" : "08", basic ? "Basic settings" : "Read measured values", g, DateTime.Now);
                string[] fields = new string[0];
                foreach (Block x in r)
                {
                    if (x.IsNak) { sb.AppendLine("Unknown view group !"); continue; }
                    fields = Format.GroupFields(x, g, cfg.HexMWDisplay);
                    sb.Append(Format.GroupLines(x, g, cfg.HexMWDisplay));
                    sb.AppendLine().AppendLine("raw [" + x.Title.ToString("X2") + "] " + Format.HexBytes(x.Data));
                    ProtocolLog l = log;
                    if (l != null) l.Text(string.Format("MW group {0:D3}: {1}", g, string.Join(" | ", fields)));
                }
                string text = sb.ToString();
                string[] f = fields;
                Ui(() =>
                {
                    Out(text, true);
                    for (int i = 0; i < 4; i++) valueLabels[i].Text = i < f.Length ? f[i] : "";
                });
            });
        }

        void Adapt(int mode)   // 0 read, 1 test, 2 save
        {
            if (!NeedConnection()) return;
            int ch = (int)nA.Value, val = (int)nB.Value;
            long wsc = (long)nC.Value;
            if (mode == 2 && !Confirm(string.Format("Save adaptation channel {0} = {1}.", ch, val))) return;
            worker.Post(() =>
            {
                List<Block> r = mode == 0 ? S.AdaptRead(ch) : mode == 1 ? S.AdaptTest(ch, val) : S.AdaptSave(ch, val, wsc);
                StringBuilder sb = new StringBuilder();
                sb.Append(mode == 0 ? "Read  " : mode == 1 ? "Test  " : "Save  ");
                if (r.Count == 0) sb.Append("OK");
                foreach (Block x in r) sb.Append(Format.Adaptation(x));
                if (mode == 2 && r.Count > 0 && !r[0].IsNak) sb.Append(ch == 0 ? "   Learned values deleted." : "   Adaptation has been saved.");
                sb.AppendLine();
                OutW(sb.ToString(), false);
                if (log != null) log.Text(sb.ToString().Trim());
            });
        }

        void MemRead(byte title, int addr, int count, bool cyclic)
        {
            Action job = () =>
            {
                List<Block> r = S.ReadMemory(title, addr, count);
                List<byte> d = new List<byte>();
                bool nak = false;
                foreach (Block x in r) { if (x.IsNak) nak = true; else d.AddRange(x.Data); }
                string t = string.Format("{0} R {1:D5} ${1:X4} : {2}\r\n", Dumper.TitleFileTag(title), addr, nak ? "refused (" + NakText(r) + ")" : "")
                    + Format.HexDump(addr, d.ToArray());
                if (log != null) log.Text(t.TrimEnd());
                OutW(t, cyclic);
            };
            if (cyclic) worker.StartLoop(job); else { Out("", true); worker.Post(job); }
        }

        void DumpMemory()
        {
            byte[] titles = new byte[] { 0x03, 0x19, 0x01 };
            byte title = titles[cbMem.SelectedIndex];
            int from = (int)nA.Value, to = (int)nB.Value;
            if (to < from) { MessageBox.Show(this, "'To' must be >= 'From'."); return; }
            cfg.MemChunk = (int)nC.Value;
            SaveCfg();
            Out(string.Format("30 - Dump {0} ${1:X4}-${2:X4}, {3} bytes per request\r\n", Dumper.TitleFileTag(title), from, to, cfg.MemChunk), true);
            worker.Post(() =>
            {
                Dumper d = new Dumper(S, cfg);
                d.Progress = InfoW;
                d.Cancelled = () => worker.Cancel;
                bool[] ok;
                byte[] buf = d.ReadRange(title, from, to, out ok);
                string dir = d.ModuleFolder();
                string name = string.Format("{0}_{1:X4}-{2:X4}", Dumper.TitleFileTag(title), from, to);
                string bin = d.SaveBin(dir, name, from, buf, ok);
                int good = 0; foreach (bool o in ok) if (o) good++;
                OutW(string.Format("{0} of {1} bytes read.\r\nSaved: {2}\r\nMap:   {3}\r\n", good, ok.Length, bin, Path.ChangeExtension(bin, ".map")), false);
                if (good > 0) OutW("\r\nFirst bytes:\r\n" + Format.HexDump(from, Sub(buf, 0, Math.Min(256, buf.Length))), false);
                if (d.Aborted != null) throw new KLineException(d.Aborted);
            });
        }

        static byte[] Sub(byte[] a, int s, int n) { byte[] r = new byte[n]; Array.Copy(a, s, r, 0, n); return r; }

        void FullDump()
        {
            bool mem = chkA.Checked;
            Out("31 - Full module dump\r\n", true);
            worker.Post(() =>
            {
                Dumper d = new Dumper(S, cfg);
                d.Progress = s => { InfoW(s); };
                d.Cancelled = () => worker.Cancel;
                string dir = d.FullDump(mem);
                OutW("Saved to " + dir + "\r\n" + File.ReadAllText(Path.Combine(dir, "report.txt")), false);
            });
        }

        // ------------------------------------------------------------------ 40 / 41: VDO cluster patches, key learning

        void BuildPatchPanel()
        {
            chkSweep = new CheckBox { Text = "Fast needle sweep", AutoSize = true, Checked = true, Margin = new Padding(6, 6, 8, 0) };
            chkClock = new CheckBox { Text = "Clock over CAN:", AutoSize = true, Checked = true, Margin = new Padding(6, 6, 2, 0) };
            cbBus = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 290 };
            cbBus.Items.AddRange(new object[] { "Comfort CAN (send on ID $6E7, 100 kbit/s)", "Powertrain CAN (send on ID $6C0, 500 kbit/s)", "Both buses (powertrain $010, comfort $6E7)" });
            cbBus.SelectedIndex = 0;
            chkKeys = new CheckBox { Text = "Key learning without engine ECU", AutoSize = true, Checked = true, Margin = new Padding(12, 6, 2, 0) };
            pParams.Controls.Add(chkSweep); pParams.Controls.Add(chkClock); pParams.Controls.Add(cbBus); pParams.Controls.Add(chkKeys);
            pParams.SetFlowBreak(chkKeys, true);
            chkWelcome = new CheckBox { Text = "Welcome at ignition-on:", AutoSize = true, Checked = true, Margin = new Padding(6, 6, 2, 0) };
            pParams.Controls.Add(chkWelcome);
            pParams.Controls.Add(new Label { Text = "mileage, right (6)", AutoSize = true, Margin = new Padding(2, 7, 2, 0) });
            tOdo = new TextBox { Width = 70, MaxLength = 6, Text = ClusterImages.DefaultOdo.Trim(), Font = new Font("Consolas", 10f) };
            pParams.Controls.Add(tOdo);
            pParams.Controls.Add(new Label { Text = "clock, left (4)", AutoSize = true, Margin = new Padding(6, 7, 2, 0) });
            tClk = new TextBox { Width = 50, MaxLength = 4, Text = ClusterImages.DefaultClock.Trim(), Font = new Font("Consolas", 10f) };
            pParams.Controls.Add(tClk);
            Btn("Save image...", SavePatchImage);
            Btn("Restore backup...", RestorePatchBackup);
            Btn("Switch all patches off", SwitchOffPatches);
            lImg = new Label { AutoSize = true, Margin = new Padding(6, 6, 2, 0), ForeColor = Color.DarkBlue };
            pParams.SetFlowBreak(pParams.Controls[pParams.Controls.Count - 1], true);
            pParams.Controls.Add(lImg);
            EventHandler upd = delegate { UpdatePatchLabel(); };
            chkSweep.CheckedChanged += upd; chkClock.CheckedChanged += upd; chkWelcome.CheckedChanged += upd; chkKeys.CheckedChanged += upd;
            cbBus.SelectedIndexChanged += upd; tOdo.TextChanged += upd; tClk.TextChanged += upd;
            UpdatePatchLabel();
        }

        /// <summary>The image for the ticked options, with the welcome text put in. null + why if not possible.</summary>
        byte[] MakePatchImage(out ClusterImage pick, out string why)
        {
            pick = null; why = null;
            bool clock = chkClock.Checked, welcome = clock && chkWelcome.Checked;
            int bus = clock ? cbBus.SelectedIndex + 1 : 0;
            if (bus == 1) bus = 2; else if (bus == 2) bus = 1;          // list order: comfort, powertrain, both
            cbBus.Enabled = clock; chkWelcome.Enabled = clock; tOdo.Enabled = tClk.Enabled = welcome;
            if (!chkSweep.Checked && !clock && !chkKeys.Checked) { why = "Nothing ticked. To remove every patch use 'Switch all patches off'."; return null; }
            foreach (ClusterImage ci in ClusterImages.All)
                if (ci.Sweep == chkSweep.Checked && ci.Bus == bus && ci.Welcome == welcome && ci.KeyLearn == chkKeys.Checked) pick = ci;
            if (pick == null)
            {
                why = "This combination does not fit the cluster (6 patch slots, 778 bytes)." +
                      (bus == 3 && welcome && chkSweep.Checked ? " Both buses + sweep + welcome needs 7 slots: pick one bus." : "");
                return null;
            }
            byte[] img = pick.Bytes;
            if (welcome)
            {
                byte[] g;
                if (!Glyphs(tOdo.Text.PadRight(6), 6, out g, out why)) return null;      // mileage display (right): left-aligned
                Array.Copy(g, 0, img, pick.TextOffset, 6);
                if (!Glyphs(tClk.Text.PadLeft(4), 4, out g, out why)) return null;       // clock display (left): right-aligned
                Array.Copy(g, 0, img, pick.TextOffset + 6, 4);
                VdoCluster.FixChecksum(img);
            }
            why = VdoCluster.ImageProblem(img);
            return why == null ? img : null;
        }

        /// <summary>Text to 7-segment glyphs (a = bit 0 ... g = bit 6). Letters without a glyph in one case use the other.</summary>
        static bool Glyphs(string text, int n, out byte[] g, out string why)
        {
            g = new byte[n]; why = null;
            if (text.Length > n) { why = "Text too long: " + n + " characters at most."; return false; }
            for (int i = 0; i < n; i++)
            {
                char c = text[i];
                byte v;
                if (!ClusterImages.Segments.TryGetValue(c, out v) && !ClusterImages.Segments.TryGetValue(char.ToUpperInvariant(c), out v)
                    && !ClusterImages.Segments.TryGetValue(char.ToLowerInvariant(c), out v))
                { why = "'" + c + "' cannot be shown on a 7-segment digit. Use letters, digits, space, - or _."; return false; }
                g[i] = v;
            }
            return true;
        }

        void UpdatePatchLabel()
        {
            if (lImg == null) return;
            ClusterImage ci; string why;
            byte[] img = MakePatchImage(out ci, out why);
            if (img == null) { lImg.Text = why; lImg.ForeColor = Color.DarkRed; return; }
            lImg.ForeColor = Color.DarkBlue;
            lImg.Text = string.Format("Image: {0}  -  {1} bytes, {2} of 6 slots, SHA {3}.  Run (F5) uploads it (backup first).",
                ci.Name, img.Length, (img[1] & 0x7F) >> 2, VdoCluster.Sha8(img));
        }

        void UploadPatch()
        {
            ClusterImage ci; string why;
            byte[] img = MakePatchImage(out ci, out why);
            if (img == null) { MessageBox.Show(this, why, "Cluster patch"); return; }
            if (S.Address != 0x17) { MessageBox.Show(this, "Connect to address 17 (instrument cluster) first.", "Cluster patch"); return; }
            if (!Confirm(string.Format("Write the patch '{0}' ({1} bytes, SHA {2}) into the cluster EEPROM $04F6-$07FF.\r\n\r\n" +
                "The current patch area is backed up first. The patch is switched off while writing and its checksum is written last.\r\n" +
                "Afterwards pull the cluster fuse (or the battery) for about 10 s so the cluster loads it.", ci.Name, img.Length, VdoCluster.Sha8(img)))) return;
            Out("40 - Cluster patch: " + ci.Name + "\r\n", true);
            worker.Post(() => new VdoCluster(S, cfg, t => OutW(t, false)).Upload(img, false, () => worker.Cancel));
        }

        void SavePatchImage()
        {
            ClusterImage ci; string why;
            byte[] img = MakePatchImage(out ci, out why);
            if (img == null) { MessageBox.Show(this, why, "Cluster patch"); return; }
            using (SaveFileDialog d = new SaveFileDialog { FileName = "cluster_patch_" + VdoCluster.Sha8(img) + ".bin", Filter = "Patch image|*.bin" })
                if (d.ShowDialog(this) == DialogResult.OK) { File.WriteAllBytes(d.FileName, img); Info("Saved " + d.FileName); }
        }

        void RestorePatchBackup()
        {
            if (!NeedConnection()) return;
            byte[] img;
            using (OpenFileDialog d = new OpenFileDialog { Filter = "Patch backup or image|*.bin", InitialDirectory = cfg.DumpRoot })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                img = File.ReadAllBytes(d.FileName);
            }
            bool full = img.Length == VdoCluster.PatchHi - VdoCluster.PatchLo + 1;
            string why = VdoCluster.ImageProblem(img);
            if (why != null && !full) { MessageBox.Show(this, "Not a patch image or a $04F6-$07FF backup: " + why, "Restore"); return; }
            if (!Confirm(string.Format("Write this file ({0} bytes, SHA {1}) into the cluster EEPROM $04F6-$07FF.", img.Length, VdoCluster.Sha8(img)))) return;
            Out("40 - Restore cluster patch area\r\n", true);
            worker.Post(() => new VdoCluster(S, cfg, t => OutW(t, false)).Upload(img, full, () => worker.Cancel));
        }

        void SwitchOffPatches()
        {
            if (!NeedConnection()) return;
            if (!Confirm("Switch every cluster patch off ($04F6 := $04F7). The patch area is backed up first.")) return;
            Out("40 - Switch all cluster patches off\r\n", true);
            worker.Post(() => new VdoCluster(S, cfg, t => OutW(t, false)).SwitchOff());
        }

        void SkcFromFile()
        {
            using (OpenFileDialog d = new OpenFileDialog { Filter = "Full cluster EEPROM dump ($0000-$07FF)|*.bin", InitialDirectory = cfg.DumpRoot })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                int skc = VdoCluster.SkcFromDump(File.ReadAllBytes(d.FileName));
                if (skc < 0) { MessageBox.Show(this, "No SKC found: the three copies at $010A/$010C/$010E do not agree, or the file is not a full EEPROM dump.", "SKC"); return; }
                tSkc.Text = skc.ToString("D5");
                Info("SKC taken from the dump (hidden).");
            }
        }

        void KeyLearn(bool learn)
        {
            if (!NeedConnection()) return;
            int skc;
            if (!int.TryParse(tSkc.Text.Trim(), out skc) || skc < 0 || skc > 9999) { MessageBox.Show(this, "Enter the cluster's SKC (4 digits), or take it from an EEPROM dump.", "Key learning"); return; }
            int n = learn ? (int)nA.Value : 0;
            if (learn && !Confirm(string.Format("Start key learning for {0} key(s) (adaptation channel 21 = {0}).\r\n" +
                "This clears the learned keys: have ALL {0} keys with you. The login is sent once.", n))) return;
            Out(learn ? "41 - Learn " + n + " key(s)\r\n" : "41 - Check the key learning gate\r\n", true);
            worker.Post(() => new VdoCluster(S, cfg, t => OutW(t, false)).Keys(skc, n));
        }

        // ------------------------------------------------------------------ 42: comfort module and door settings

        void BuildComfortPanel()
        {
            Btn("Read settings", ComfortRead);
            Btn("Apply changes...", ComfortApply);
            Btn("Restore backup...", ComfortRestore);
            Note("Connect to 46. Ignition on. Only the bits read from the firmware are offered; hover for details.");
            optBoxes = new List<CheckBox>();
            string group = null;
            foreach (ComfortOption o in ComfortSettings.All)
            {
                if (o.Group != group)
                {
                    group = o.Group;
                    pParams.SetFlowBreak(pParams.Controls[pParams.Controls.Count - 1], true);
                    pParams.Controls.Add(new Label { Text = group + ":", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(6, 8, 4, 0) });
                }
                CheckBox c = new CheckBox { Text = o.Text + (o.Conf == "H" ? "" : " (" + o.Conf + ")"), AutoSize = true, Enabled = false, Tag = o, Margin = new Padding(6, 6, 8, 0) };
                tips.SetToolTip(c, o.Hint + (o.Conf == "M" ? "\r\nM = the code path is clear, the real-world name is inferred." : ""));
                c.CheckedChanged += delegate { UpdateComfortLabel(); };
                optBoxes.Add(c);
                pParams.Controls.Add(c);
            }
            pParams.SetFlowBreak(pParams.Controls[pParams.Controls.Count - 1], true);
            lComfort = new Label { AutoSize = true, Margin = new Padding(6, 8, 2, 0), ForeColor = Color.DarkBlue, Text = "Not read yet. Run (F5) or 'Read settings'." };
            pParams.Controls.Add(lComfort);
        }

        Dictionary<ComfortOption, bool> ComfortWanted()
        {
            Dictionary<ComfortOption, bool> w = new Dictionary<ComfortOption, bool>();
            if (optBoxes == null) return w;
            foreach (CheckBox c in optBoxes) if (c.Enabled) w[(ComfortOption)c.Tag] = c.Checked;
            return w;
        }

        void UpdateComfortLabel()
        {
            if (lComfort == null || optBoxes == null || comfort == null) return;
            int n = 0;
            foreach (CheckBox c in optBoxes)
            {
                bool? st = comfort.State((ComfortOption)c.Tag);
                bool changed = st != null && c.Enabled && c.Checked != st.Value;
                if (changed) n++;
                c.Font = new Font(Font, changed ? FontStyle.Bold : FontStyle.Regular);
            }
            lComfort.ForeColor = n > 0 ? Color.DarkRed : Color.DarkBlue;
            lComfort.Text = n > 0 ? n + " change(s) ticked (bold). 'Apply changes...' shows the exact bytes before anything is written."
                                  : "Shown as read from the car. Tick or untick, then 'Apply changes...'.";
        }

        void ShowComfort(ComfortSettings cs)
        {
            if (optBoxes == null) return;
            comfort = cs;
            foreach (CheckBox c in optBoxes)
            {
                bool? st = cs.State((ComfortOption)c.Tag);
                c.Enabled = st != null;
                c.Checked = st == true;
            }
            UpdateComfortLabel();
        }

        void ComfortRead()
        {
            if (!NeedConnection()) return;
            Out("42 - Comfort and door settings: read\r\n", true);
            worker.Post(() =>
            {
                ComfortSettings cs = new ComfortSettings(S, cfg, t => OutW(t, false));
                if (!cs.ReadAll()) return;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine(string.Format("CCM $1100-$1117: {0}", Format.HexBytes(cs.Ccm)));
                foreach (var kv in cs.Door) sb.AppendLine(string.Format("{0} coding $x01F/$x04C/$x079: {1}", ComfortSettings.DoorName(kv.Key), Format.HexBytes(kv.Value)));
                foreach (string pr in cs.Problems) sb.AppendLine("Note: " + pr);
                foreach (ComfortOption o in ComfortSettings.All)
                {
                    bool? st = cs.State(o);
                    sb.AppendLine(string.Format("  {0,-4} {1}", st == null ? "?" : st.Value ? "ON" : "off", o.Text));
                }
                OutW(sb.ToString(), false);
                if (log != null) log.Text("Comfort settings read: CCM " + Format.HexBytes(cs.Ccm));
                Ui(() => ShowComfort(cs));
            });
        }

        void ComfortApply()
        {
            if (!NeedConnection()) return;
            if (comfort == null || optBoxes == null) { MessageBox.Show(this, "Read the settings first.", "Comfort settings"); return; }
            Dictionary<ComfortOption, bool> want = ComfortWanted();
            string why;
            ComfortSettings.Plan p = comfort.MakePlan(want, out why);
            if (p == null) { MessageBox.Show(this, why, "Comfort settings"); return; }
            if (p.Empty) { MessageBox.Show(this, "Nothing changed.", "Comfort settings"); return; }
            string desc = comfort.Describe(p);
            if (!Confirm("Write these settings:\r\n\r\n" + desc + "\r\nThe whole CCM EEPROM (and each door touched) is backed up first. Every byte is read back. " +
                "If the car's values differ from this list when it is read again, nothing is written.")) return;
            Out("42 - Comfort and door settings: apply\r\n" + desc + "\r\n", true);
            worker.Post(() =>
            {
                ComfortSettings cs = new ComfortSettings(S, cfg, t => OutW(t, false));
                cs.Apply(want, desc);
                if (log != null) log.Text("Comfort settings apply: " + desc.Replace("\r\n", " | "));
                if (cs.Ccm != null) Ui(() => ShowComfort(cs));
            });
        }

        void ComfortRestore()
        {
            if (!NeedConnection()) return;
            byte[] bak; string file;
            using (OpenFileDialog d = new OpenFileDialog { Filter = "Settings backup (COMFORT_M1 / DOOR_M2 / DOOR_M3 ..._BACKUP_before_settings.bin)|*.bin", InitialDirectory = cfg.DumpRoot })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                file = d.FileName; bak = File.ReadAllBytes(file);
            }
            int m = ComfortSettings.BackupModule(file, bak);
            if (m < 0) { MessageBox.Show(this, "Not a backup made by this page (512 bytes, name with _M1_, _M2_ or _M3_).", "Restore"); return; }
            Out("42 - Restore settings from " + Path.GetFileName(file) + "\r\n", true);
            worker.Post(() =>
            {
                ComfortSettings cs = new ComfortSettings(S, cfg, t => OutW(t, false));
                if (!cs.ReadAll()) return;
                string desc = cs.DescribeRestore(m, bak);
                Ui(() =>
                {
                    if (!Confirm("Put back the option bytes of the " + (m == 1 ? "comfort module" : ComfortSettings.DoorName(m)) + " from the backup (only the bytes this page manages):\r\n\r\n" + desc)) return;
                    worker.Post(() =>
                    {
                        cs.Restore(m, bak);
                        if (cs.ReadAll()) Ui(() => ShowComfort(cs));
                    });
                });
            });
        }

        // ------------------------------------------------------------------ log, settings, keys

        void OpenLog()
        {
            using (SaveFileDialog d = new SaveFileDialog { FileName = "VD.LOG", Filter = "Log files|*.log;*.LOG|All files|*.*", OverwritePrompt = false })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                CloseLog();
                log = new ProtocolLog(d.FileName, cfg);
                Info("Log: " + d.FileName);
            }
        }

        void CloseLog()
        {
            if (log == null) return;
            ProtocolLog l = log; log = null; l.Dispose();
            Info("Log closed.");
        }

        void LogComment()
        {
            if (log == null) { MessageBox.Show(this, "Open a log first."); return; }
            string t = Prompt("Enter comment in log file", "Comment text:");
            if (!string.IsNullOrEmpty(t)) log.Text("COMMENT: " + t);
        }

        string Prompt(string title, string label)
        {
            using (Form f = new Form { Text = title, Width = 420, Height = 140, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false })
            {
                TextBox t = new TextBox { Left = 10, Top = 30, Width = 380 };
                Button ok = new Button { Text = "OK", Left = 230, Top = 60, DialogResult = DialogResult.OK };
                Button cancel = new Button { Text = "Cancel", Left = 315, Top = 60, DialogResult = DialogResult.Cancel };
                f.Controls.Add(new Label { Text = label, Left = 10, Top = 8, AutoSize = true });
                f.Controls.Add(t); f.Controls.Add(ok); f.Controls.Add(cancel);
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }

        void ShowSettings()
        {
            using (Form f = new Form { Text = "Configuration", Width = 520, Height = 620, StartPosition = FormStartPosition.CenterParent })
            {
                PropertyGrid g = new PropertyGrid { Dock = DockStyle.Fill, SelectedObject = new SettingsView(cfg), ToolbarVisible = false };
                Button ok = new Button { Text = "Save", Dock = DockStyle.Bottom, Height = 32, DialogResult = DialogResult.OK };
                f.Controls.Add(g); f.Controls.Add(ok);
                f.ShowDialog(this);
                SaveCfg();
                if (worker.Session != null) worker.Session.Io.Echo = cfg.KLineEcho;
                SelectFunction(lbFunc.SelectedIndex);
            }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { StopFunction(); e.Handled = true; }
            else if (e.KeyCode == Keys.F5) { RunFunction(); e.Handled = true; }
            else if (e.Alt && e.KeyCode == Keys.X) { Close(); e.Handled = true; }
            else if (e.Alt && e.KeyCode == Keys.R) { Disconnect(); e.Handled = true; }   // VDS-PRO <ALT> R ... Reset
        }

        const string CableTips =
            "Use a 'dumb' USB K-line cable (VAG KKL 409.1 type, FTDI FT232R chip is best).\r\n" +
            "ELM327 and HEX-USB/CAN cables do NOT work - they cannot do KW1281.\r\n\r\n" +
            "FTDI cables: Device Manager > Ports > USB Serial Port > Port Settings > Advanced >\r\n" +
            "set 'Latency Timer' to 1 ms. Without it every byte waits up to 16 ms and some modules drop the link.\r\n\r\n" +
            "Ignition ON. If you see 'No echo from the cable', the K-line has no 12 V (check pin 16 / pin 4).\r\n" +
            "If the sync byte never arrives, try other baud rates in Configuration (9600, 10400, 4800, 1200).";

        static string About
        {
            get
            {
                return "VDS-USB " + Version + "\r\n\r\n" +
                    "KW1281 diagnostics for USB K-line cables, modelled on VDS-PRO\r\n" +
                    "(Glindemann Marketingservice, 1998).\r\n\r\n" +
                    "The same functions and numbering, on Windows,\r\n" +
                    "plus memory dumps to .bin files.";
            }
        }
    }

    /// <summary>PropertyGrid view of the settings.</summary>
    class SettingsView
    {
        readonly Config c;
        public SettingsView(Config c) { this.c = c; }

        [Category("1 Connection"), Description("Try the baud rates below in turn (USB cables cannot measure the sync byte like the DOS version did).")]
        public bool BaudAutoDetect { get { return c.BaudAuto; } set { c.BaudAuto = value; } }
        [Category("1 Connection")] public int BaudFixed { get { return c.BaudFixed; } set { c.BaudFixed = value; } }
        [Category("1 Connection")] public int BaudTry1 { get { return c.BaudTry[0]; } set { c.BaudTry[0] = value; } }
        [Category("1 Connection")] public int BaudTry2 { get { return c.BaudTry[1]; } set { c.BaudTry[1] = value; } }
        [Category("1 Connection")] public int BaudTry3 { get { return c.BaudTry[2]; } set { c.BaudTry[2] = value; } }
        [Category("1 Connection")] public int BaudTry4 { get { return c.BaudTry[3]; } set { c.BaudTry[3] = value; } }
        [Category("1 Connection")] public int BaudTry5 { get { return c.BaudTry[4]; } set { c.BaudTry[4] = value; } }
        [Category("1 Connection")] public int BaudTry6 { get { return c.BaudTry[5]; } set { c.BaudTry[5] = value; } }
        [Category("1 Connection")] public int ConnectRetries { get { return c.ConnectRetries; } set { c.ConnectRetries = Math.Max(1, value); } }
        [Category("1 Connection"), Description("Dumb K-line cables read back every byte they send. Leave on for KKL cables.")]
        public bool CableEchoes { get { return c.KLineEcho; } set { c.KLineEcho = value; } }
        [Category("1 Connection"), Description("VDS-PRO used DTR off, RTS on. Some cables need DTR on for power.")]
        public bool DTR { get { return c.Dtr; } set { c.Dtr = value; } }
        [Category("1 Connection")] public bool RTS { get { return c.Rts; } set { c.Rts = value; } }

        [Category("2 Protocol (microseconds)"), Description(">= 400 msec before stimulation")] public int t_r0 { get { return c.t_r0_usec; } set { c.t_r0_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description("25 .. 50 msec answer on Keybyte 2")] public int t_r4 { get { return c.t_r4_usec; } set { c.t_r4_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description("1 .. 50 msec inter-byte time")] public int t_r6 { get { return c.t_r6_usec; } set { c.t_r6_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description("1 .. 50 msec inter-byte time ACK")] public int t_r6_ack { get { return c.t_r6_ack_usec; } set { c.t_r6_ack_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description("<= 200 msec data timeout in block")] public int t_r6max { get { return c.t_r6max_usec; } set { c.t_r6max_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description("1 .. 1100 msec inter-block time")] public int t_rb { get { return c.t_rb_usec; } set { c.t_rb_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description("1 .. 1100 msec inter-block time ACK")] public int t_rb_ack { get { return c.t_rb_ack_usec; } set { c.t_rb_ack_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description("1 .. 1100 msec inter-block time Idle")] public int t_rb_idle { get { return c.t_rb_idle_usec; } set { c.t_rb_idle_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description("> 1100 msec inter-block timeout")] public int t_rbmax { get { return c.t_rbmax_usec; } set { c.t_rbmax_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description(">= 231 msec timeout stimulation")] public int t_rkmax { get { return c.t_rkmax_usec; } set { c.t_rkmax_usec = value; } }
        [Category("2 Protocol (microseconds)"), Description("ACK between different measured value groups (AG4)")] public bool NewMWGroupPreAck { get { return c.NewMWGroupPreAck; } set { c.NewMWGroupPreAck = value; } }

        [Category("3 Display")] public bool LargeMeasuredValues { get { return c.HugeMWDisplay; } set { c.HugeMWDisplay = value; } }
        [Category("3 Display")] public bool Group0Hexadecimal { get { return c.HexMWDisplay; } set { c.HexMWDisplay = value; } }

        [Category("4 Log / dumps"), Description("HexDump or Symbolic")] public string LogMode { get { return c.LogMode; } set { c.LogMode = value; } }
        [Category("4 Log / dumps"), Description("NoStamp, Sec100, Minutes or DateTime")] public string LogTimeStamp { get { return c.LogTimeStamp; } set { c.LogTimeStamp = value; } }
        [Category("4 Log / dumps"), Description("Overwrite or Append")] public string LogFileMode { get { return c.LogFileMode; } set { c.LogFileMode = value; } }
        [Category("4 Log / dumps"), Description("Bytes per memory-read request (1-64). Lower it if the module refuses big reads.")] public int MemChunk { get { return c.MemChunk; } set { c.MemChunk = Math.Max(1, Math.Min(64, value)); } }
        [Category("4 Log / dumps"), Description("Folder for dumps. Empty = 'Dumps' next to the exe.")] public string DumpFolder { get { return c.DumpFolder; } set { c.DumpFolder = value ?? ""; } }
    }
}
