using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CpuNabiz
{
    public class AppProfile
    {
        public string Name { get; set; }
        public double AvgCpuPct { get; set; }
        public double PeakCpuPct { get; set; }
        public double AvgRamMB { get; set; }
        public double PeakRamMB { get; set; }
        public int Samples { get; set; }
        public int SpikeCount { get; set; }
        public string LastSeen { get; set; }
        public string Note { get; set; }
    }

    public class SpikeEvent
    {
        public string Timestamp { get; set; }
        public double TotalCpu { get; set; }
        public double TotalRamPct { get; set; }
        public string TopApp { get; set; }
        public double TopAppCpu { get; set; }
        public string Message { get; set; }
    }

    public class HistoryData
    {
        public Dictionary<string, AppProfile> Apps { get; set; }
        public List<SpikeEvent> Spikes { get; set; }
        public double[] HourlyCpuSum { get; set; }
        public int[] HourlyCount { get; set; }
        public int TotalSamples { get; set; }
        public string FirstRun { get; set; }
        public string LastSaved { get; set; }

        public HistoryData()
        {
            Apps = new Dictionary<string, AppProfile>(StringComparer.OrdinalIgnoreCase);
            Spikes = new List<SpikeEvent>();
            HourlyCpuSum = new double[24];
            HourlyCount = new int[24];
            TotalSamples = 0;
            FirstRun = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            LastSaved = FirstRun;
        }
    }

    public class LiveAppStat
    {
        public string Name { get; set; }
        public int ProcessCount { get; set; }
        public double CpuPct { get; set; }
        public double RamMB { get; set; }
        public List<int> Pids { get; set; }

        public LiveAppStat()
        {
            Pids = new List<int>();
        }
    }

    public class TipItem
    {
        public string Title { get; set; }
        public string Effect { get; set; }
        public string Severity { get; set; } // "high", "mid", "low"
        public string ActionType { get; set; } // "kill", "taskmgr", "startup", "restart", "none"
        public string ActionTarget { get; set; }
        public string ButtonText { get; set; }
    }

    static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
            public ulong ToUInt64()
            {
                return (((ulong)dwHighDateTime) << 32) | dwLowDateTime;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX()
            {
                this.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool DestroyIcon(IntPtr handle);
    }

    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(18, 22, 30);
        public static readonly Color Card = Color.FromArgb(26, 32, 44);
        public static readonly Color CardAlt = Color.FromArgb(32, 40, 54);
        public static readonly Color Border = Color.FromArgb(48, 58, 78);
        public static readonly Color Text = Color.FromArgb(236, 241, 248);
        public static readonly Color Muted = Color.FromArgb(148, 163, 184);
        public static readonly Color Accent = Color.FromArgb(56, 189, 248);
        public static readonly Color Good = Color.FromArgb(52, 211, 153);
        public static readonly Color Active = Color.FromArgb(56, 189, 248);
        public static readonly Color Warn = Color.FromArgb(251, 191, 36);
        public static readonly Color Bad = Color.FromArgb(248, 113, 113);

        public static Color ForLoad(double cpuPct)
        {
            if (cpuPct >= 80) return Bad;
            if (cpuPct >= 60) return Warn;
            if (cpuPct >= 40) return Active;
            return Good;
        }

        public static Color NotchBgForLoad(double cpuPct)
        {
            if (cpuPct >= 80) return Color.FromArgb(46, 14, 18);   // deep crimson tint
            if (cpuPct >= 60) return Color.FromArgb(40, 29, 10);   // warm amber tint
            if (cpuPct >= 40) return Color.FromArgb(12, 24, 38);   // subtle blue tint
            return Color.FromArgb(10, 12, 16);                     // sleek neutral dark
        }

        public static string StatusText(double cpuPct)
        {
            if (cpuPct >= 80) return "Kritik — Müdahale Et!";
            if (cpuPct >= 60) return "Yüksek — İncele";
            if (cpuPct >= 40) return "Normal Yük";
            return "Rahat";
        }

        public static string ShortBadgeTag(double cpuPct)
        {
            if (cpuPct >= 80) return " !!";
            if (cpuPct >= 60) return " !";
            return "";
        }
    }

    public class SparklinePanel : Panel
    {
        private List<double> values = new List<double>();
        public SparklinePanel()
        {
            this.DoubleBuffered = true;
            this.BackColor = Theme.Card;
        }

        public void SetValues(List<double> vals)
        {
            this.values = new List<double>(vals);
            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = this.Width;
            int h = this.Height;
            using (Pen borderPen = new Pen(Theme.Border, 1))
            {
                g.DrawRectangle(borderPen, 0, 0, w - 1, h - 1);
            }

            // Grid lines at 25, 50, 75%
            using (Pen gridPen = new Pen(Color.FromArgb(35, 148, 163, 184), 1))
            {
                gridPen.DashStyle = DashStyle.Dot;
                g.DrawLine(gridPen, 1, h * 0.25f, w - 2, h * 0.25f);
                g.DrawLine(gridPen, 1, h * 0.50f, w - 2, h * 0.50f);
                g.DrawLine(gridPen, 1, h * 0.75f, w - 2, h * 0.75f);
            }

            if (values == null || values.Count < 2)
            {
                using (Font f = new Font("Segoe UI", 8f))
                using (Brush b = new SolidBrush(Theme.Muted))
                {
                    g.DrawString("Grafik verisi toplanıyor...", f, b, 10, h / 2 - 7);
                }
                return;
            }

            double latest = values[values.Count - 1];
            Color lineColor = Theme.ForLoad(latest);

            PointF[] pts = new PointF[values.Count];
            for (int i = 0; i < values.Count; i++)
            {
                float x = 4 + (float)i * (w - 8) / (float)Math.Max(1, values.Count - 1);
                double clamped = Math.Max(0, Math.Min(100, values[i]));
                float y = (h - 6) - (float)(clamped / 100.0) * (h - 14);
                pts[i] = new PointF(x, y);
            }

            using (GraphicsPath fillPath = new GraphicsPath())
            {
                fillPath.AddLines(pts);
                fillPath.AddLine(pts[pts.Length - 1].X, h - 2, pts[0].X, h - 2);
                fillPath.CloseFigure();
                using (LinearGradientBrush fill = new LinearGradientBrush(
                    new Rectangle(0, 0, w, h),
                    Color.FromArgb(75, lineColor),
                    Color.FromArgb(5, lineColor),
                    LinearGradientMode.Vertical))
                {
                    g.FillPath(fill, fillPath);
                }
            }

            using (Pen pen = new Pen(lineColor, 2f))
            {
                g.DrawLines(pen, pts);
            }

            using (Font f = new Font("Segoe UI", 7f))
            using (Brush b = new SolidBrush(Theme.Muted))
            {
                g.DrawString("%100", f, b, 4, 2);
                g.DrawString("%50", f, b, 4, h * 0.5f - 7);
                g.DrawString("Son 2 dk", f, b, w - 50, h - 14);
            }
        }
    }

    public class MainDashboard : Form
    {
        private AppController controller;
        private Button[] tabButtons;
        private Panel[] tabPanels;
        private int activeTab = 0;

        // Header
        private Label lblHeaderCpu;
        private Label lblHeaderRam;
        private Label lblHeaderStatus;
        private Button btnPin;
        private Button btnCloseHide;

        // Tab 0: Live
        private SparklinePanel sparkline;
        private Panel liveAppsHost;
        private Label lblLiveMeta;

        // Tab 1: Simulator
        private ComboBox cmbSimApp;
        private RadioButton rbSimOpen;
        private RadioButton rbSimClose;
        private Label lblSimSummary;
        private Label lblSimAdvice;
        private Panel simBarCurrent;
        private Panel simBarProjected;
        private Label lblSimBarCurText;
        private Label lblSimBarProjText;
        private Label lblSimRamProj;

        // Tab 2: History
        private ListView lvHistory;
        private ListView lvSpikes;
        private Label lblPeakHour;

        // Tab 3: Tips
        private FlowLayoutPanel flpTips;

        private Panel headerAccentLine;

        public bool IsPinned { get; private set; }

        public MainDashboard(AppController ctrl)
        {
            this.controller = ctrl;
            this.IsPinned = false;
            this.Text = "CPU Nabız — Akıllı Performans İzleyici";
            this.Size = new Size(490, 560);
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.BackColor = Theme.Bg;
            this.ForeColor = Theme.Text;
            this.Font = new Font("Segoe UI", 9f);
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.DoubleBuffered = true;
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildUI();
            this.Paint += new PaintEventHandler(OnFormPaint);
            this.Deactivate += new EventHandler(OnFormDeactivate);
        }

        private void OnFormPaint(object sender, PaintEventArgs e)
        {
            using (Pen p = new Pen(Theme.Border, 1))
            {
                e.Graphics.DrawRectangle(p, 0, 0, this.Width - 1, this.Height - 1);
            }
        }

        private void OnFormDeactivate(object sender, EventArgs e)
        {
            if (!IsPinned && this.Visible)
            {
                this.Hide();
            }
        }

        public void PositionBelowBadge(Rectangle badgeBounds)
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = badgeBounds.Left + (badgeBounds.Width - this.Width) / 2;
            int y = badgeBounds.Bottom + 6;
            if (x < wa.Left + 8) x = wa.Left + 8;
            if (x + this.Width > wa.Right - 8) x = wa.Right - this.Width - 8;
            if (y + this.Height > wa.Bottom - 8) y = Math.Max(wa.Top + 8, badgeBounds.Top - this.Height - 6);
            this.Location = new Point(x, y);
        }

        private void BuildUI()
        {
            // Top bar
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 68;
            header.BackColor = Theme.Card;
            this.Controls.Add(header);

            Label lblTitle = new Label();
            lblTitle.Text = "CPU Nabız";
            lblTitle.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold);
            lblTitle.ForeColor = Theme.Text;
            lblTitle.Location = new Point(14, 10);
            lblTitle.AutoSize = true;
            header.Controls.Add(lblTitle);

            lblHeaderStatus = new Label();
            lblHeaderStatus.Text = "Hazırlanıyor...";
            lblHeaderStatus.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblHeaderStatus.ForeColor = Theme.Good;
            lblHeaderStatus.Location = new Point(106, 14);
            lblHeaderStatus.AutoSize = true;
            header.Controls.Add(lblHeaderStatus);

            lblHeaderCpu = new Label();
            lblHeaderCpu.Text = "CPU: --%";
            lblHeaderCpu.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblHeaderCpu.ForeColor = Theme.Accent;
            lblHeaderCpu.Location = new Point(14, 38);
            lblHeaderCpu.AutoSize = true;
            header.Controls.Add(lblHeaderCpu);

            lblHeaderRam = new Label();
            lblHeaderRam.Text = "RAM: --% (-- / -- GB)";
            lblHeaderRam.Font = new Font("Segoe UI", 9.5f);
            lblHeaderRam.ForeColor = Theme.Muted;
            lblHeaderRam.Location = new Point(118, 39);
            lblHeaderRam.AutoSize = true;
            header.Controls.Add(lblHeaderRam);

            btnPin = CreateMiniBtn("Sabitle", new Point(368, 12), 70);
            btnPin.Click += new EventHandler(delegate
            {
                IsPinned = !IsPinned;
                btnPin.Text = IsPinned ? "Sabit ✓" : "Sabitle";
                btnPin.ForeColor = IsPinned ? Theme.Accent : Theme.Muted;
            });
            header.Controls.Add(btnPin);

            btnCloseHide = CreateMiniBtn("×", new Point(444, 12), 32);
            btnCloseHide.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnCloseHide.Click += new EventHandler(delegate { this.Hide(); });
            header.Controls.Add(btnCloseHide);

            headerAccentLine = new Panel();
            headerAccentLine.Dock = DockStyle.Bottom;
            headerAccentLine.Height = 2;
            headerAccentLine.BackColor = Theme.Good;
            header.Controls.Add(headerAccentLine);

            // Tab bar
            Panel tabBar = new Panel();
            tabBar.Dock = DockStyle.Top;
            tabBar.Height = 36;
            tabBar.BackColor = Color.FromArgb(22, 27, 37);
            this.Controls.Add(tabBar);

            string[] tabNames = new string[] { "Şu An", "Simülatör", "Geçmiş", "Öneriler" };
            tabButtons = new Button[tabNames.Length];
            int bw = this.Width / tabNames.Length;
            for (int i = 0; i < tabNames.Length; i++)
            {
                int idx = i;
                Button b = new Button();
                b.Text = tabNames[i];
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.Location = new Point(i * bw, 0);
                b.Size = new Size(bw, 36);
                b.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                b.Cursor = Cursors.Hand;
                b.Click += new EventHandler(delegate { SwitchTab(idx); });
                tabButtons[i] = b;
                tabBar.Controls.Add(b);
            }

            // Content host
            Panel content = new Panel();
            content.Dock = DockStyle.Fill;
            content.Padding = new Padding(12);
            content.BackColor = Theme.Bg;
            this.Controls.Add(content);

            tabPanels = new Panel[4];
            for (int i = 0; i < 4; i++)
            {
                Panel p = new Panel();
                p.Dock = DockStyle.Fill;
                p.BackColor = Theme.Bg;
                p.Visible = (i == 0);
                tabPanels[i] = p;
                content.Controls.Add(p);
            }

            BuildLiveTab(tabPanels[0]);
            BuildSimulatorTab(tabPanels[1]);
            BuildHistoryTab(tabPanels[2]);
            BuildTipsTab(tabPanels[3]);

            // Ensure proper dock order
            this.Controls.SetChildIndex(content, 0);
            this.Controls.SetChildIndex(tabBar, 1);
            this.Controls.SetChildIndex(header, 2);

            SwitchTab(0);
        }

        private Button CreateMiniBtn(string text, Point loc, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = loc;
            b.Size = new Size(width, 26);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Theme.Border;
            b.BackColor = Theme.CardAlt;
            b.ForeColor = Theme.Muted;
            b.Font = new Font("Segoe UI", 8f);
            b.Cursor = Cursors.Hand;
            return b;
        }

        public void SwitchToTab(int idx)
        {
            SwitchTab(idx);
        }

        private void SwitchTab(int idx)
        {
            activeTab = idx;
            for (int i = 0; i < tabPanels.Length; i++)
            {
                tabPanels[i].Visible = (i == idx);
                tabButtons[i].BackColor = (i == idx) ? Theme.Bg : Color.FromArgb(22, 27, 37);
                tabButtons[i].ForeColor = (i == idx) ? Theme.Accent : Theme.Muted;
            }
            RefreshAllViews();
        }

        private void BuildLiveTab(Panel parent)
        {
            Label lblG = new Label();
            lblG.Text = "Canlı CPU Kullanımı (Son 2 Dakika)";
            lblG.ForeColor = Theme.Muted;
            lblG.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblG.Location = new Point(2, 2);
            lblG.AutoSize = true;
            parent.Controls.Add(lblG);

            sparkline = new SparklinePanel();
            sparkline.Location = new Point(2, 22);
            sparkline.Size = new Size(462, 118);
            parent.Controls.Add(sparkline);

            lblLiveMeta = new Label();
            lblLiveMeta.Text = "Açık süre: -- | İşlem: -- | Kendi yükü: ~0.1% CPU";
            lblLiveMeta.ForeColor = Theme.Muted;
            lblLiveMeta.Font = new Font("Segoe UI", 8f);
            lblLiveMeta.Location = new Point(2, 146);
            lblLiveMeta.Size = new Size(462, 18);
            parent.Controls.Add(lblLiveMeta);

            Label lblTop = new Label();
            lblTop.Text = "Şu An En Çok Kaynak Kullanan Uygulamalar";
            lblTop.ForeColor = Theme.Text;
            lblTop.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblTop.Location = new Point(2, 172);
            lblTop.AutoSize = true;
            parent.Controls.Add(lblTop);

            liveAppsHost = new Panel();
            liveAppsHost.Location = new Point(2, 194);
            liveAppsHost.Size = new Size(462, 232);
            liveAppsHost.BackColor = Theme.Card;
            parent.Controls.Add(liveAppsHost);
        }

        private void BuildSimulatorTab(Panel parent)
        {
            Label lblIntro = new Label();
            lblIntro.Text = "Geçmiş ölçümlerine göre bir uygulamayı açar veya kapatırsan CPU ve RAM'in nasıl etkileneceğini anında tahmin eder.";
            lblIntro.ForeColor = Theme.Muted;
            lblIntro.Location = new Point(4, 4);
            lblIntro.Size = new Size(456, 36);
            parent.Controls.Add(lblIntro);

            Label lblPick = new Label();
            lblPick.Text = "Uygulama seç:";
            lblPick.ForeColor = Theme.Text;
            lblPick.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblPick.Location = new Point(4, 48);
            lblPick.AutoSize = true;
            parent.Controls.Add(lblPick);

            cmbSimApp = new ComboBox();
            cmbSimApp.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbSimApp.Location = new Point(4, 70);
            cmbSimApp.Size = new Size(280, 26);
            cmbSimApp.BackColor = Theme.CardAlt;
            cmbSimApp.ForeColor = Theme.Text;
            cmbSimApp.SelectedIndexChanged += new EventHandler(delegate { UpdateSimulator(); });
            parent.Controls.Add(cmbSimApp);

            rbSimOpen = new RadioButton();
            rbSimOpen.Text = "Açarsam";
            rbSimOpen.Checked = true;
            rbSimOpen.ForeColor = Theme.Text;
            rbSimOpen.Location = new Point(298, 70);
            rbSimOpen.Size = new Size(76, 24);
            rbSimOpen.CheckedChanged += new EventHandler(delegate { UpdateSimulator(); });
            parent.Controls.Add(rbSimOpen);

            rbSimClose = new RadioButton();
            rbSimClose.Text = "Kapatırsam";
            rbSimClose.ForeColor = Theme.Text;
            rbSimClose.Location = new Point(378, 70);
            rbSimClose.Size = new Size(88, 24);
            rbSimClose.CheckedChanged += new EventHandler(delegate { UpdateSimulator(); });
            parent.Controls.Add(rbSimClose);

            Panel card = new Panel();
            card.Location = new Point(4, 114);
            card.Size = new Size(456, 290);
            card.BackColor = Theme.Card;
            parent.Controls.Add(card);

            Label lblCurTitle = new Label();
            lblCurTitle.Text = "Şu Anki CPU";
            lblCurTitle.ForeColor = Theme.Muted;
            lblCurTitle.Location = new Point(16, 18);
            lblCurTitle.AutoSize = true;
            card.Controls.Add(lblCurTitle);

            lblSimBarCurText = new Label();
            lblSimBarCurText.Text = "--%";
            lblSimBarCurText.ForeColor = Theme.Text;
            lblSimBarCurText.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblSimBarCurText.Location = new Point(375, 18);
            lblSimBarCurText.Size = new Size(64, 18);
            lblSimBarCurText.TextAlign = ContentAlignment.MiddleRight;
            card.Controls.Add(lblSimBarCurText);

            Panel curTrack = new Panel();
            curTrack.Location = new Point(16, 40);
            curTrack.Size = new Size(424, 18);
            curTrack.BackColor = Theme.CardAlt;
            card.Controls.Add(curTrack);

            simBarCurrent = new Panel();
            simBarCurrent.Location = new Point(0, 0);
            simBarCurrent.Size = new Size(10, 18);
            simBarCurrent.BackColor = Theme.Accent;
            curTrack.Controls.Add(simBarCurrent);

            Label lblProjTitle = new Label();
            lblProjTitle.Text = "Tahmini Yeni CPU";
            lblProjTitle.ForeColor = Theme.Muted;
            lblProjTitle.Location = new Point(16, 76);
            lblProjTitle.AutoSize = true;
            card.Controls.Add(lblProjTitle);

            lblSimBarProjText = new Label();
            lblSimBarProjText.Text = "--%";
            lblSimBarProjText.ForeColor = Theme.Good;
            lblSimBarProjText.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblSimBarProjText.Location = new Point(345, 76);
            lblSimBarProjText.Size = new Size(94, 18);
            lblSimBarProjText.TextAlign = ContentAlignment.MiddleRight;
            card.Controls.Add(lblSimBarProjText);

            Panel projTrack = new Panel();
            projTrack.Location = new Point(16, 98);
            projTrack.Size = new Size(424, 18);
            projTrack.BackColor = Theme.CardAlt;
            card.Controls.Add(projTrack);

            simBarProjected = new Panel();
            simBarProjected.Location = new Point(0, 0);
            simBarProjected.Size = new Size(10, 18);
            simBarProjected.BackColor = Theme.Good;
            projTrack.Controls.Add(simBarProjected);

            lblSimRamProj = new Label();
            lblSimRamProj.Text = "Tahmini RAM Etkisi: --";
            lblSimRamProj.ForeColor = Theme.Text;
            lblSimRamProj.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblSimRamProj.Location = new Point(16, 134);
            lblSimRamProj.Size = new Size(424, 24);
            card.Controls.Add(lblSimRamProj);

            lblSimSummary = new Label();
            lblSimSummary.Text = "";
            lblSimSummary.ForeColor = Theme.Accent;
            lblSimSummary.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblSimSummary.Location = new Point(16, 168);
            lblSimSummary.Size = new Size(424, 38);
            card.Controls.Add(lblSimSummary);

            lblSimAdvice = new Label();
            lblSimAdvice.Text = "";
            lblSimAdvice.ForeColor = Theme.Muted;
            lblSimAdvice.Font = new Font("Segoe UI", 9f);
            lblSimAdvice.Location = new Point(16, 212);
            lblSimAdvice.Size = new Size(424, 66);
            card.Controls.Add(lblSimAdvice);
        }

        private void BuildHistoryTab(Panel parent)
        {
            lblPeakHour = new Label();
            lblPeakHour.Text = "En yoğun saat: Veri toplanıyor...";
            lblPeakHour.ForeColor = Theme.Accent;
            lblPeakHour.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            lblPeakHour.Location = new Point(2, 2);
            lblPeakHour.Size = new Size(462, 20);
            parent.Controls.Add(lblPeakHour);

            Label l1 = new Label();
            l1.Text = "Geçmiş Uygulama İstatistikleri (Öğrenilen Taban)";
            l1.ForeColor = Theme.Muted;
            l1.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            l1.Location = new Point(2, 26);
            l1.AutoSize = true;
            parent.Controls.Add(l1);

            lvHistory = new ListView();
            lvHistory.View = View.Details;
            lvHistory.FullRowSelect = true;
            lvHistory.GridLines = false;
            lvHistory.BackColor = Theme.Card;
            lvHistory.ForeColor = Theme.Text;
            lvHistory.BorderStyle = BorderStyle.FixedSingle;
            lvHistory.Location = new Point(2, 46);
            lvHistory.Size = new Size(462, 210);
            lvHistory.Columns.Add("Uygulama", 150);
            lvHistory.Columns.Add("Ort CPU", 62);
            lvHistory.Columns.Add("Tepe CPU", 66);
            lvHistory.Columns.Add("Ort RAM", 74);
            lvHistory.Columns.Add("Sıçrama", 62);
            lvHistory.Columns.Add("Not", 160);
            parent.Controls.Add(lvHistory);

            Label l2 = new Label();
            l2.Text = "Son CPU Sıçramaları / Uyarı Kayıtları";
            l2.ForeColor = Theme.Muted;
            l2.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            l2.Location = new Point(2, 266);
            l2.AutoSize = true;
            parent.Controls.Add(l2);

            lvSpikes = new ListView();
            lvSpikes.View = View.Details;
            lvSpikes.FullRowSelect = true;
            lvSpikes.BackColor = Theme.Card;
            lvSpikes.ForeColor = Theme.Text;
            lvSpikes.BorderStyle = BorderStyle.FixedSingle;
            lvSpikes.Location = new Point(2, 286);
            lvSpikes.Size = new Size(462, 138);
            lvSpikes.Columns.Add("Zaman", 112);
            lvSpikes.Columns.Add("CPU", 52);
            lvSpikes.Columns.Add("Başlıca Sebep", 280);
            parent.Controls.Add(lvSpikes);
        }

        private void BuildTipsTab(Panel parent)
        {
            Label lbl = new Label();
            lbl.Text = "Şunu Yaptığında Şu Olur — Anlık Akıllı Öneriler";
            lbl.ForeColor = Theme.Text;
            lbl.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lbl.Location = new Point(2, 2);
            lbl.AutoSize = true;
            parent.Controls.Add(lbl);

            flpTips = new FlowLayoutPanel();
            flpTips.Location = new Point(2, 26);
            flpTips.Size = new Size(462, 398);
            flpTips.FlowDirection = FlowDirection.TopDown;
            flpTips.WrapContents = false;
            flpTips.AutoScroll = true;
            flpTips.BackColor = Theme.Bg;
            parent.Controls.Add(flpTips);
        }

        public void RefreshAllViews()
        {
            double cpu = controller.CurrentCpuPct;
            Color loadColor = Theme.ForLoad(cpu);
            lblHeaderCpu.Text = string.Format("CPU: %{0:0}", cpu);
            lblHeaderCpu.ForeColor = loadColor;
            lblHeaderRam.Text = string.Format("RAM: %{0:0} ({1:0.0} / {2:0.0} GB)", controller.CurrentRamPct, controller.UsedRamGB, controller.TotalRamGB);
            lblHeaderStatus.Text = "● " + Theme.StatusText(cpu);
            lblHeaderStatus.ForeColor = loadColor;
            if (headerAccentLine != null) headerAccentLine.BackColor = loadColor;

            if (activeTab == 0) RefreshLiveTab();
            else if (activeTab == 1) RefreshSimulatorDropdownAndCalc();
            else if (activeTab == 2) RefreshHistoryTab();
            else if (activeTab == 3) RefreshTipsTab();
        }

        private void RefreshLiveTab()
        {
            sparkline.SetValues(controller.CpuHistory);
            TimeSpan up = TimeSpan.FromMilliseconds((double)NativeMethods.GetTickCount64());
            lblLiveMeta.Text = string.Format("Açık süre: {0}g {1}s {2}dk  |  Toplam işlem: {3}  |  Kendi RAM: {4:0} MB",
                up.Days, up.Hours, up.Minutes, controller.TotalProcessCount, controller.SelfRamMB);

            liveAppsHost.SuspendLayout();
            liveAppsHost.Controls.Clear();

            List<LiveAppStat> top = controller.LatestApps.Take(6).ToList();
            int y = 8;
            foreach (LiveAppStat app in top)
            {
                Panel row = new Panel();
                row.Location = new Point(8, y);
                row.Size = new Size(446, 32);
                row.BackColor = Theme.CardAlt;

                Label lblName = new Label();
                lblName.Text = app.ProcessCount > 1 ? string.Format("{0} ({1})", app.Name, app.ProcessCount) : app.Name;
                lblName.ForeColor = Theme.Text;
                lblName.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
                lblName.Location = new Point(8, 7);
                lblName.Size = new Size(165, 18);
                row.Controls.Add(lblName);

                Label lblCpu = new Label();
                lblCpu.Text = string.Format("%{0:0.0} CPU", app.CpuPct);
                lblCpu.ForeColor = Theme.ForLoad(app.CpuPct * 4); // emphasize single-app spike
                lblCpu.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                lblCpu.Location = new Point(176, 7);
                lblCpu.Size = new Size(78, 18);
                lblCpu.TextAlign = ContentAlignment.MiddleRight;
                row.Controls.Add(lblCpu);

                Label lblRam = new Label();
                lblRam.Text = string.Format("{0:0} MB", app.RamMB);
                lblRam.ForeColor = Theme.Muted;
                lblRam.Font = new Font("Segoe UI", 8.5f);
                lblRam.Location = new Point(258, 7);
                lblRam.Size = new Size(72, 18);
                lblRam.TextAlign = ContentAlignment.MiddleRight;
                row.Controls.Add(lblRam);

                string targetName = app.Name;
                bool isProtected = AppController.IsProtectedProcess(targetName);
                Button btnKill = new Button();
                btnKill.Text = isProtected ? "Sistem" : "Kapat";
                btnKill.Enabled = !isProtected;
                btnKill.FlatStyle = FlatStyle.Flat;
                btnKill.FlatAppearance.BorderColor = isProtected ? Theme.Border : Theme.Bad;
                btnKill.BackColor = Theme.Card;
                btnKill.ForeColor = isProtected ? Theme.Muted : Theme.Bad;
                btnKill.Font = new Font("Segoe UI", 7.8f);
                btnKill.Location = new Point(366, 4);
                btnKill.Size = new Size(72, 24);
                btnKill.Cursor = isProtected ? Cursors.Default : Cursors.Hand;
                btnKill.Click += new EventHandler(delegate { controller.PromptAndKillApp(targetName); });
                row.Controls.Add(btnKill);

                liveAppsHost.Controls.Add(row);
                y += 37;
            }
            liveAppsHost.ResumeLayout();
        }

        private void RefreshSimulatorDropdownAndCalc()
        {
            string prev = cmbSimApp.SelectedItem as string;
            List<string> names = controller.History.Apps.Keys
                .OrderByDescending(delegate(string k) { return controller.History.Apps[k].AvgCpuPct; })
                .ToList();

            bool same = (names.Count == cmbSimApp.Items.Count);
            if (same)
            {
                for (int i = 0; i < names.Count; i++)
                {
                    if ((string)cmbSimApp.Items[i] != names[i]) { same = false; break; }
                }
            }
            if (!same)
            {
                cmbSimApp.BeginUpdate();
                cmbSimApp.Items.Clear();
                foreach (string n in names) cmbSimApp.Items.Add(n);
                if (prev != null && cmbSimApp.Items.Contains(prev)) cmbSimApp.SelectedItem = prev;
                else if (cmbSimApp.Items.Count > 0) cmbSimApp.SelectedIndex = 0;
                cmbSimApp.EndUpdate();
            }
            UpdateSimulator();
        }

        private void UpdateSimulator()
        {
            string selected = cmbSimApp.SelectedItem as string;
            if (string.IsNullOrEmpty(selected) || !controller.History.Apps.ContainsKey(selected)) return;

            AppProfile prof = controller.History.Apps[selected];
            double curCpu = controller.CurrentCpuPct;
            double curRamMB = controller.UsedRamGB * 1024.0;
            double totalRamMB = Math.Max(1024.0, controller.TotalRamGB * 1024.0);

            bool isOpenSim = rbSimOpen.Checked;
            double liveCpu = 0;
            double liveRam = 0;
            LiveAppStat live = controller.LatestApps.FirstOrDefault(delegate(LiveAppStat x)
            {
                return string.Equals(x.Name, selected, StringComparison.OrdinalIgnoreCase);
            });
            if (live != null) { liveCpu = live.CpuPct; liveRam = live.RamMB; }

            double deltaCpu = isOpenSim ? prof.AvgCpuPct : -Math.Max(liveCpu, prof.AvgCpuPct * 0.7);
            double deltaRam = isOpenSim ? prof.AvgRamMB : -Math.Max(liveRam, prof.AvgRamMB * 0.6);

            double projCpu = Math.Max(2, Math.Min(100, curCpu + deltaCpu));
            double projRamMB = Math.Max(1000, Math.Min(totalRamMB, curRamMB + deltaRam));
            double projRamPct = (projRamMB / totalRamMB) * 100.0;

            Color cCur = Theme.ForLoad(curCpu);
            Color cProj = Theme.ForLoad(projCpu);

            simBarCurrent.Width = Math.Max(6, (int)(424.0 * Math.Min(100, curCpu) / 100.0));
            simBarCurrent.BackColor = cCur;
            lblSimBarCurText.Text = string.Format("%{0:0}", curCpu);

            simBarProjected.Width = Math.Max(6, (int)(424.0 * Math.Min(100, projCpu) / 100.0));
            simBarProjected.BackColor = cProj;
            lblSimBarProjText.Text = string.Format("%{0:0} ({1}{2:0})", projCpu, deltaCpu >= 0 ? "+" : "", deltaCpu);
            lblSimBarProjText.ForeColor = cProj;

            lblSimRamProj.Text = string.Format("RAM Etkisi: {0}{1:0} MB  →  Tahmini Toplam RAM: %{2:0} ({3:0.0} GB)",
                deltaRam >= 0 ? "+" : "", deltaRam, projRamPct, projRamMB / 1024.0);

            if (isOpenSim)
            {
                lblSimSummary.Text = string.Format("{0} açılırsa tahmini durum: {1}", selected, Theme.StatusText(projCpu));
                lblSimSummary.ForeColor = cProj;
                if (projCpu >= 75 || projRamPct >= 88)
                    lblSimAdvice.Text = "Uyarı: Donma veya ciddi kasma riski yüksek! Açmadan önce 'Öneriler' sekmesinden yüksek yük kullanan bir uygulamayı kapatman önerilir.";
                else if (projCpu >= 45 || projRamPct >= 75)
                    lblSimAdvice.Text = "Dikkat: Sistem orta yüke girecek. Arka planda kullanmadığın sekmeleri veya Spotify / çift WhatsApp gibi uygulamaları kapatmak rahatlatır.";
                else
                    lblSimAdvice.Text = "Sorun görünmüyor: Geçmiş ortalamalarına göre bilgisayarın bu uygulamayı rahatça kaldırabilir.";
            }
            else
            {
                lblSimSummary.Text = string.Format("{0} kapatılırsa tahmini durum: {1}", selected, Theme.StatusText(projCpu));
                lblSimSummary.ForeColor = cProj;
                lblSimAdvice.Text = string.Format("Bu işlemle yaklaşık %{0:0} CPU ve {1:0} MB RAM boşalması beklenir. Not: {2}",
                    Math.Abs(deltaCpu), Math.Abs(deltaRam), string.IsNullOrEmpty(prof.Note) ? "Canlı geçmiş verisine dayanır." : prof.Note);
            }
        }

        private void RefreshHistoryTab()
        {
            // Peak hour
            int bestHour = -1;
            double bestAvg = -1;
            for (int h = 0; h < 24; h++)
            {
                if (controller.History.HourlyCount[h] > 0)
                {
                    double avg = controller.History.HourlyCpuSum[h] / controller.History.HourlyCount[h];
                    if (avg > bestAvg) { bestAvg = avg; bestHour = h; }
                }
            }
            if (bestHour >= 0)
                lblPeakHour.Text = string.Format("En yoğun saat: {0:00}:00–{1:00}:00 (Ort. %{2:0} CPU)  |  Toplam örnek: {3}",
                    bestHour, (bestHour + 1) % 24, bestAvg, controller.History.TotalSamples);
            else
                lblPeakHour.Text = "En yoğun saat: Veri toplanıyor...";

            lvHistory.BeginUpdate();
            lvHistory.Items.Clear();
            foreach (AppProfile p in controller.History.Apps.Values.OrderByDescending(delegate(AppProfile x) { return x.AvgCpuPct * 1.5 + x.PeakCpuPct * 0.5; }).Take(30))
            {
                ListViewItem item = new ListViewItem(p.Name);
                item.SubItems.Add(string.Format("%{0:0.0}", p.AvgCpuPct));
                item.SubItems.Add(string.Format("%{0:0.0}", p.PeakCpuPct));
                item.SubItems.Add(string.Format("{0:0} MB", p.AvgRamMB));
                item.SubItems.Add(p.SpikeCount.ToString());
                item.SubItems.Add(p.Note ?? "");
                if (p.PeakCpuPct >= 8 || p.SpikeCount > 0) item.ForeColor = Theme.Warn;
                lvHistory.Items.Add(item);
            }
            lvHistory.EndUpdate();

            lvSpikes.BeginUpdate();
            lvSpikes.Items.Clear();
            foreach (SpikeEvent s in controller.History.Spikes.AsEnumerable().Reverse().Take(25))
            {
                ListViewItem item = new ListViewItem(s.Timestamp);
                item.SubItems.Add(string.Format("%{0:0}", s.TotalCpu));
                item.SubItems.Add(string.Format("{0} (%{1:0.0}) — {2}", s.TopApp, s.TopAppCpu, s.Message));
                item.ForeColor = s.TotalCpu >= 75 ? Theme.Bad : Theme.Warn;
                lvSpikes.Items.Add(item);
            }
            lvSpikes.EndUpdate();
        }

        private void RefreshTipsTab()
        {
            flpTips.SuspendLayout();
            flpTips.Controls.Clear();
            List<TipItem> tips = controller.BuildSmartTips();
            foreach (TipItem t in tips)
            {
                Panel card = new Panel();
                card.Size = new Size(440, 82);
                card.BackColor = Theme.Card;
                card.Margin = new Padding(0, 0, 0, 8);

                Panel stripe = new Panel();
                stripe.Location = new Point(0, 0);
                stripe.Size = new Size(4, 82);
                stripe.BackColor = (t.Severity == "high") ? Theme.Bad : (t.Severity == "mid" ? Theme.Warn : Theme.Good);
                card.Controls.Add(stripe);

                Label lblT = new Label();
                lblT.Text = t.Title;
                lblT.ForeColor = Theme.Text;
                lblT.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                lblT.Location = new Point(12, 8);
                lblT.Size = new Size(320, 20);
                card.Controls.Add(lblT);

                Label lblE = new Label();
                lblE.Text = t.Effect;
                lblE.ForeColor = Theme.Muted;
                lblE.Font = new Font("Segoe UI", 8.3f);
                lblE.Location = new Point(12, 30);
                lblE.Size = new Size(330, 44);
                card.Controls.Add(lblE);

                if (t.ActionType != "none")
                {
                    TipItem captured = t;
                    Button btn = new Button();
                    btn.Text = captured.ButtonText;
                    btn.FlatStyle = FlatStyle.Flat;
                    btn.FlatAppearance.BorderColor = Theme.Accent;
                    btn.BackColor = Theme.CardAlt;
                    btn.ForeColor = Theme.Accent;
                    btn.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
                    btn.Location = new Point(348, 26);
                    btn.Size = new Size(82, 30);
                    btn.Cursor = Cursors.Hand;
                    btn.Click += new EventHandler(delegate { controller.ExecuteTipAction(captured); });
                    card.Controls.Add(btn);
                }

                flpTips.Controls.Add(card);
            }
            flpTips.ResumeLayout();
        }
    }

    public class DynamicNotchForm : Form
    {
        private AppController controller;
        private SparklinePanel spark;
        private Label lblCpu;
        private Label lblRam;
        private Label lblStatus;
        private Label lblTop3;
        private Label lblTip;
        private Button btnDetails;
        private Button btnPin;
        private Panel expandedContent;
        private ContextMenuStrip notchMenu;

        private Timer animTimer;
        private Timer collapseCheckTimer;
        private Timer hoverExpandTimer;

        private bool isExpanded = false;
        private bool isLockedOpen = false;
        private bool isDragging = false;
        private Point dragStart;
        private int offsetX = 0;

        private const int CollapsedW = 128;
        private const int CollapsedH = 8;
        private const int ExpandedW = 368;
        private const int ExpandedH = 232;

        private int curW = CollapsedW;
        private int curH = CollapsedH;
        private int targetW = CollapsedW;
        private int targetH = CollapsedH;
        private double cpuPct = 0;
        private double ramPct = 0;

        public DynamicNotchForm(AppController ctrl)
        {
            this.controller = ctrl;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.Size = new Size(CollapsedW, CollapsedH);
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.DoubleBuffered = true;
            this.BackColor = Color.FromArgb(10, 12, 16);
            this.ForeColor = Theme.Text;
            this.Font = new Font("Segoe UI", 9f);
            this.Cursor = Cursors.Hand;
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildExpandedContent();
            BuildContextMenu();
            ApplyNotchGeometry(true);

            animTimer = new Timer();
            animTimer.Interval = 12;
            animTimer.Tick += new EventHandler(OnAnimTick);

            hoverExpandTimer = new Timer();
            hoverExpandTimer.Interval = 140;
            hoverExpandTimer.Tick += new EventHandler(delegate
            {
                hoverExpandTimer.Stop();
                if (!isExpanded && !isDragging)
                {
                    ExpandNotch();
                }
            });

            collapseCheckTimer = new Timer();
            collapseCheckTimer.Interval = 180;
            collapseCheckTimer.Tick += new EventHandler(delegate
            {
                if (!isExpanded || isLockedOpen || isDragging) return;
                Rectangle hit = new Rectangle(this.Left - 10, this.Top - 4, this.Width + 20, this.Height + 14);
                if (!hit.Contains(Cursor.Position))
                {
                    CollapseNotch();
                }
            });

            this.MouseEnter += new EventHandler(delegate
            {
                // Auto-hover disabled: notch expands only when clicked
            });
            this.MouseLeave += new EventHandler(delegate
            {
                hoverExpandTimer.Stop();
            });
            this.Deactivate += new EventHandler(delegate
            {
                if (isExpanded && !isLockedOpen && !isDragging)
                {
                    CollapseNotch();
                }
            });

            this.MouseDown += new MouseEventHandler(delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    isDragging = false;
                    dragStart = e.Location;
                }
            });
            this.MouseMove += new MouseEventHandler(delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && !isExpanded)
                {
                    int dx = e.X - dragStart.X;
                    if (Math.Abs(dx) > 5)
                    {
                        isDragging = true;
                        hoverExpandTimer.Stop();
                        offsetX += dx;
                        ApplyNotchGeometry(false);
                    }
                }
            });
            this.MouseUp += new MouseEventHandler(delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (!isDragging)
                    {
                        if (!isExpanded) ExpandNotch();
                        else { CollapseNotch(); controller.ShowFullDashboard(); }
                    }
                    isDragging = false;
                }
            });
        }

        private void BuildContextMenu()
        {
            notchMenu = new ContextMenuStrip();
            ToolStripMenuItem mCenter = new ToolStripMenuItem("Üst Ortaya Hizala");
            mCenter.Click += new EventHandler(delegate { offsetX = 0; ApplyNotchGeometry(true); });
            notchMenu.Items.Add(mCenter);

            ToolStripMenuItem mDetails = new ToolStripMenuItem("Tüm Detayları Aç");
            mDetails.Click += new EventHandler(delegate { CollapseNotch(); controller.ShowFullDashboard(); });
            notchMenu.Items.Add(mDetails);

            ToolStripMenuItem mHide = new ToolStripMenuItem("Çentiği Gizle");
            mHide.Click += new EventHandler(delegate { CollapseNotch(); this.Hide(); });
            notchMenu.Items.Add(mHide);

            this.ContextMenuStrip = notchMenu;
        }

        private void BuildExpandedContent()
        {
            expandedContent = new Panel();
            expandedContent.Location = new Point(0, 0);
            expandedContent.Size = new Size(ExpandedW, ExpandedH);
            expandedContent.BackColor = Color.FromArgb(10, 12, 16);
            expandedContent.Visible = false;
            this.Controls.Add(expandedContent);

            lblCpu = new Label();
            lblCpu.Text = "CPU %--";
            lblCpu.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold);
            lblCpu.ForeColor = Theme.Accent;
            lblCpu.Location = new Point(16, 12);
            lblCpu.AutoSize = true;
            expandedContent.Controls.Add(lblCpu);

            lblRam = new Label();
            lblRam.Text = "RAM %--";
            lblRam.Font = new Font("Segoe UI", 9.5f);
            lblRam.ForeColor = Theme.Muted;
            lblRam.Location = new Point(116, 16);
            lblRam.AutoSize = true;
            expandedContent.Controls.Add(lblRam);

            lblStatus = new Label();
            lblStatus.Text = "● Rahat";
            lblStatus.Font = new Font("Segoe UI", 8.3f, FontStyle.Bold);
            lblStatus.ForeColor = Theme.Good;
            lblStatus.Location = new Point(220, 16);
            lblStatus.Size = new Size(88, 18);
            lblStatus.TextAlign = ContentAlignment.MiddleRight;
            expandedContent.Controls.Add(lblStatus);

            btnPin = new Button();
            btnPin.Text = "Sabit";
            btnPin.FlatStyle = FlatStyle.Flat;
            btnPin.FlatAppearance.BorderColor = Theme.Border;
            btnPin.BackColor = Color.FromArgb(22, 26, 34);
            btnPin.ForeColor = Theme.Muted;
            btnPin.Font = new Font("Segoe UI", 7.3f);
            btnPin.Location = new Point(312, 12);
            btnPin.Size = new Size(42, 22);
            btnPin.Cursor = Cursors.Hand;
            btnPin.Click += new EventHandler(delegate
            {
                isLockedOpen = !isLockedOpen;
                btnPin.ForeColor = isLockedOpen ? Theme.Accent : Theme.Muted;
                btnPin.FlatAppearance.BorderColor = isLockedOpen ? Theme.Accent : Theme.Border;
            });
            expandedContent.Controls.Add(btnPin);

            Button btnCloseSmall = new Button();
            btnCloseSmall.Text = "×";
            btnCloseSmall.FlatStyle = FlatStyle.Flat;
            btnCloseSmall.FlatAppearance.BorderColor = Theme.Border;
            btnCloseSmall.BackColor = Color.FromArgb(22, 26, 34);
            btnCloseSmall.ForeColor = Theme.Muted;
            btnCloseSmall.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnCloseSmall.Location = new Point(332, 12);
            btnCloseSmall.Size = new Size(24, 22);
            btnCloseSmall.Cursor = Cursors.Hand;
            btnCloseSmall.Click += new EventHandler(delegate { CollapseNotch(); });
            expandedContent.Controls.Add(btnCloseSmall);

            btnPin.Location = new Point(286, 12);
            lblStatus.Location = new Point(194, 16);

            spark = new SparklinePanel();
            spark.Location = new Point(16, 42);
            spark.Size = new Size(336, 56);
            expandedContent.Controls.Add(spark);

            lblTop3 = new Label();
            lblTop3.Text = "Ölçülüyor...";
            lblTop3.Font = new Font("Segoe UI", 8.3f);
            lblTop3.ForeColor = Theme.Text;
            lblTop3.Location = new Point(16, 106);
            lblTop3.Size = new Size(336, 52);
            expandedContent.Controls.Add(lblTop3);

            lblTip = new Label();
            lblTip.Text = "";
            lblTip.Font = new Font("Segoe UI", 8f);
            lblTip.ForeColor = Theme.Muted;
            lblTip.Location = new Point(16, 160);
            lblTip.Size = new Size(336, 20);
            expandedContent.Controls.Add(lblTip);

            btnDetails = new Button();
            btnDetails.Text = "Diğer Detaylar — Simülatör · Geçmiş · Öneriler ▾";
            btnDetails.FlatStyle = FlatStyle.Flat;
            btnDetails.FlatAppearance.BorderColor = Theme.Accent;
            btnDetails.BackColor = Color.FromArgb(22, 28, 38);
            btnDetails.ForeColor = Theme.Accent;
            btnDetails.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            btnDetails.Location = new Point(16, 184);
            btnDetails.Size = new Size(336, 30);
            btnDetails.Cursor = Cursors.Hand;
            btnDetails.Click += new EventHandler(delegate
            {
                bool jumpTips = controller.CurrentCpuPct >= 60;
                isLockedOpen = false;
                CollapseNotch();
                controller.ShowFullDashboard(jumpTips ? 3 : 0);
            });
            expandedContent.Controls.Add(btnDetails);
        }

        public void ExpandNotch()
        {
            isExpanded = true;
            targetW = ExpandedW;
            targetH = ExpandedH;
            RefreshSummary();
            expandedContent.Visible = true;
            this.Activate();
            animTimer.Start();
        }

        public void CollapseNotch()
        {
            isExpanded = false;
            isLockedOpen = false;
            btnPin.ForeColor = Theme.Muted;
            btnPin.FlatAppearance.BorderColor = Theme.Border;
            expandedContent.Visible = false;
            targetW = CollapsedW;
            targetH = CollapsedH;
            collapseCheckTimer.Stop();
            animTimer.Start();
        }

        public void DockTopCenter()
        {
            offsetX = 0;
            this.Show();
            ApplyNotchGeometry(true);
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            int dw = targetW - curW;
            int dh = targetH - curH;
            if (Math.Abs(dw) <= 4 && Math.Abs(dh) <= 4)
            {
                curW = targetW;
                curH = targetH;
                animTimer.Stop();
            }
            else
            {
                curW += (int)Math.Ceiling(dw * 0.36);
                curH += (int)Math.Ceiling(dh * 0.36);
                if (dw < 0 && Math.Abs(dw) > 0 && (int)Math.Ceiling(dw * 0.36) == 0) curW += Math.Sign(dw);
                if (dh < 0 && Math.Abs(dh) > 0 && (int)Math.Ceiling(dh * 0.36) == 0) curH += Math.Sign(dh);
            }
            ApplyNotchGeometry(true);
            this.Invalidate();
        }

        private void ApplyNotchGeometry(bool updateRegion)
        {
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            int maxOff = Math.Max(0, (screen.Width - curW) / 2 - 8);
            if (offsetX < -maxOff) offsetX = -maxOff;
            if (offsetX > maxOff) offsetX = maxOff;

            int x = screen.Left + (screen.Width - curW) / 2 + offsetX;
            int y = screen.Top;
            this.Bounds = new Rectangle(x, y, curW, curH);

            if (updateRegion)
            {
                int r = isExpanded ? 20 : Math.Min(curH / 2, 6);
                if (r < 2) r = 2;
                using (GraphicsPath path = CreateNotchPath(curW, curH, r))
                {
                    Region old = this.Region;
                    this.Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
        }

        private GraphicsPath CreateNotchPath(int w, int h, int radius)
        {
            int d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddLine(0, 0, w, 0);
            p.AddLine(w, 0, w, Math.Max(1, h - radius));
            p.AddArc(w - d, h - d, d, d, 0, 90);
            p.AddLine(w - radius, h, radius, h);
            p.AddArc(0, h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public void UpdateMetrics(double cpu, double ram)
        {
            this.cpuPct = cpu;
            this.ramPct = ram;
            if (isExpanded) RefreshSummary();
            this.Invalidate();
        }

        public void RefreshSummary()
        {
            double cpu = controller.CurrentCpuPct;
            Color c = Theme.ForLoad(cpu);
            Color bg = Theme.NotchBgForLoad(cpu);

            this.BackColor = bg;
            expandedContent.BackColor = bg;
            lblCpu.Text = string.Format("CPU %{0:0}", cpu);
            lblCpu.ForeColor = c;
            lblRam.Text = string.Format("RAM %{0:0} ({1:0.0}G)", controller.CurrentRamPct, controller.UsedRamGB);
            lblStatus.Text = (cpu >= 80 ? "◆ " : (cpu >= 60 ? "▲ " : "● ")) + Theme.StatusText(cpu);
            lblStatus.ForeColor = c;

            spark.SetValues(controller.CpuHistory);

            List<string> lines = new List<string>();
            foreach (LiveAppStat a in controller.LatestApps.Take(3))
            {
                lines.Add(string.Format("• {0}: %{1:0.0} CPU  |  {2:0} MB", a.Name, a.CpuPct, a.RamMB));
            }
            lblTop3.Text = lines.Count > 0 ? string.Join("\n", lines.ToArray()) : "İşlem verisi toplanıyor...";

            List<TipItem> tips = controller.BuildSmartTips();
            if (tips.Count > 0)
            {
                lblTip.Text = "💡 " + tips[0].Title;
            }

            if (cpu >= 60)
            {
                btnDetails.Text = cpu >= 80 ? "⚡ Kritik Yük — Hemen Müdahale Et ▾" : "▲ Yük Arttı — Önerileri Gör ▾";
                btnDetails.FlatAppearance.BorderColor = c;
                btnDetails.ForeColor = c;
                btnDetails.BackColor = Color.FromArgb(38, c.R, c.G, c.B);
            }
            else
            {
                btnDetails.Text = "Diğer Detaylar — Simülatör · Geçmiş · Öneriler ▾";
                btnDetails.FlatAppearance.BorderColor = Theme.Accent;
                btnDetails.ForeColor = Theme.Accent;
                btnDetails.BackColor = Color.FromArgb(22, 28, 38);
            }
            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color c = Theme.ForLoad(cpuPct);
            Color bg = Theme.NotchBgForLoad(cpuPct);

            int r = isExpanded ? 20 : Math.Min(curH / 2, 6);
            if (r < 2) r = 2;
            using (GraphicsPath path = CreateNotchPath(curW, curH, r))
            {
                if (!isExpanded && curH <= 14)
                {
                    // Collapsed ultra-thin glowing line matching current CPU load color
                    int barAlpha = (cpuPct >= 80) ? 255 : ((cpuPct >= 60) ? 240 : ((cpuPct >= 40) ? 210 : 185));
                    using (SolidBrush lineFill = new SolidBrush(Color.FromArgb(barAlpha, c)))
                    {
                        g.FillPath(lineFill, path);
                    }
                    // Subtle dark backing contrast at top
                    using (Pen edge = new Pen(Color.FromArgb(160, 0, 0, 0), 1f))
                    {
                        g.DrawPath(edge, path);
                    }
                    return;
                }

                using (SolidBrush fill = new SolidBrush(bg))
                {
                    g.FillPath(fill, path);
                }
                float bw = (cpuPct >= 80) ? 2.5f : ((cpuPct >= 60) ? 2f : 1.2f);
                int alpha = (cpuPct >= 80) ? 245 : ((cpuPct >= 60) ? 210 : ((cpuPct >= 40) ? 140 : 95));
                using (Pen borderPen = new Pen(Color.FromArgb(alpha, c), bw))
                {
                    g.DrawPath(borderPen, path);
                }
            }

            if (isExpanded) return;
        }
    }

    public class AppController : ApplicationContext
    {
        private NotifyIcon trayIcon;
        private Timer sampleTimer;
        private MainDashboard dashboard;
        private DynamicNotchForm badge;
        private ContextMenuStrip trayMenu;
        private ToolStripMenuItem menuAutoStart;

        private string dataPath;
        private ulong prevIdle, prevKernel, prevUser;
        private bool hasPrevSysTimes = false;
        private Dictionary<int, TimeSpan> prevProcTimes = new Dictionary<int, TimeSpan>();
        private DateTime lastSampleUtc = DateTime.UtcNow;
        private DateTime lastSaveUtc = DateTime.UtcNow;
        private DateTime lastAlertUtc = DateTime.MinValue;
        private int consecutiveHighSamples = 0;

        public HistoryData History { get; private set; }
        public List<double> CpuHistory { get; private set; }
        public List<LiveAppStat> LatestApps { get; private set; }
        public double CurrentCpuPct { get; private set; }
        public double CurrentRamPct { get; private set; }
        public double TotalRamGB { get; private set; }
        public double UsedRamGB { get; private set; }
        public int TotalProcessCount { get; private set; }
        public double SelfRamMB { get; private set; }

        public AppController()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string dataDir = Path.Combine(baseDir, "data");
            if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);
            dataPath = Path.Combine(dataDir, "history.json");

            CpuHistory = new List<double>();
            LatestApps = new List<LiveAppStat>();
            LoadOrSeedHistory();

            dashboard = new MainDashboard(this);
            badge = new DynamicNotchForm(this);

            SetupTray();

            badge.Show();
            SampleOnce();

            sampleTimer = new Timer();
            sampleTimer.Interval = 3000;
            sampleTimer.Tick += new EventHandler(delegate { SampleOnce(); });
            sampleTimer.Start();
        }

        private void SetupTray()
        {
            trayMenu = new ContextMenuStrip();
            ToolStripMenuItem mOpen = new ToolStripMenuItem("Paneli Aç / Gizle");
            mOpen.Click += new EventHandler(delegate { ToggleDashboard(); });
            trayMenu.Items.Add(mOpen);

            ToolStripMenuItem mDock = new ToolStripMenuItem("Üst Ortaya Tuttur");
            mDock.Click += new EventHandler(delegate { badge.Show(); badge.DockTopCenter(); });
            trayMenu.Items.Add(mDock);

            ToolStripMenuItem mBadge = new ToolStripMenuItem("Üst Çubuğu Göster/Gizle");
            mBadge.Click += new EventHandler(delegate { badge.Visible = !badge.Visible; });
            trayMenu.Items.Add(mBadge);

            menuAutoStart = new ToolStripMenuItem("Windows ile Otomatik Başlat");
            menuAutoStart.Checked = IsAutoStartEnabled();
            menuAutoStart.Click += new EventHandler(delegate { ToggleAutoStart(); });
            trayMenu.Items.Add(menuAutoStart);

            trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem mExit = new ToolStripMenuItem("Çıkış");
            mExit.Click += new EventHandler(delegate { ExitCleanly(); });
            trayMenu.Items.Add(mExit);

            trayIcon = new NotifyIcon();
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.Text = "CPU Nabız — Başlatılıyor...";
            trayIcon.Visible = true;
            trayIcon.Click += new EventHandler(delegate(object s, EventArgs e)
            {
                MouseEventArgs me = e as MouseEventArgs;
                if (me != null && me.Button == MouseButtons.Left)
                {
                    ToggleDashboard();
                }
            });
            UpdateTrayIcon(0);
        }

        private void UpdateTrayIcon(double cpuPct)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color c = Theme.ForLoad(cpuPct);
                g.Clear(Theme.NotchBgForLoad(cpuPct));
                using (Pen border = new Pen(c, cpuPct >= 60 ? 2 : 1))
                {
                    g.DrawRectangle(border, 0, 0, 15, 15);
                }
                string txt = ((int)Math.Min(99, Math.Round(cpuPct))).ToString();
                using (Font f = new Font("Segoe UI", txt.Length > 1 ? 6.5f : 7.5f, FontStyle.Bold))
                using (Brush b = new SolidBrush(c))
                {
                    SizeF sz = g.MeasureString(txt, f);
                    g.DrawString(txt, f, b, (16 - sz.Width) / 2f + 0.5f, (16 - sz.Height) / 2f + 0.5f);
                }
                IntPtr hIcon = bmp.GetHicon();
                Icon old = trayIcon.Icon;
                trayIcon.Icon = (Icon)Icon.FromHandle(hIcon).Clone();
                NativeMethods.DestroyIcon(hIcon);
                if (old != null) old.Dispose();
            }
        }

        public void ShowFullDashboard()
        {
            ShowFullDashboard(0);
        }

        public void ShowFullDashboard(int tabIndex)
        {
            badge.CollapseNotch();
            dashboard.PositionBelowBadge(badge.Bounds);
            dashboard.SwitchToTab(tabIndex);
            dashboard.Show();
            dashboard.Activate();
            dashboard.RefreshAllViews();
        }

        public void ToggleDashboard()
        {
            if (dashboard.Visible) dashboard.Hide();
            else ShowFullDashboard();
        }

        public void SampleOnce()
        {
            // 1. System CPU %
            NativeMethods.FILETIME idleFt, kernelFt, userFt;
            if (NativeMethods.GetSystemTimes(out idleFt, out kernelFt, out userFt))
            {
                ulong idle = idleFt.ToUInt64();
                ulong kernel = kernelFt.ToUInt64();
                ulong user = userFt.ToUInt64();
                if (hasPrevSysTimes)
                {
                    ulong dIdle = idle - prevIdle;
                    ulong dTotal = (kernel - prevKernel) + (user - prevUser);
                    if (dTotal > 0)
                    {
                        CurrentCpuPct = Math.Max(0, Math.Min(100, (1.0 - ((double)dIdle / (double)dTotal)) * 100.0));
                    }
                }
                prevIdle = idle;
                prevKernel = kernel;
                prevUser = user;
                hasPrevSysTimes = true;
            }

            // 2. RAM status
            NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
            if (NativeMethods.GlobalMemoryStatusEx(mem))
            {
                TotalRamGB = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double availGB = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                UsedRamGB = TotalRamGB - availGB;
                CurrentRamPct = (double)mem.dwMemoryLoad;
            }

            // 3. Per-process delta
            DateTime nowUtc = DateTime.UtcNow;
            double elapsedSec = Math.Max(0.5, (nowUtc - lastSampleUtc).TotalSeconds);
            lastSampleUtc = nowUtc;
            int coreCount = Math.Max(1, Environment.ProcessorCount);

            Dictionary<int, TimeSpan> newProcTimes = new Dictionary<int, TimeSpan>();
            Dictionary<string, LiveAppStat> grouped = new Dictionary<string, LiveAppStat>(StringComparer.OrdinalIgnoreCase);
            Process[] procs = Process.GetProcesses();
            TotalProcessCount = procs.Length;
            int selfPid = Process.GetCurrentProcess().Id;

            foreach (Process p in procs)
            {
                try
                {
                    string name = p.ProcessName;
                    int pid = p.Id;
                    double ramMB = p.WorkingSet64 / (1024.0 * 1024.0);
                    if (pid == selfPid) SelfRamMB = ramMB;

                    double procCpuPct = 0;
                    try
                    {
                        TimeSpan cpuNow = p.TotalProcessorTime;
                        newProcTimes[pid] = cpuNow;
                        TimeSpan cpuPrev;
                        if (prevProcTimes.TryGetValue(pid, out cpuPrev))
                        {
                            double dSec = (cpuNow - cpuPrev).TotalSeconds;
                            if (dSec >= 0)
                            {
                                procCpuPct = Math.Min(100, (dSec / (elapsedSec * coreCount)) * 100.0);
                            }
                        }
                    }
                    catch { }

                    if (string.Equals(name, "Idle", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "System", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    LiveAppStat stat;
                    if (!grouped.TryGetValue(name, out stat))
                    {
                        stat = new LiveAppStat();
                        stat.Name = name;
                        grouped[name] = stat;
                    }
                    stat.ProcessCount++;
                    stat.CpuPct += procCpuPct;
                    stat.RamMB += ramMB;
                    stat.Pids.Add(pid);
                }
                catch { }
                finally { p.Dispose(); }
            }
            prevProcTimes = newProcTimes;

            LatestApps = grouped.Values
                .OrderByDescending(delegate(LiveAppStat a) { return a.CpuPct * 12.0 + (a.RamMB / 250.0); })
                .ToList();

            // 4. Record history
            CpuHistory.Add(CurrentCpuPct);
            if (CpuHistory.Count > 40) CpuHistory.RemoveAt(0);

            if (hasPrevSysTimes)
            {
                int hr = DateTime.Now.Hour;
                History.HourlyCpuSum[hr] += CurrentCpuPct;
                History.HourlyCount[hr]++;
                History.TotalSamples++;

                foreach (LiveAppStat a in LatestApps.Take(12))
                {
                    if (a.CpuPct < 0.2 && a.RamMB < 80) continue;
                    AppProfile prof;
                    if (!History.Apps.TryGetValue(a.Name, out prof))
                    {
                        prof = new AppProfile();
                        prof.Name = a.Name;
                        prof.AvgCpuPct = a.CpuPct;
                        prof.PeakCpuPct = a.CpuPct;
                        prof.AvgRamMB = a.RamMB;
                        prof.PeakRamMB = a.RamMB;
                        prof.Samples = 1;
                        prof.Note = "Canlı izleme";
                        History.Apps[a.Name] = prof;
                    }
                    else
                    {
                        int n = Math.Min(200, prof.Samples);
                        prof.AvgCpuPct = ((prof.AvgCpuPct * n) + a.CpuPct) / (n + 1);
                        prof.AvgRamMB = ((prof.AvgRamMB * n) + a.RamMB) / (n + 1);
                        if (a.CpuPct > prof.PeakCpuPct) prof.PeakCpuPct = a.CpuPct;
                        if (a.RamMB > prof.PeakRamMB) prof.PeakRamMB = a.RamMB;
                        prof.Samples++;
                    }
                    prof.LastSeen = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                }
            }

            // 5. Spike detection & alert
            if (CurrentCpuPct >= 75)
            {
                consecutiveHighSamples++;
                if (consecutiveHighSamples >= 2)
                {
                    LiveAppStat top = LatestApps.FirstOrDefault();
                    string topName = top != null ? top.Name : "Bilinmiyor";
                    double topCpu = top != null ? top.CpuPct : 0;

                    if (top != null && History.Apps.ContainsKey(topName))
                    {
                        History.Apps[topName].SpikeCount++;
                    }

                    if ((DateTime.UtcNow - lastAlertUtc).TotalMinutes >= 3)
                    {
                        lastAlertUtc = DateTime.UtcNow;
                        SpikeEvent se = new SpikeEvent();
                        se.Timestamp = DateTime.Now.ToString("dd.MM HH:mm:ss");
                        se.TotalCpu = CurrentCpuPct;
                        se.TotalRamPct = CurrentRamPct;
                        se.TopApp = topName;
                        se.TopAppCpu = topCpu;
                        se.Message = "Yüksek CPU sıçraması tespit edildi";
                        History.Spikes.Add(se);
                        if (History.Spikes.Count > 100) History.Spikes.RemoveAt(0);

                        trayIcon.BalloonTipTitle = string.Format("CPU Nabız Uyarısı (%{0:0})", CurrentCpuPct);
                        trayIcon.BalloonTipText = string.Format("Donma riski! En yüksek tüketim: {0} (%{1:0.0} CPU). Detay için üzerine gel.", topName, topCpu);
                        trayIcon.BalloonTipIcon = ToolTipIcon.Warning;
                        trayIcon.ShowBalloonTip(5000);
                    }
                    consecutiveHighSamples = 0;
                }
            }
            else
            {
                consecutiveHighSamples = 0;
            }

            // 6. Update UI
            string tip = string.Format("CPU Nabız | CPU: %{0:0} | RAM: %{1:0} ({2})", CurrentCpuPct, CurrentRamPct, Theme.StatusText(CurrentCpuPct));
            trayIcon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            UpdateTrayIcon(CurrentCpuPct);
            if (badge.Visible) badge.UpdateMetrics(CurrentCpuPct, CurrentRamPct);
            if (dashboard.Visible) dashboard.RefreshAllViews();

            // 7. Periodic save every 30s
            if ((DateTime.UtcNow - lastSaveUtc).TotalSeconds >= 30)
            {
                SaveHistory();
                lastSaveUtc = DateTime.UtcNow;
            }
        }

        public List<TipItem> BuildSmartTips()
        {
            List<TipItem> tips = new List<TipItem>();

            // 1. Check top active non-system CPU hog
            LiveAppStat topHog = LatestApps.FirstOrDefault(delegate(LiveAppStat a)
            {
                return !IsProtectedProcess(a.Name) && a.CpuPct >= 4.0;
            });
            if (topHog != null)
            {
                double after = Math.Max(2, CurrentCpuPct - topHog.CpuPct);
                TipItem item = new TipItem();
                item.Severity = topHog.CpuPct >= 8 ? "high" : "mid";
                item.Title = string.Format("{0} şu an yüksek CPU kullanıyor", topHog.Name);
                item.Effect = string.Format("Kapatırsan CPU yaklaşık %{0:0} → %{1:0} seviyesine iner ve {2:0} MB RAM boşalır.", CurrentCpuPct, after, topHog.RamMB);
                item.ActionType = "kill";
                item.ActionTarget = topHog.Name;
                item.ButtonText = "Kapat";
                tips.Add(item);
            }

            // 2. Check msedgewebview2 (WhatsApp / dual instance)
            LiveAppStat wv = LatestApps.FirstOrDefault(delegate(LiveAppStat a)
            {
                return string.Equals(a.Name, "msedgewebview2", StringComparison.OrdinalIgnoreCase);
            });
            if (wv != null && wv.RamMB >= 900)
            {
                TipItem item = new TipItem();
                item.Severity = "high";
                item.Title = string.Format("WebView2 ({0} işlem) çok fazla RAM tutuyor", wv.ProcessCount);
                item.Effect = string.Format("Şu an {0:0} MB RAM harcıyor (örn. çift WhatsApp). Kullanmadığını kapatıp yeniden açarsan ~500–1200 MB boşalır.", wv.RamMB);
                item.ActionType = "taskmgr";
                item.ButtonText = "Görev Yön.";
                tips.Add(item);
            }

            // 3. RAM pressure
            if (CurrentRamPct >= 72)
            {
                TipItem item = new TipItem();
                item.Severity = CurrentRamPct >= 85 ? "high" : "mid";
                item.Title = string.Format("RAM doluluk oranı yüksek (%{0:0})", CurrentRamPct);
                item.Effect = "Boşta duran tarayıcı sekmelerini veya uygulamaları kapatırsan Windows Memory Compression yükü azalır, anlık takılmalar kesilir.";
                item.ActionType = "taskmgr";
                item.ButtonText = "İncele";
                tips.Add(item);
            }

            // 4. Uptime check
            TimeSpan up = TimeSpan.FromMilliseconds((double)NativeMethods.GetTickCount64());
            if (up.TotalDays >= 3)
            {
                TipItem item = new TipItem();
                item.Severity = "mid";
                item.Title = string.Format("Bilgisayar {0} gündür yeniden başlatılmamış", (int)up.TotalDays);
                item.Effect = "Tam 'Yeniden Başlat' yaptığında explorer, RuntimeBroker ve biriken önbellekler sıfırlanır; hissedilir hızlanma sağlar.";
                item.ActionType = "none";
                tips.Add(item);
            }

            // 5. Startup optimization
            TipItem st = new TipItem();
            st.Severity = "low";
            st.Title = "Başlangıç uygulamalarını sade tut";
            st.Effect = "Google Drive iş verilerin için açık kalmalı; kullanmadığın oyun/yardımcı araçları kapatırsan açılış ve arka plan yükü düşer.";
            st.ActionType = "startup";
            st.ButtonText = "Ayarları Aç";
            tips.Add(st);

            // 6. All-good summary if quiet
            if (CurrentCpuPct < 45 && CurrentRamPct < 72 && topHog == null)
            {
                TipItem ok = new TipItem();
                ok.Severity = "low";
                ok.Title = "Sistem şu an gayet rahat çalışıyor";
                ok.Effect = "Yüksek CPU sıçraması veya RAM baskısı yok. 'Simülatör' sekmesinden yeni bir program açmadan önce etkisini test edebilirsin.";
                ok.ActionType = "none";
                tips.Add(ok);
            }

            return tips;
        }

        public void ExecuteTipAction(TipItem tip)
        {
            if (tip.ActionType == "kill" && !string.IsNullOrEmpty(tip.ActionTarget))
            {
                PromptAndKillApp(tip.ActionTarget);
            }
            else if (tip.ActionType == "taskmgr")
            {
                try { Process.Start("taskmgr.exe"); } catch { }
            }
            else if (tip.ActionType == "startup")
            {
                try { Process.Start("ms-settings:startupapps"); } catch { }
            }
        }

        public static bool IsProtectedProcess(string name)
        {
            string[] blocked = new string[] {
                "System", "Idle", "svchost", "csrss", "wininit", "services",
                "lsass", "smss", "winlogon", "dwm", "explorer", "MsMpEng",
                "Memory Compression", "Registry", "CpuNabiz", "GoogleDriveFS"
            };
            foreach (string b in blocked)
            {
                if (string.Equals(name, b, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public void PromptAndKillApp(string appName)
        {
            if (IsProtectedProcess(appName)) return;
            DialogResult res = MessageBox.Show(
                string.Format("'{0}' uygulamasının tüm süreçleri kapatılsın mı?\n(Kaydedilmemiş çalışmaların varsa önce kaydet.)", appName),
                "CPU Nabız — Uygulama Kapat",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res == DialogResult.Yes)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(appName))
                    {
                        try { p.Kill(); } catch { }
                        finally { p.Dispose(); }
                    }
                    SampleOnce();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Kapatılamadı: " + ex.Message, "CPU Nabız");
                }
            }
        }

        private bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    return key != null && key.GetValue("CpuNabiz") != null;
                }
            }
            catch { return false; }
        }

        private void ToggleAutoStart()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (key.GetValue("CpuNabiz") == null)
                    {
                        key.SetValue("CpuNabiz", "\"" + Application.ExecutablePath + "\"");
                        menuAutoStart.Checked = true;
                    }
                    else
                    {
                        key.DeleteValue("CpuNabiz", false);
                        menuAutoStart.Checked = false;
                    }
                }
            }
            catch { }
        }

        private void LoadOrSeedHistory()
        {
            try
            {
                if (File.Exists(dataPath))
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = File.ReadAllText(dataPath);
                    HistoryData loaded = ser.Deserialize<HistoryData>(json);
                    if (loaded != null && loaded.Apps != null)
                    {
                        if (loaded.HourlyCpuSum == null || loaded.HourlyCpuSum.Length != 24) loaded.HourlyCpuSum = new double[24];
                        if (loaded.HourlyCount == null || loaded.HourlyCount.Length != 24) loaded.HourlyCount = new int[24];
                        if (loaded.Spikes == null) loaded.Spikes = new List<SpikeEvent>();
                        History = loaded;
                        return;
                    }
                }
            }
            catch { }

            History = new HistoryData();
            // Seed with neutral generic baseline estimates (updated automatically with live data)
            SeedApp("chrome", 1.5, 6.0, 1200, 1800, 0, "Tarayıcı (sekme sayısına göre değişir)");
            SeedApp("msedgewebview2", 2.0, 6.5, 900, 1500, 0, "Gömülü WebView2 uygulamaları");
            SeedApp("Spotify", 1.8, 5.5, 450, 700, 0, "Müzik istemcisi");
            SeedApp("OUTLOOK", 0.6, 2.0, 200, 320, 0, "E-posta istemcisi");
            SeedApp("Telegram", 0.5, 1.8, 180, 280, 0, "Mesajlaşma");
            SaveHistory();
        }

        private void SeedApp(string name, double avgCpu, double peakCpu, double avgRam, double peakRam, int spikes, string note)
        {
            History.Apps[name] = new AppProfile
            {
                Name = name,
                AvgCpuPct = avgCpu,
                PeakCpuPct = peakCpu,
                AvgRamMB = avgRam,
                PeakRamMB = peakRam,
                Samples = 20,
                SpikeCount = spikes,
                LastSeen = "2026-12-22 10:21",
                Note = note
            };
        }

        private void SaveHistory()
        {
            try
            {
                History.LastSaved = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(History);
                File.WriteAllText(dataPath, json);
            }
            catch { }
        }

        private void ExitCleanly()
        {
            sampleTimer.Stop();
            SaveHistory();
            trayIcon.Visible = false;
            badge.Close();
            dashboard.Close();
            Application.Exit();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool createdNew;
            using (System.Threading.Mutex mutex = new System.Threading.Mutex(true, "CpuNabizSingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("CPU Nabız zaten çalışıyor! Sağ alttaki sistem tepsisinden veya mini göstergeden açabilirsin.", "CPU Nabız");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new AppController());
            }
        }
    }
}
