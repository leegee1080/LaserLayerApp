// MainForm.cs - OWNER: agent D (UI). The 5-step wizard.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LaserLayer
{
    /// <summary>Small "working" window shown by MainForm.RunBusy during slow steps.</summary>
    internal sealed class BusyForm : Form
    {
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

        /// <summary>Closes itself as soon as isDone() returns true (checked every 50 ms).</summary>
        public BusyForm(string message, Func<bool> isDone)
        {
            timer.Interval = 50;
            timer.Tick += delegate { if (isDone()) { timer.Stop(); Close(); } };
            Shown += delegate { if (isDone()) Close(); else timer.Start(); };
            FormClosed += delegate { timer.Stop(); timer.Dispose(); };
            Font = UiUtil.UiFont();
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Text = "LaserLayer";
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(UiUtil.S(16));
            FlowLayoutPanel f = new FlowLayoutPanel();
            f.FlowDirection = FlowDirection.TopDown;
            f.AutoSize = true;
            Label l = new Label();
            l.Text = message;
            l.AutoSize = true;
            l.Margin = new Padding(0, 0, 0, UiUtil.S(8));
            ProgressBar pb = new ProgressBar();
            pb.Style = ProgressBarStyle.Marquee;
            pb.MarqueeAnimationSpeed = 30;
            pb.Size = new Size(UiUtil.S(280), UiUtil.S(18));
            f.Controls.Add(l);
            f.Controls.Add(pb);
            Controls.Add(f);
        }
    }

    public sealed class MainForm : Form
    {
        private readonly AppSettings settings;

        // ---- state ----
        private string sourcePath;
        private GrayImage sourceGray, workGray, dispSrc, dispWork;
        private int otsu = 128;
        private bool suppress;
        private Rectangle bounds;
        private bool boundsValid;
        private double widthMm;
        private ProcessedSource processed;
        private string processedKey;
        private LayerPlan plan;
        private LayerResult levels, result;
        private HashSet<int> selection = new HashSet<int>();
        private Stack<LayerPlan> undo = new Stack<LayerPlan>();
        private int step = 1;
        private int curLevel = 1;          // internal level shown on the layer page (1 = Background)
        private SheetResult sheetResult;   // cached "one sheet" layout, valid until the result, the tray or the cells change
        private SheetResult sheetView;     // the same layout with EVERY design on it (for the grid); sheetResult is the ticked subset
        private string projectPath;        // the .laserlayer file of this project, null = none yet
        private bool dirty;                // unsaved changes
        private bool loadingProject;       // restoring a project: nothing counts as a change
        private string designName;         // name of the current design (image file name without extension)
        private bool curIncluded = true;   // is the current design ticked on the sheet?
        private int[] pendingCells;        // sheet cells read from a project, applied when the items exist
        private string exportParent;
        private string exportedFolder;
        private string step2PreviewKey;

        /// <summary>Tests set this to false so closing the form does not write the user's settings file.</summary>
        public bool SaveSettingsOnClose = true;

        // ---- shell controls ----
        private MenuStrip menu;
        private ToolStripMenuItem miUndo;
        private List<Label> stepLabels = new List<Label>();
        private FlowLayoutPanel header;
        private TableLayoutPanel headerBar;
        private Label lblShortcuts;
        private Font smallFont;
        private Panel body;
        private Panel panelImport, panelSize, panelLayer, panelPreview, panelExport;
        private Label status;
        private Button btnBack, btnNext;

        // step 1
        private Label emptyLabel, lblInfo, lblHint, lblThValue;
        private TableLayoutPanel imageTable;
        private ImageCanvas cvOriginal, cvBw;
        private CheckBox chkAuto, chkInvert;
        private RadioButton rbModeBw, rbModeTones, rbModeColors;
        private Label lblSugColors;
        private Panel pnlColors;
        private ListView lvColors;
        private ImageList colorImages;
        private NumericUpDown nudColorGray, nudColorDiff;
        private Button[] btnQuickGray;
        private Button btnFindColors;
        private ColorImage sourceColor, dispColor;
        private ColorOptions colorOptions = new ColorOptions();
        private Label lblSugBw, lblSugTones, lblThTitle, lblToneDiff, lblTexture, lblTexUnit, lblImgTitle2;
        private FlowLayoutPanel flowMode, flowToneNotes;
        private NumericUpDown nudToneDiff, nudTexture;
        private double textureMm = 0.3, toneMinWidthMm = 0.8;
        private ShapeMode suggestedMode = ShapeMode.BlackWhite;
        private readonly System.Windows.Forms.Timer previewTimer = new System.Windows.Forms.Timer();
        private TrackBar trackTh;
        private Bitmap origBmp, bwBmp;

        // step 2
        private NumericUpDown nudWidth;
        private Label lblWidthUnit, lblHeight, lblCanvas, lblRes, lblPx, lblWarn;
        private ImageCanvas cvSize;
        private Bitmap sizeBmp;

        // layer count (on the Size step)
        private RadioButton[] rbLayers = new RadioButton[4];

        // layer page
        private Label lblLayerTitle, lblLayerInfo, lblSelCount, lblEffectDesc;
        private CheckBox chkOnLayer, chkHole, chkMerge, chkJoin, chkEngrave;
        private ComboBox cboEffect;
        private FlowLayoutPanel darkRow;
        private TrackBar trkDark;
        private Label lblDarkVal;
        private System.Windows.Forms.Timer darkTimer;
        private Button btnSelAll, btnClearSel, btnResetSel, btnUndo, btnResetLayer;
        private bool suppressTools;
        private List<Swatch> legendSwatches = new List<Swatch>();
        private ImageCanvas cvLayers;
        private Bitmap overlayBmp;

        // step 4
        private ListBox lstPreview;
        private ImageCanvas cvPreview;
        private List<string> previewKeys = new List<string>();
        private Dictionary<int, Bitmap> previewCache = new Dictionary<int, Bitmap>();
        private Dictionary<int, List<PointF[]>> previewAnts = new Dictionary<int, List<PointF[]>>();
        private bool fillingPreview;

        // step 5
        private TextBox txtFolder;
        private ListView lvFiles;
        private Label lblSizeBig;
        private Button btnExport, btnOpenFolder;
        private RadioButton rbOutLayers, rbOutSheet;
        private bool fillingExport;

        // several designs on one sheet (export page)
        private sealed class TrayDesign
        {
            public int Id;
            public string Name;
            public ProcessedSource Src;
            public LayerResult Result;
            public DesignRecipe Recipe;
            public bool Include = true;
            public bool IsCopy;
        }
        private List<TrayDesign> sheetTray = new List<TrayDesign>();
        private int trayCounter;
        private List<SheetItem> sheetItems = new List<SheetItem>();
        private List<string> sheetKeys = new List<string>();     // identity of each item: "cur|level" or "t<id>|level"
        private int[] sheetCells = new int[0];
        private SheetGrid sheetGrid;
        private int sheetSel = -1;                               // selected cell (global index) or -1
        private int shownSheet;
        private ImageCanvas cvSheet;
        private Control sheetLeft, sheetRight;
        private TableLayoutPanel exportMid, leftCol;
        private CheckedListBox lstDesigns;
        private Button btnAddDesign, btnAddCopy, btnRemoveDesign, btnSheetPrev, btnSheetNext;
        private Label lblSheetInfo, lblSheetNo, lblSepNote;
        private ToolStripMenuItem miSave, miSaveAs;
        private Dictionary<int, Bitmap> sheetBmps = new Dictionary<int, Bitmap>();
        private Dictionary<int, List<PointF[]>> sheetAnts = new Dictionary<int, List<PointF[]>>();
        private ContextMenuStrip cellMenu;
        private bool fillingSheet;

        public MainForm(AppSettings settings)
        {
            this.settings = settings;
            widthMm = settings.LastWidthMm;
            Font = UiUtil.UiFont();
            boldFont = new Font(Font, FontStyle.Bold);
            smallFont = new Font(Font.FontFamily, Font.Size * 0.9f);
            Text = "LaserLayer";
            // Fit the screen at any Windows display scaling (e.g. 150% on 1920x1080 would ask for 1650x1110).
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Size frame = SizeFromClientSize(new Size(100, 100)) - new Size(100, 100);
            Size want = new Size(UiUtil.S(1200), UiUtil.S(820));
            MinimumSize = new Size(Math.Min(UiUtil.S(1000), wa.Width), Math.Min(UiUtil.S(680), wa.Height));
            ClientSize = new Size(Math.Min(want.Width, wa.Width - frame.Width), Math.Min(want.Height, wa.Height - frame.Height));
            StartPosition = FormStartPosition.CenterScreen;
            if (want.Width + frame.Width > wa.Width || want.Height + frame.Height > wa.Height)
                WindowState = FormWindowState.Maximized;
            BuildShell();
            BuildStep1();
            BuildStep2();
            BuildLayerPage();
            BuildPreviewPage();
            BuildExportPage();
            RebuildHeader();
            ApplyLegendColors();
            EnableDrop(this);
            ShowPanel(1);
            UpdateChrome();
            Shown += delegate
            {
                if (string.IsNullOrEmpty(StartupFile)) return;
                if (IsProjectFile(StartupFile)) OpenProject(StartupFile);
                else OpenImage(StartupFile);
            };
            FormClosed += delegate
            {
                if (SaveSettingsOnClose) settings.Save();
                DisposeBitmaps();
                if (lvColors != null) lvColors.SmallImageList = null;
                if (colorImages != null) { colorImages.Dispose(); colorImages = null; }
                if (cellMenu != null) { cellMenu.Dispose(); cellMenu = null; }
                if (smallFont != null) { smallFont.Dispose(); smallFont = null; }
            };
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!e.Cancel && !ConfirmDiscardChanges()) e.Cancel = true;
            base.OnFormClosing(e);
        }

        /// <summary>Image or project to open once the window is shown (command-line argument).</summary>
        public string StartupFile { get; set; }

        /// <summary>1..StepCount</summary>
        public int CurrentStep { get { return step; } }

        // =====================================================================
        // Construction helpers
        // =====================================================================

        private static Label NewLabel(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.UseMnemonic = false;
            l.Margin = new Padding(UiUtil.S(3), UiUtil.S(6), UiUtil.S(3), UiUtil.S(3));
            return l;
        }

        private static Button NewButton(string text, int w, EventHandler click)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(UiUtil.S(w), UiUtil.S(30));
            b.Margin = new Padding(UiUtil.S(3));
            if (click != null) b.Click += click;
            return b;
        }

        private void BuildShell()
        {
            menu = new MenuStrip();
            ToolStripMenuItem file = new ToolStripMenuItem("&File");
            ToolStripMenuItem open = new ToolStripMenuItem("&Open image…");
            open.ShortcutKeys = Keys.Control | Keys.O;
            open.Click += delegate { BrowseForImage(); };
            ToolStripMenuItem exit = new ToolStripMenuItem("E&xit");
            exit.Click += delegate { Close(); };
            ToolStripMenuItem openProj = new ToolStripMenuItem("Open &project…");
            openProj.ShortcutKeys = Keys.Control | Keys.Shift | Keys.O;
            openProj.Click += delegate { BrowseForProject(); };
            miSave = new ToolStripMenuItem("&Save project");
            miSave.ShortcutKeys = Keys.Control | Keys.S;
            miSave.Click += delegate { SaveProject(); };
            miSaveAs = new ToolStripMenuItem("Save project &as…");
            miSaveAs.ShortcutKeys = Keys.Control | Keys.Shift | Keys.S;
            miSaveAs.Click += delegate { SaveProjectAs(); };
            miSave.Enabled = false;
            miSaveAs.Enabled = false;
            file.DropDownItems.Add(open);
            file.DropDownItems.Add(openProj);
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(miSave);
            file.DropDownItems.Add(miSaveAs);
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(exit);
            file.DropDownOpening += delegate { UpdateSaveItems(); };

            ToolStripMenuItem edit = new ToolStripMenuItem("&Edit");
            miUndo = new ToolStripMenuItem("&Undo");
            miUndo.ShortcutKeys = Keys.Control | Keys.Z;
            miUndo.Click += delegate { DoUndo(); };
            ToolStripMenuItem prefs = new ToolStripMenuItem("&Preferences…");
            prefs.ShortcutKeys = Keys.Control | Keys.P;
            prefs.Click += delegate { ShowPreferences(); };
            edit.DropDownItems.Add(miUndo);
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(prefs);
            edit.DropDownOpening += delegate { miUndo.Enabled = IsLayerStep(step) && undo.Count > 0; };

            ToolStripMenuItem help = new ToolStripMenuItem("&Help");
            ToolStripMenuItem tut = new ToolStripMenuItem("&Tutorial");
            tut.ShortcutKeys = Keys.F1;
            tut.Click += delegate { ShowTutorial(); };
            ToolStripMenuItem about = new ToolStripMenuItem("&About LaserLayer");
            about.Click += delegate
            {
                Msg("LaserLayer 1.5.1 - layered laser art for LaserGRBL\r\n\r\nAn app made by Mitch for big duu and little duu.",
                    "About LaserLayer", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            help.DropDownItems.Add(tut);
            help.DropDownItems.Add(BuildShortcutsMenu());
            help.DropDownItems.Add(about);

            menu.Items.Add(file);
            menu.Items.Add(edit);
            menu.Items.Add(help);
            MainMenuStrip = menu;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // header
            headerBar = new TableLayoutPanel();
            headerBar.AutoSize = true;
            headerBar.Dock = DockStyle.Fill;
            headerBar.ColumnCount = 2;
            headerBar.RowCount = 1;
            headerBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            headerBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            headerBar.BackColor = SystemColors.ControlLightLight;
            headerBar.Margin = new Padding(0);
            header = new FlowLayoutPanel();
            header.AutoSize = true;
            header.WrapContents = false;
            header.Margin = new Padding(0);
            header.Padding = new Padding(UiUtil.S(10), UiUtil.S(6), UiUtil.S(10), UiUtil.S(6));
            header.BackColor = SystemColors.ControlLightLight;
            lblShortcuts = new Label();
            lblShortcuts.AutoSize = false;
            lblShortcuts.Dock = DockStyle.Fill;
            lblShortcuts.Height = UiUtil.S(32);
            lblShortcuts.TextAlign = ContentAlignment.MiddleRight;
            lblShortcuts.Font = smallFont;
            lblShortcuts.ForeColor = SystemColors.GrayText;
            lblShortcuts.UseMnemonic = false;
            lblShortcuts.Margin = new Padding(0, 0, UiUtil.S(10), 0);
            lblShortcuts.Visible = false;
            headerBar.Controls.Add(header, 0, 0);
            headerBar.Controls.Add(lblShortcuts, 1, 0);
            headerBar.SizeChanged += delegate { UpdateShortcutStrip(); };
            root.Controls.Add(headerBar, 0, 0);

            body = new Panel();
            body.Dock = DockStyle.Fill;
            root.Controls.Add(body, 0, 1);

            // footer
            TableLayoutPanel footer = new TableLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.AutoSize = true;
            footer.ColumnCount = 3;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.Padding = new Padding(UiUtil.S(10), UiUtil.S(6), UiUtil.S(10), UiUtil.S(8));
            status = new Label();
            status.AutoEllipsis = true;
            status.Dock = DockStyle.Fill;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.AutoSize = false;
            status.Height = UiUtil.S(30);
            btnBack = NewButton("‹ &Back", 100, delegate { GoBackClick(); });
            btnNext = NewButton("&Next ›", 100, delegate { GoNextClick(); });
            footer.Controls.Add(status, 0, 0);
            footer.Controls.Add(btnBack, 1, 0);
            footer.Controls.Add(btnNext, 2, 0);
            root.Controls.Add(footer, 0, 2);

            Controls.Add(root);
            Controls.Add(menu);
        }

        private Panel NewStepPanel()
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.Padding = new Padding(UiUtil.S(10));
            p.Visible = false;
            body.Controls.Add(p);
            return p;
        }

        private static ImageCanvas NewCanvas()
        {
            ImageCanvas c = new ImageCanvas();
            c.Dock = DockStyle.Fill;
            return c;
        }

        // ---- step 1 ----
        private void BuildStep1()
        {
            Panel p = NewStepPanel();
            panelImport = p;
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 1;
            t.RowCount = 6;
            for (int ri = 0; ri < 5; ri++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            FlowLayoutPanel top = new FlowLayoutPanel();
            top.AutoSize = true;
            top.Dock = DockStyle.Fill;
            top.WrapContents = false;
            Button open = NewButton("Open image…", 130, delegate { BrowseForImage(); });
            lblInfo = NewLabel("No image loaded.");
            lblInfo.Margin = new Padding(UiUtil.S(10), UiUtil.S(8), 0, 0);
            top.Controls.Add(open);
            top.Controls.Add(lblInfo);
            t.Controls.Add(top, 0, 0);

            flowMode = new FlowLayoutPanel();
            flowMode.AutoSize = true;
            flowMode.Dock = DockStyle.Fill;
            flowMode.WrapContents = true;
            Label shl = NewLabel("Shapes from");
            rbModeBw = new RadioButton();
            rbModeBw.Text = "Black and white (threshold)";
            rbModeBw.AutoSize = true;
            rbModeBw.Checked = true;
            rbModeBw.Margin = new Padding(UiUtil.S(3), UiUtil.S(6), UiUtil.S(3), UiUtil.S(3));
            rbModeBw.CheckedChanged += delegate { if (rbModeBw.Checked) OnShapeModeChanged(); };
            lblSugBw = NewLabel("Suggested for this image");
            lblSugBw.ForeColor = SystemColors.GrayText;
            lblSugBw.Visible = false;
            lblSugBw.Margin = new Padding(0, UiUtil.S(8), UiUtil.S(12), UiUtil.S(3));
            rbModeTones = new RadioButton();
            rbModeTones.Text = "Grey tones (each flat tone is a shape)";
            rbModeTones.AutoSize = true;
            rbModeTones.Margin = new Padding(UiUtil.S(3), UiUtil.S(6), UiUtil.S(3), UiUtil.S(3));
            rbModeTones.CheckedChanged += delegate { if (rbModeTones.Checked) OnShapeModeChanged(); };
            lblSugTones = NewLabel("Suggested for this image");
            lblSugTones.ForeColor = SystemColors.GrayText;
            lblSugTones.Visible = false;
            lblSugTones.Margin = new Padding(0, UiUtil.S(8), UiUtil.S(3), UiUtil.S(3));
            rbModeColors = new RadioButton();
            rbModeColors.Text = "Colours (each colour is a shape)";
            rbModeColors.AutoSize = true;
            rbModeColors.Enabled = false;
            rbModeColors.Margin = new Padding(UiUtil.S(14), UiUtil.S(6), UiUtil.S(3), UiUtil.S(3));
            rbModeColors.CheckedChanged += delegate { if (rbModeColors.Checked) OnShapeModeChanged(); };
            lblSugColors = NewLabel("Suggested for this image");
            lblSugColors.ForeColor = SystemColors.GrayText;
            lblSugColors.Visible = false;
            lblSugColors.Margin = new Padding(0, UiUtil.S(8), UiUtil.S(3), UiUtil.S(3));
            flowMode.Controls.Add(shl);
            flowMode.Controls.Add(rbModeBw);
            flowMode.Controls.Add(lblSugBw);
            flowMode.Controls.Add(rbModeTones);
            flowMode.Controls.Add(lblSugTones);
            flowMode.Controls.Add(rbModeColors);
            flowMode.Controls.Add(lblSugColors);
            t.Controls.Add(flowMode, 0, 1);

            FlowLayoutPanel ctl = new FlowLayoutPanel();
            ctl.AutoSize = true;
            ctl.Dock = DockStyle.Fill;
            ctl.WrapContents = false;
            chkAuto = new CheckBox();
            chkAuto.Text = "Auto threshold";
            chkAuto.Checked = true;
            chkAuto.AutoSize = true;
            chkAuto.Margin = new Padding(UiUtil.S(3), UiUtil.S(6), UiUtil.S(10), UiUtil.S(3));
            chkAuto.CheckedChanged += delegate { OnThresholdModeChanged(); };
            Label thl = NewLabel("Threshold");
            lblThTitle = thl;
            trackTh = new TrackBar();
            trackTh.Minimum = 1;
            trackTh.Maximum = 254;
            trackTh.Value = 128;
            trackTh.TickStyle = TickStyle.None;
            trackTh.AutoSize = false;
            trackTh.Size = new Size(UiUtil.S(260), UiUtil.S(32));
            trackTh.Enabled = false;
            trackTh.ValueChanged += delegate { OnThresholdSlider(); };
            lblThValue = NewLabel("128");
            lblThValue.AutoSize = false;
            lblThValue.Width = UiUtil.S(36);
            chkInvert = new CheckBox();
            chkInvert.Text = "Invert (design is white on black)";
            chkInvert.AutoSize = true;
            chkInvert.Margin = new Padding(UiUtil.S(20), UiUtil.S(6), UiUtil.S(3), UiUtil.S(3));
            chkInvert.CheckedChanged += delegate { OnInvertChanged(); };
            lblToneDiff = NewLabel("Tone difference");
            nudToneDiff = new NumericUpDown();
            nudToneDiff.Minimum = 2;
            nudToneDiff.Maximum = 64;
            nudToneDiff.Value = new ToneOptions().ToneDifference;
            nudToneDiff.Width = UiUtil.S(60);
            nudToneDiff.Margin = new Padding(UiUtil.S(3), UiUtil.S(3), UiUtil.S(14), UiUtil.S(3));
            nudToneDiff.ValueChanged += delegate { OnToneOptionChanged(); };
            lblTexture = NewLabel("Ignore texture finer than");
            nudTexture = new NumericUpDown();
            nudTexture.Width = UiUtil.S(70);
            nudTexture.Margin = new Padding(UiUtil.S(3), UiUtil.S(3), 0, UiUtil.S(3));
            nudTexture.ValueChanged += delegate { OnToneOptionChanged(); };
            lblTexUnit = NewLabel("mm");
            lblTexUnit.Margin = new Padding(0, UiUtil.S(6), UiUtil.S(14), UiUtil.S(3));
            ConfigureTextureBox();
            ctl.Controls.Add(chkAuto);
            ctl.Controls.Add(thl);
            ctl.Controls.Add(trackTh);
            ctl.Controls.Add(lblThValue);
            ctl.Controls.Add(lblToneDiff);
            ctl.Controls.Add(nudToneDiff);
            ctl.Controls.Add(lblTexture);
            ctl.Controls.Add(nudTexture);
            ctl.Controls.Add(lblTexUnit);
            ctl.Controls.Add(chkInvert);
            t.Controls.Add(ctl, 0, 2);

            flowToneNotes = new FlowLayoutPanel();
            flowToneNotes.AutoSize = true;
            flowToneNotes.Dock = DockStyle.Fill;
            flowToneNotes.WrapContents = true;
            Label n1 = NewLabel("Tone difference: tones closer than this count as one tone.");
            Label n2 = NewLabel("Texture: dithering, hatching and shading finer than this stay inside their shape.");
            n1.ForeColor = SystemColors.GrayText;
            n2.ForeColor = SystemColors.GrayText;
            n1.Margin = new Padding(UiUtil.S(3), 0, UiUtil.S(14), UiUtil.S(3));
            n2.Margin = new Padding(UiUtil.S(3), 0, UiUtil.S(3), UiUtil.S(3));
            flowToneNotes.Controls.Add(n1);
            flowToneNotes.Controls.Add(n2);
            flowToneNotes.Visible = false;
            t.Controls.Add(flowToneNotes, 0, 3);

            lblHint = NewLabel("");
            lblHint.ForeColor = Color.FromArgb(170, 60, 0);
            lblHint.Font = new Font(Font, FontStyle.Bold);
            t.Controls.Add(lblHint, 0, 4);

            previewTimer.Interval = 250;
            previewTimer.Tick += delegate { previewTimer.Stop(); UpdateBw(); };

            Panel area = new Panel();
            area.Dock = DockStyle.Fill;
            emptyLabel = new Label();
            emptyLabel.Dock = DockStyle.Fill;
            emptyLabel.TextAlign = ContentAlignment.MiddleCenter;
            emptyLabel.Text = "Drop a black-and-white JPG or PNG here, or click Open image…";
            emptyLabel.Font = new Font(Font.FontFamily, Font.Size * 1.4f);
            emptyLabel.BorderStyle = BorderStyle.FixedSingle;
            emptyLabel.BackColor = SystemColors.ControlLightLight;
            emptyLabel.Cursor = Cursors.Hand;
            emptyLabel.Click += delegate { BrowseForImage(); };

            imageTable = new TableLayoutPanel();
            imageTable.Dock = DockStyle.Fill;
            imageTable.ColumnCount = 3;
            imageTable.RowCount = 2;
            imageTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0f));
            imageTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            imageTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            imageTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            imageTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            imageTable.Controls.Add(NewLabel("Original"), 1, 0);
            lblImgTitle2 = NewLabel("Black & white (what will be cut)");
            imageTable.Controls.Add(lblImgTitle2, 2, 0);
            cvOriginal = NewCanvas();
            cvBw = NewCanvas();
            cvOriginal.Margin = new Padding(UiUtil.S(3));
            cvBw.Margin = new Padding(UiUtil.S(3));
            imageTable.Controls.Add(cvOriginal, 1, 1);
            imageTable.Controls.Add(cvBw, 2, 1);
            BuildColorPanel();
            imageTable.Controls.Add(pnlColors, 0, 0);
            imageTable.SetRowSpan(pnlColors, 2);
            imageTable.Visible = false;
            area.Controls.Add(imageTable);
            area.Controls.Add(emptyLabel);
            t.Controls.Add(area, 0, 5);
            p.Controls.Add(t);
            ApplyModeUi();
        }

        private const int ColorPanelWidth = 410;

        /// <summary>The colour table and its controls: the left column of step 1 in colour mode.</summary>
        private void BuildColorPanel()
        {
            pnlColors = new Panel();
            pnlColors.Dock = DockStyle.Fill;
            pnlColors.Visible = false;
            TableLayoutPanel c = new TableLayoutPanel();
            c.Dock = DockStyle.Fill;
            c.ColumnCount = 1;
            c.RowCount = 5;
            c.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            c.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            c.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            c.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            c.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label title = NewLabel("Colours (pick what each one engraves as)");
            c.Controls.Add(title, 0, 0);

            colorImages = new ImageList();
            colorImages.ColorDepth = ColorDepth.Depth24Bit;
            colorImages.ImageSize = new Size(UiUtil.S(16), UiUtil.S(16));
            lvColors = new ListView();
            lvColors.Dock = DockStyle.Fill;
            lvColors.View = View.Details;
            lvColors.CheckBoxes = false;
            lvColors.FullRowSelect = true;
            lvColors.MultiSelect = true;
            lvColors.HideSelection = false;
            lvColors.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lvColors.SmallImageList = colorImages;
            lvColors.Margin = new Padding(UiUtil.S(3));
            lvColors.Columns.Add("Colour", UiUtil.S(105));
            lvColors.Columns.Add("Hex", UiUtil.S(70));
            lvColors.Columns.Add("Share", UiUtil.S(55));
            lvColors.Columns.Add("Engrave as", UiUtil.S(85));
            lvColors.SelectedIndexChanged += delegate { OnColorSelectionChanged(); };
            c.Controls.Add(lvColors, 0, 1);

            FlowLayoutPanel g = new FlowLayoutPanel();
            g.AutoSize = true;
            g.Dock = DockStyle.Fill;
            g.WrapContents = true;
            Label gl = NewLabel("Engrave as");
            nudColorGray = new NumericUpDown();
            nudColorGray.Minimum = 0;
            nudColorGray.Maximum = 100;
            nudColorGray.Width = UiUtil.S(56);
            nudColorGray.Enabled = false;
            nudColorGray.Margin = new Padding(UiUtil.S(3), UiUtil.S(3), 0, UiUtil.S(3));
            nudColorGray.ValueChanged += delegate { OnColorGrayBox(); };
            Label gp = NewLabel("% burn");
            gp.Margin = new Padding(0, UiUtil.S(6), UiUtil.S(8), UiUtil.S(3));
            g.Controls.Add(gl);
            g.Controls.Add(nudColorGray);
            g.Controls.Add(gp);
            string[] qn = { "Black", "70%", "50%", "30%", "None" };
            int[] qv = { 100, 70, 50, 30, 0 };
            btnQuickGray = new Button[qn.Length];
            for (int i = 0; i < qn.Length; i++)
            {
                int pct = qv[i];
                Button b = NewButton(qn[i], 52, delegate { ApplyGrayPct(pct); });
                b.Height = UiUtil.S(26);
                b.Margin = new Padding(UiUtil.S(2));
                b.Enabled = false;
                btnQuickGray[i] = b;
                g.Controls.Add(b);
            }
            c.Controls.Add(g, 0, 2);

            FlowLayoutPanel d = new FlowLayoutPanel();
            d.AutoSize = true;
            d.Dock = DockStyle.Fill;
            d.WrapContents = true;
            Label dl = NewLabel("Colour difference");
            nudColorDiff = new NumericUpDown();
            nudColorDiff.Minimum = 10;
            nudColorDiff.Maximum = 150;
            nudColorDiff.Value = new ColorOptions().ColorDifference;
            nudColorDiff.Width = UiUtil.S(56);
            nudColorDiff.Margin = new Padding(UiUtil.S(3), UiUtil.S(3), UiUtil.S(8), UiUtil.S(3));
            nudColorDiff.ValueChanged += delegate { OnColorDiffChanged(); };
            btnFindColors = NewButton("Find colours again", 140, delegate { RefindPalette(); });
            btnFindColors.Height = UiUtil.S(26);
            d.Controls.Add(dl);
            d.Controls.Add(nudColorDiff);
            d.Controls.Add(btnFindColors);
            c.Controls.Add(d, 0, 3);

            Label cap = NewLabel("Colours closer than the difference count as one colour. Each colour becomes its own shape, even when two colours engrave as the same grey.");
            cap.ForeColor = SystemColors.GrayText;
            cap.MaximumSize = new Size(UiUtil.S(ColorPanelWidth - 20), 0);
            c.Controls.Add(cap, 0, 4);
            pnlColors.Controls.Add(c);
        }

        // ---- step 2 ----
        private void BuildStep2()
        {
            Panel p = NewStepPanel();
            panelSize = p;
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiUtil.S(380)));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            TableLayoutPanel left = new TableLayoutPanel();
            left.Dock = DockStyle.Fill;
            left.AutoSize = true;
            left.ColumnCount = 1;
            left.AutoScroll = false;

            Label h = NewLabel("Final width of the design");
            h.Font = new Font(Font, FontStyle.Bold);
            left.Controls.Add(h);
            FlowLayoutPanel wf = new FlowLayoutPanel();
            wf.AutoSize = true;
            wf.WrapContents = false;
            nudWidth = new NumericUpDown();
            nudWidth.Width = UiUtil.S(110);
            nudWidth.ValueChanged += delegate { OnWidthChanged(); };
            lblWidthUnit = NewLabel("mm");
            wf.Controls.Add(nudWidth);
            wf.Controls.Add(lblWidthUnit);
            left.Controls.Add(wf);

            lblHeight = NewLabel("");
            lblCanvas = NewLabel("");
            lblRes = NewLabel("");
            lblPx = NewLabel("");
            LinkLabel link = new LinkLabel();
            link.Text = "change in Preferences";
            link.AutoSize = true;
            link.Margin = new Padding(UiUtil.S(3));
            link.LinkClicked += delegate { ShowPreferences(); };
            lblWarn = NewLabel("");
            lblWarn.ForeColor = Color.FromArgb(180, 40, 0);
            lblWarn.Font = new Font(Font, FontStyle.Bold);
            lblWarn.MaximumSize = new Size(UiUtil.S(350), 0);
            left.Controls.Add(lblHeight);
            left.Controls.Add(lblCanvas);
            left.Controls.Add(lblRes);
            left.Controls.Add(link);
            left.Controls.Add(lblPx);
            left.Controls.Add(lblWarn);
            foreach (Control c in left.Controls) c.MaximumSize = new Size(UiUtil.S(360), 0);

            Label lh = NewLabel("Number of layers (including the background)");
            lh.Font = boldFont;
            lh.Margin = new Padding(UiUtil.S(3), UiUtil.S(16), UiUtil.S(3), UiUtil.S(3));
            lh.MaximumSize = new Size(UiUtil.S(360), 0);
            left.Controls.Add(lh);
            FlowLayoutPanel rf = new FlowLayoutPanel();
            rf.AutoSize = true;
            rf.WrapContents = false;
            for (int i = 0; i < 4; i++)
            {
                RadioButton rb = new RadioButton();
                rb.Text = (i + 1).ToString();
                rb.AutoSize = true;
                rb.Margin = new Padding(UiUtil.S(3), UiUtil.S(3), UiUtil.S(14), UiUtil.S(3));
                rb.Tag = i + 1;
                rb.CheckedChanged += OnLayerCountChanged;
                rbLayers[i] = rb;
                rf.Controls.Add(rb);
            }
            left.Controls.Add(rf);
            Label lcap = NewLabel("Layer 0 is the background piece. Layers 1–3 are glued on top of it.");
            lcap.ForeColor = SystemColors.GrayText;
            lcap.MaximumSize = new Size(UiUtil.S(360), 0);
            left.Controls.Add(lcap);

            cvSize = NewCanvas();
            t.Controls.Add(left, 0, 0);
            t.Controls.Add(cvSize, 1, 0);
            p.Controls.Add(t);
        }

        // ---- layer page (shared by every layer step) ----
        private Button LayerButton(string text, EventHandler click)
        {
            return LayerButton(text, click, 186);
        }

        private Button LayerButton(string text, EventHandler click, int w)
        {
            Button b = NewButton(text, w, click);
            b.Size = new Size(UiUtil.S(w), UiUtil.S(30));
            return b;
        }

        /// <summary>A toggle button: pressed = the feature is applied to the selected pieces.</summary>
        private CheckBox ToggleButton(string text)
        {
            CheckBox c = new CheckBox();
            c.Appearance = Appearance.Button;
            c.Text = text;
            c.TextAlign = ContentAlignment.MiddleCenter;
            c.Size = new Size(UiUtil.S(186), UiUtil.S(30));
            c.Margin = new Padding(UiUtil.S(3));
            c.UseMnemonic = false;
            c.CheckedChanged += OnToolToggled;
            return c;
        }

        private void AddGroup(FlowLayoutPanel left, string caption, params Control[] buttons)
        {
            Label cap = NewLabel(caption);
            cap.Font = boldFont;
            cap.Margin = new Padding(UiUtil.S(3), UiUtil.S(8), UiUtil.S(3), UiUtil.S(0));
            left.Controls.Add(cap);
            FlowLayoutPanel f = new FlowLayoutPanel();
            f.AutoSize = true;
            f.WrapContents = true;
            f.Margin = new Padding(0);
            f.MaximumSize = new Size(UiUtil.S(392), 0);
            foreach (Control b in buttons) f.Controls.Add(b);
            left.Controls.Add(f);
        }

        private void BuildLayerPage()
        {
            Panel p = NewStepPanel();
            panelLayer = p;
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiUtil.S(410)));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            FlowLayoutPanel left = new FlowLayoutPanel();
            left.Dock = DockStyle.Fill;
            left.FlowDirection = FlowDirection.TopDown;
            left.WrapContents = false;
            left.AutoScroll = true;

            int textW = UiUtil.S(360);

            lblLayerTitle = NewLabel("");
            lblLayerTitle.Font = new Font(Font.FontFamily, Font.Size * 1.3f, FontStyle.Bold);
            left.Controls.Add(lblLayerTitle);

            Label steps = NewLabel(
                "1. Click or lasso pieces. A tool stays pressed while it applies; press it again to undo it.\r\n" +
                "2. Pick what to engrave and how.\r\n" +
                "3. Check the picture, then press Next.");
            steps.MaximumSize = new Size(textW, 0);
            steps.ForeColor = SystemColors.GrayText;
            steps.Margin = new Padding(UiUtil.S(3), UiUtil.S(0), UiUtil.S(3), UiUtil.S(3));
            left.Controls.Add(steps);

            TableLayoutPanel leg = new TableLayoutPanel();
            leg.AutoSize = true;
            leg.ColumnCount = 4;
            for (int i = 0; i < 4; i++) leg.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            string[] legNames = { "Cut line (dotted)", "Engraved", "Through-hole", "Merged, not cut (engraved detail)", "Selected" };
            legendSwatches.Clear();
            for (int i = 0; i < 5; i++)
            {
                Swatch sw = new Swatch();
                if (i == 0) sw.Mode = SwatchMode.CutLine;
                else if (i == 1) sw.Mode = SwatchMode.Solid;
                else if (i == 2) sw.Mode = SwatchMode.Hole;
                else if (i == 3) sw.Mode = SwatchMode.Hatch;
                else sw.Mode = SwatchMode.Selected;
                legendSwatches.Add(sw);
                Label ln = NewLabel(legNames[i]);
                ln.Margin = new Padding(UiUtil.S(3), UiUtil.S(3), UiUtil.S(10), UiUtil.S(3));
                int col = (i % 2) * 2, row = i / 2;
                leg.Controls.Add(sw, col, row);
                leg.Controls.Add(ln, col + 1, row);
            }
            left.Controls.Add(leg);

            lblLayerInfo = NewLabel("");
            lblLayerInfo.Margin = new Padding(UiUtil.S(3), UiUtil.S(3), UiUtil.S(3), UiUtil.S(0));
            left.Controls.Add(lblLayerInfo);
            lblSelCount = NewLabel("Nothing selected");
            lblSelCount.Font = boldFont;
            lblSelCount.Margin = new Padding(UiUtil.S(3), UiUtil.S(0), UiUtil.S(3), UiUtil.S(0));
            left.Controls.Add(lblSelCount);

            chkOnLayer = ToggleButton("Cut on this layer");
            chkHole = ToggleButton("Through-hole");
            chkMerge = ToggleButton("Merge into surrounding");
            chkJoin = ToggleButton("Join together");
            AddGroup(left, "Cut out", chkOnLayer, chkHole, chkMerge, chkJoin);

            chkEngrave = ToggleButton("Engrave");
            chkEngrave.Width = UiUtil.S(110);
            FlowLayoutPanel effRow = new FlowLayoutPanel();
            effRow.AutoSize = true;
            effRow.WrapContents = false;
            effRow.Margin = new Padding(0);
            Label effLabel = NewLabel("Effect");
            effLabel.Margin = new Padding(UiUtil.S(3), UiUtil.S(8), UiUtil.S(3), UiUtil.S(3));
            cboEffect = new ComboBox();
            cboEffect.DropDownStyle = ComboBoxStyle.DropDownList;
            cboEffect.Width = UiUtil.S(160);
            cboEffect.Margin = new Padding(UiUtil.S(3), UiUtil.S(5), UiUtil.S(3), UiUtil.S(3));
            foreach (string en in EngraveEffects.AllNames()) cboEffect.Items.Add(en);
            cboEffect.SelectedIndexChanged += OnEffectChanged;
            effRow.Controls.Add(effLabel);
            effRow.Controls.Add(cboEffect);
            lblEffectDesc = NewLabel("");
            lblEffectDesc.ForeColor = SystemColors.GrayText;
            lblEffectDesc.MaximumSize = new Size(textW, 0);
            lblEffectDesc.Margin = new Padding(UiUtil.S(3), UiUtil.S(0), UiUtil.S(3), UiUtil.S(0));
            Label engCap = NewLabel("Engrave");
            engCap.Font = boldFont;
            engCap.Margin = new Padding(UiUtil.S(3), UiUtil.S(8), UiUtil.S(3), UiUtil.S(0));
            left.Controls.Add(engCap);
            FlowLayoutPanel engRow = new FlowLayoutPanel();
            engRow.AutoSize = true;
            engRow.WrapContents = false;
            engRow.Margin = new Padding(0);
            engRow.Controls.Add(chkEngrave);
            engRow.Controls.Add(effRow);
            left.Controls.Add(engRow);

            // darkness of the engraving, shown once an effect is chosen
            darkRow = new FlowLayoutPanel();
            darkRow.AutoSize = true;
            darkRow.WrapContents = false;
            darkRow.Margin = new Padding(0);
            Label darkLabel = NewLabel("Darkness");
            darkLabel.Margin = new Padding(UiUtil.S(3), UiUtil.S(8), UiUtil.S(3), UiUtil.S(3));
            trkDark = new TrackBar();
            trkDark.Minimum = 0;
            trkDark.Maximum = 100;
            trkDark.TickFrequency = 10;
            trkDark.SmallChange = 1;
            trkDark.LargeChange = 10;
            trkDark.Value = 100;
            trkDark.Width = UiUtil.S(190);
            trkDark.AutoSize = false;
            trkDark.Height = UiUtil.S(30);
            lblDarkVal = NewLabel("100%");
            lblDarkVal.Margin = new Padding(UiUtil.S(3), UiUtil.S(8), UiUtil.S(3), UiUtil.S(3));
            darkTimer = new System.Windows.Forms.Timer();
            darkTimer.Interval = 250;
            darkTimer.Tick += delegate { darkTimer.Stop(); ApplyDarkness(); };
            trkDark.ValueChanged += delegate
            {
                lblDarkVal.Text = trkDark.Value + "%";
                if (suppressTools) return;
                darkTimer.Stop();
                darkTimer.Start();
            };
            darkRow.Controls.Add(darkLabel);
            darkRow.Controls.Add(trkDark);
            darkRow.Controls.Add(lblDarkVal);
            darkRow.Visible = false;
            left.Controls.Add(darkRow);
            left.Controls.Add(lblEffectDesc);

            btnSelAll = LayerButton("Select all", delegate { DoSelectAll(); });
            btnClearSel = LayerButton("Clear selection", delegate { DoClearSelection(); });
            AddGroup(left, "Select", btnSelAll, btnClearSel);

            btnResetSel = LayerButton("Reset to automatic", delegate { DoResetSelection(); });
            btnUndo = LayerButton("Undo", delegate { DoUndo(); });
            btnResetLayer = LayerButton("Reset this layer", delegate { DoResetLayer(); });
            AddGroup(left, "Edit", btnResetSel, btnUndo, btnResetLayer);

            Label holeTip = NewLabel("Through-holes (like a keyring hole) are cut through every layer, so a hole you make " +
                "on the background is already there on the later layers.");
            holeTip.MaximumSize = new Size(textW, 0);
            holeTip.ForeColor = Color.FromArgb(160, 80, 0);
            holeTip.Margin = new Padding(UiUtil.S(3), UiUtil.S(10), UiUtil.S(3), UiUtil.S(6));
            left.Controls.Add(holeTip);

            cvLayers = NewCanvas();
            cvLayers.Interactive = true;
            cvLayers.PixelClicked += OnPixelClicked;
            cvLayers.LassoCompleted += OnLassoCompleted;
            cvLayers.PixelHover += OnPixelHover;

            t.Controls.Add(left, 0, 0);
            t.Controls.Add(cvLayers, 1, 0);
            p.Controls.Add(t);
        }

        // ---- preview page ----
        private void BuildPreviewPage()
        {
            Panel p = NewStepPanel();
            panelPreview = p;
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiUtil.S(260)));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            TableLayoutPanel left = new TableLayoutPanel();
            left.Dock = DockStyle.Fill;
            left.ColumnCount = 1;
            left.RowCount = 2;
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            lstPreview = new ListBox();
            lstPreview.Dock = DockStyle.Fill;
            lstPreview.IntegralHeight = false;
            lstPreview.SelectedIndexChanged += delegate { if (!fillingPreview) ShowSelectedPreview(); };
            Label note = NewLabel("Dotted lines show where the laser cuts. Dark areas are engraved. " +
                "The saved cut files are solid black shapes for LaserGRBL Vectorize.");
            note.MaximumSize = new Size(UiUtil.S(240), 0);
            note.ForeColor = SystemColors.GrayText;
            left.Controls.Add(lstPreview, 0, 0);
            left.Controls.Add(note, 0, 1);
            cvPreview = NewCanvas();
            t.Controls.Add(left, 0, 0);
            t.Controls.Add(cvPreview, 1, 0);
            p.Controls.Add(t);
        }

        // ---- export page ----
        private void BuildExportPage()
        {
            Panel p = NewStepPanel();
            panelExport = p;
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = 1;
            t.RowCount = 6;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            TableLayoutPanel fr = new TableLayoutPanel();
            fr.Dock = DockStyle.Fill;
            fr.AutoSize = true;
            fr.ColumnCount = 3;
            fr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fr.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            fr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fr.Controls.Add(NewLabel("Output folder"), 0, 0);
            txtFolder = new TextBox();
            txtFolder.ReadOnly = true;
            txtFolder.Dock = DockStyle.Fill;
            txtFolder.Margin = new Padding(UiUtil.S(3), UiUtil.S(6), UiUtil.S(3), UiUtil.S(3));
            fr.Controls.Add(txtFolder, 1, 0);
            fr.Controls.Add(NewButton("Change…", 100, delegate { ChangeOutputFolder(); }), 2, 0);
            t.Controls.Add(fr, 0, 0);

            FlowLayoutPanel outp = new FlowLayoutPanel();
            outp.AutoSize = true;
            outp.Dock = DockStyle.Fill;
            outp.FlowDirection = FlowDirection.TopDown;
            outp.WrapContents = false;
            Label outCap = NewLabel("Output");
            outCap.Font = boldFont;
            rbOutLayers = new RadioButton();
            rbOutLayers.Text = "Separate files for each layer";
            rbOutLayers.AutoSize = true;
            rbOutLayers.Checked = true;
            rbOutSheet = new RadioButton();
            rbOutSheet.Text = "One sheet with all layers side by side";
            rbOutSheet.AutoSize = true;
            rbOutLayers.CheckedChanged += delegate { OnOutputModeChanged(); };
            rbOutSheet.CheckedChanged += delegate { OnOutputModeChanged(); };
            outp.Controls.Add(outCap);
            outp.Controls.Add(rbOutLayers);
            outp.Controls.Add(rbOutSheet);
            lblSepNote = NewLabel("Separate files are saved for this design only.");
            lblSepNote.ForeColor = SystemColors.GrayText;
            lblSepNote.Visible = false;
            outp.Controls.Add(lblSepNote);
            t.Controls.Add(outp, 0, 1);

            lvFiles = new ListView();
            lvFiles.Dock = DockStyle.Fill;
            lvFiles.View = View.Details;
            lvFiles.FullRowSelect = true;
            lvFiles.GridLines = true;
            lvFiles.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lvFiles.Columns.Add("File", UiUtil.S(300));
            lvFiles.Columns.Add("What it is", -2);
            lvFiles.Margin = new Padding(UiUtil.S(3), UiUtil.S(8), UiUtil.S(3), UiUtil.S(8));

            // middle row: [designs + files] | [sheet grid]
            exportMid = new TableLayoutPanel();
            exportMid.Dock = DockStyle.Fill;
            exportMid.ColumnCount = 2;
            exportMid.RowCount = 1;
            exportMid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            exportMid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0f));
            exportMid.Margin = new Padding(0);

            leftCol = new TableLayoutPanel();
            leftCol.Dock = DockStyle.Fill;
            leftCol.ColumnCount = 1;
            leftCol.RowCount = 2;
            leftCol.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            leftCol.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            leftCol.Margin = new Padding(0);

            TableLayoutPanel dl = new TableLayoutPanel();
            dl.AutoSize = true;
            dl.Dock = DockStyle.Fill;
            dl.ColumnCount = 1;
            dl.Margin = new Padding(0);
            Label dcap = NewLabel("Designs on the sheet");
            dcap.Font = boldFont;
            lstDesigns = new CheckedListBox();
            lstDesigns.IntegralHeight = false;
            lstDesigns.CheckOnClick = true;
            lstDesigns.Dock = DockStyle.Top;
            lstDesigns.Height = UiUtil.S(80);
            lstDesigns.Margin = new Padding(UiUtil.S(3));
            lstDesigns.ItemCheck += OnDesignTick;
            lstDesigns.SelectedIndexChanged += delegate
            {
                if (fillingSheet) return;
                btnRemoveDesign.Enabled = lstDesigns.SelectedIndex >= 0 && lstDesigns.SelectedIndex < sheetTray.Count;
            };
            FlowLayoutPanel dbtn = new FlowLayoutPanel();
            dbtn.AutoSize = true;
            dbtn.WrapContents = true;
            dbtn.Dock = DockStyle.Fill;
            dbtn.Margin = new Padding(0);
            btnAddDesign = NewButton("Add another design…", 170, delegate { DoAddDesign(); });
            btnAddCopy = NewButton("Add a copy of this design", 190, delegate { AddCopyToSheet(); });
            btnRemoveDesign = NewButton("Remove from sheet", 150, delegate { DoRemoveDesign(); });
            btnRemoveDesign.Enabled = false;
            dbtn.Controls.Add(btnAddDesign);
            dbtn.Controls.Add(btnAddCopy);
            dbtn.Controls.Add(btnRemoveDesign);
            Label tickNote = NewLabel("Untick a design to leave it out of the export. Its cells stay reserved.");
            tickNote.ForeColor = SystemColors.GrayText;
            tickNote.Font = smallFont;
            tickNote.Margin = new Padding(UiUtil.S(3), UiUtil.S(0), UiUtil.S(3), UiUtil.S(3));
            tickNote.MaximumSize = new Size(UiUtil.S(450), 0);
            dl.Controls.Add(dcap);
            dl.Controls.Add(lstDesigns);
            dl.Controls.Add(tickNote);
            dl.Controls.Add(dbtn);
            sheetLeft = dl;
            sheetLeft.Visible = false;
            lvFiles.Margin = new Padding(UiUtil.S(3), UiUtil.S(8), UiUtil.S(3), UiUtil.S(8));
            leftCol.Controls.Add(sheetLeft, 0, 0);
            leftCol.Controls.Add(lvFiles, 0, 1);

            TableLayoutPanel sr = new TableLayoutPanel();
            sr.Dock = DockStyle.Fill;
            sr.ColumnCount = 1;
            sr.RowCount = 3;
            sr.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sr.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            sr.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sr.Margin = new Padding(0);
            lblSheetInfo = NewLabel("");
            lblSheetInfo.MaximumSize = new Size(UiUtil.S(640), 0);
            cvSheet = NewCanvas();
            cvSheet.Interactive = true;
            cvSheet.Margin = new Padding(UiUtil.S(3));
            cvSheet.PixelClicked += OnSheetClicked;
            cvSheet.PixelHover += OnSheetHover;
            cvSheet.PixelRightClicked += OnSheetRightClicked;
            cvSheet.PaintOverlay += PaintSheetOverlay;
            FlowLayoutPanel pager = new FlowLayoutPanel();
            pager.AutoSize = true;
            pager.WrapContents = false;
            pager.Margin = new Padding(0);
            btnSheetPrev = NewButton("◀", 44, delegate { OnSheetPage(-1); });
            btnSheetNext = NewButton("▶", 44, delegate { OnSheetPage(1); });
            lblSheetNo = NewLabel("");
            lblSheetNo.AutoSize = false;
            lblSheetNo.Width = UiUtil.S(190);
            lblSheetNo.TextAlign = ContentAlignment.MiddleCenter;
            lblSheetNo.Margin = new Padding(UiUtil.S(3), UiUtil.S(3), UiUtil.S(3), UiUtil.S(3));
            lblSheetNo.Height = UiUtil.S(30);
            Label hint = NewLabel("Click a cell, then another cell, to swap them. Right-click a cell to choose what goes in it.");
            hint.ForeColor = SystemColors.GrayText;
            hint.Margin = new Padding(UiUtil.S(10), UiUtil.S(8), UiUtil.S(3), UiUtil.S(3));
            hint.MaximumSize = new Size(UiUtil.S(420), 0);
            pager.Controls.Add(btnSheetPrev);
            pager.Controls.Add(lblSheetNo);
            pager.Controls.Add(btnSheetNext);
            pager.Controls.Add(hint);
            sr.Controls.Add(lblSheetInfo, 0, 0);
            sr.Controls.Add(cvSheet, 0, 1);
            sr.Controls.Add(pager, 0, 2);
            sheetRight = new Panel();
            sheetRight.Dock = DockStyle.Fill;
            sheetRight.Visible = false;
            sheetRight.Controls.Add(sr);
            exportMid.Controls.Add(leftCol, 0, 0);
            exportMid.Controls.Add(sheetRight, 1, 0);
            t.Controls.Add(exportMid, 0, 2);

            FlowLayoutPanel sz = new FlowLayoutPanel();
            sz.AutoSize = true;
            sz.Dock = DockStyle.Fill;
            sz.WrapContents = false;
            lblSizeBig = NewLabel("");
            lblSizeBig.Font = new Font(Font.FontFamily, Font.Size * 1.3f, FontStyle.Bold);
            sz.Controls.Add(lblSizeBig);
            sz.Controls.Add(NewButton("Copy size", 100, delegate { CopySize(); }));
            t.Controls.Add(sz, 0, 3);

            btnExport = new Button();
            btnExport.Text = "Export";
            btnExport.Font = new Font(Font.FontFamily, Font.Size * 1.4f, FontStyle.Bold);
            btnExport.Size = new Size(UiUtil.S(260), UiUtil.S(54));
            btnExport.Margin = new Padding(UiUtil.S(3), UiUtil.S(8), UiUtil.S(3), UiUtil.S(3));
            btnExport.Click += delegate { DoExport(); };
            t.Controls.Add(btnExport, 0, 4);

            FlowLayoutPanel bot = new FlowLayoutPanel();
            bot.AutoSize = true;
            bot.Dock = DockStyle.Fill;
            btnOpenFolder = NewButton("Open folder", 130, delegate { OpenOutputFolder(); });
            btnOpenFolder.Enabled = false;
            bot.Controls.Add(btnOpenFolder);
            bot.Controls.Add(NewButton("Start over with a new image", 210, delegate { BrowseForImage(); }));
            t.Controls.Add(bot, 0, 5);
            p.Controls.Add(t);
        }

        /// <summary>A tick in the designs list was clicked (fires before the box changes, so the list is
        /// rebuilt a moment later).</summary>
        private void OnDesignTick(object sender, ItemCheckEventArgs e)
        {
            if (fillingSheet) return;
            SetIncludeFlag(e.Index, e.NewValue == CheckState.Checked);
            if (IsHandleCreated) BeginInvoke(new MethodInvoker(ApplyIncludeChange));
            else ApplyIncludeChange();
        }

        private void EnableDropOne(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += OnDragEnter;
            c.DragDrop += OnDragDrop;
        }

        private void EnableDrop(Control c)
        {
            EnableDropOne(c);
            foreach (Control child in c.Controls) EnableDrop(child);
        }

        // =====================================================================
        // Public test hooks
        // =====================================================================

        /// <summary>Load an image and show step 1. Returns false (after telling the user) if it cannot be read.</summary>
        public bool OpenImage(string path)
        {
            GrayImage g = null;
            ColorImage ci = null;
            try
            {
                RunBusy("Opening the image…", delegate
                {
                    g = ImageOps.LoadGray(path);
                    try
                    {
                        ci = ColorSegmenter.LoadColor(path);
                        if (!ColorSegmenter.HasColor(ci)) ci = null;
                    }
                    catch (NotImplementedException) { throw; }
                    catch (Exception) { ci = null; }
                });
            }
            catch (NotImplementedException) { throw; }
            catch (Exception ex)
            {
                Msg("Could not open the image.\r\n\r\n" + ex.Message, "LaserLayer",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            sourcePath = path;
            sourceGray = g;
            sourceColor = ci;
            colorOptions = new ColorOptions();
            if (sourceColor != null) colorOptions.Palette = ColorSegmenter.FindPalette(sourceColor, colorOptions.ColorDifference);
            designName = Exporter.SafeName(Path.GetFileNameWithoutExtension(path));
            projectPath = null;
            dirty = false;
            curIncluded = true;
            pendingCells = null;
            plan = new LayerPlan();
            plan.LayerCount = Math.Max(1, Math.Min(4, settings.LastLayerCount));
            plan.TinyAreaMm2 = settings.TinyAreaMm2;
            plan.KerfMm = settings.KerfMm;
            undo.Clear();
            selection.Clear();
            processed = null; processedKey = null; levels = null; result = null;
            DropCurrentFromSheet();
            curLevel = 1;
            RebuildHeader();
            exportedFolder = null; exportParent = null; step2PreviewKey = null;
            suppress = true;
            chkInvert.Checked = false;
            chkAuto.Checked = true;
            trackTh.Enabled = false;
            ToneOptions defTones = new ToneOptions();
            nudToneDiff.Value = defTones.ToneDifference;
            textureMm = defTones.TextureMm;
            toneMinWidthMm = defTones.MinWidthMm;
            ConfigureTextureBox();
            nudColorDiff.Value = colorOptions.ColorDifference;
            suggestedMode = sourceColor != null ? ShapeMode.Colors : ToneSegmenter.SuggestMode(sourceGray);
            rbModeColors.Enabled = sourceColor != null;
            rbModeBw.Checked = suggestedMode == ShapeMode.BlackWhite;
            rbModeTones.Checked = suggestedMode == ShapeMode.Tones;
            rbModeColors.Checked = suggestedMode == ShapeMode.Colors;
            FillColorTable();
            ApplyModeUi();
            suppress = false;
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(dir)) settings.LastOpenFolder = dir;
            }
            catch (Exception) { }
            Rebuild1();
            ShowStep(1);
            return true;
        }

        /// <summary>Jump to a step, running whatever processing Next would run on the way.</summary>
        public void GoToStep(int target)
        {
            if (target < 1 || target > StepCount) throw new ArgumentOutOfRangeException("target");
            if (sourceGray == null && target > 1) throw new InvalidOperationException("Open an image first.");
            while (step < target) ShowStep(step + 1);
            while (step > target) ShowStep(step - 1);
        }

        /// <summary>Test hook: select these regions on the current layer page.</summary>
        public void SelectRegions(IEnumerable<int> ids)
        {
            selection.Clear();
            if (ids != null) foreach (int id in ids) selection.Add(id);
            if (processed != null && levels != null) RefreshLayerView(false);
        }

        /// <summary>Test hook: ids of the regions that have material on the current layer page.</summary>
        public int[] RegionIdsOnLayer()
        {
            if (levels == null) return new int[0];
            return LayerBuilder.RegionsOnLayer(levels, curLevel).ToArray();
        }

        /// <summary>Number of wizard steps: Import, Size, one per layer, Preview, Export.</summary>
        public int StepCount { get { return 4 + LayerCount(); } }

        /// <summary>Step number of the page for internal level 1..N (level 1 = Background).</summary>
        public int LayerStep(int level) { return 2 + level; }

        public int PreviewStep { get { return 3 + LayerCount(); } }

        public int ExportStep { get { return 4 + LayerCount(); } }

        private int LayerCount()
        {
            if (plan != null) return Math.Max(1, Math.Min(4, plan.LayerCount));
            return Math.Max(1, Math.Min(4, settings.LastLayerCount));
        }

        private bool IsLayerStep(int n)
        {
            return n >= 3 && n <= 2 + LayerCount();
        }

        // =====================================================================
        // Navigation
        // =====================================================================

        private void GoBackClick()
        {
            try { GoToStep(step - 1); }
            catch (Exception ex) { ShowError(ex); }
        }

        private void GoNextClick()
        {
            try { GoToStep(step + 1); }
            catch (Exception ex) { ShowError(ex); }
        }

        /// <summary>Tests set this to true: no dialog is ever shown (errors go to LastError, questions answer Yes).</summary>
        public static bool Unattended;

        /// <summary>The last error message swallowed while Unattended.</summary>
        public string LastError;

        private DialogResult Msg(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            if (Unattended)
            {
                if (icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Error) LastError = text;
                Console.WriteLine("  [ui message] " + text.Replace("\r\n", " "));
                return buttons == MessageBoxButtons.YesNo ? DialogResult.Yes : DialogResult.OK;
            }
            return MessageBox.Show(this, text, caption, buttons, icon);
        }

        private void ShowError(Exception ex)
        {
            UseWaitCursor = false;
            Msg(ex.Message, "LaserLayer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            UpdateChrome();
        }

        private int CurrentThreshold()
        {
            return chkAuto.Checked ? otsu : trackTh.Value;
        }

        private void SetStatus(string text)
        {
            status.Text = text;
        }

        private void ShowStep(int n)
        {
            bool busy = n >= 2;
            if (busy)
            {
                UseWaitCursor = true;
                SetStatus(n == PreviewStep || n == ExportStep ? "Building layers…" : "Preparing…");
                status.Refresh();
            }
            try
            {
                if (n == 2)
                {
                    PrepareStep2();
                }
                else if (IsLayerStep(n))
                {
                    EnsureProcessed();
                    BindLayerPage(n - 2);
                }
                else if (n == PreviewStep)
                {
                    EnsureProcessed();
                    EnsureResult();
                    FillPreview();
                }
                else if (n == ExportStep)
                {
                    EnsureProcessed();
                    EnsureResult();
                    FillExport();
                }
            }
            finally
            {
                UseWaitCursor = false;
            }
            if (step == 2 && n != 2) settings.LastWidthMm = widthMm;
            step = n;
            ShowPanel(n);
            UpdateChrome();
        }

        private void ShowPanel(int n)
        {
            Panel target;
            if (n == 1) target = panelImport;
            else if (n == 2) target = panelSize;
            else if (IsLayerStep(n)) target = panelLayer;
            else if (n == PreviewStep) target = panelPreview;
            else target = panelExport;
            Panel[] all = { panelImport, panelSize, panelLayer, panelPreview, panelExport };
            foreach (Panel p in all) if (p != target) p.Visible = false;
            target.Visible = true;
        }

        private bool StepValid()
        {
            if (step == 1) return sourceGray != null;
            if (step == 2)
            {
                if (!boundsValid || bounds.IsEmpty || widthMm <= 0) return false;
                double h;
                Size s = Pipeline.PredictCanvasPx(bounds, widthMm, settings.PxPerMm, out h);
                return s.Width <= Pipeline.MaxCanvasPx && s.Height <= Pipeline.MaxCanvasPx;
            }
            if (step == 3) return levels != null && PiecesOnCurrentLayer() > 0;   // the background needs a piece
            return true;
        }

        /// <summary>Rebuild the header strip: 1 Import › 2 Size › 3 Background › 4 Layer 1 › … › Preview › Export.</summary>
        private void RebuildHeader()
        {
            if (header == null) return;
            header.SuspendLayout();
            while (header.Controls.Count > 0)
            {
                Control c = header.Controls[0];
                header.Controls.RemoveAt(0);
                c.Dispose();
            }
            stepLabels.Clear();
            List<string> names = new List<string>();
            names.Add("Import");
            names.Add("Size");
            for (int k = 1; k <= LayerCount(); k++) names.Add(LayerNaming.Name(k));
            names.Add("Preview");
            names.Add("Export");
            for (int i = 0; i < names.Count; i++)
            {
                if (i > 0)
                {
                    Label sep = NewLabel("›");
                    sep.ForeColor = SystemColors.GrayText;
                    EnableDropOne(sep);
                    header.Controls.Add(sep);
                }
                Label l = NewLabel((i + 1) + " " + names[i]);
                l.Margin = new Padding(UiUtil.S(8), UiUtil.S(6), UiUtil.S(8), UiUtil.S(3));
                EnableDropOne(l);
                stepLabels.Add(l);
                header.Controls.Add(l);
            }
            header.ResumeLayout();
            UpdateShortcutStrip();
        }

        private void UpdateChrome()
        {
            if (boldFont == null) boldFont = new Font(Font, FontStyle.Bold);
            for (int i = 0; i < stepLabels.Count; i++)
            {
                Label l = stepLabels[i];
                if (i + 1 == step) { l.Font = boldFont; l.ForeColor = SystemColors.ControlText; }
                else if (i + 1 < step) { l.Font = Font; l.ForeColor = SystemColors.ControlText; }
                else { l.Font = Font; l.ForeColor = SystemColors.GrayText; }
            }
            btnBack.Visible = step > 1;
            btnNext.Visible = step < StepCount;
            bool valid;
            try { valid = StepValid(); }
            catch (NotImplementedException) { valid = true; }
            btnNext.Enabled = valid;
            UpdateTitle();
            UpdateSaveItems();
            if (step == 1 && sheetTray.Count > 0)
            {
                List<string> names = new List<string>();
                foreach (TrayDesign td in sheetTray) names.Add(td.Name);
                SetStatus(sheetTray.Count + (sheetTray.Count == 1 ? " design" : " designs") + " waiting on the sheet (" +
                    string.Join(", ", names.ToArray()) + "). Finish this design to add it.");
            }
            else if (step == 1)
                SetStatus(sourceGray == null ? "Open an image to begin." : ((ToneMode || ColorMode) ? "Check the shapes preview, then press Next." : "Check the black-and-white preview, then press Next."));
            else if (step == 2)
                SetStatus("Choose the final width of the design and the number of layers.");
            else if (IsLayerStep(step))
            {
                int n = PiecesOnCurrentLayer();
                if (levels != null && n == 0)
                    SetStatus(step == 3 ? "The background needs at least one piece." : "This layer has no pieces.");
                else
                    SetStatus("Click selects, Shift+click adds, drag lassos. Wheel = zoom, right-drag = pan, double-click = fit.");
            }
            else if (step == PreviewStep)
                SetStatus("Check every layer and the stacked result.");
            else
                SetStatus(exportedFolder != null ? lastExportStatus : "Ready to export.");
            if (miUndo != null) miUndo.Enabled = IsLayerStep(step) && undo.Count > 0;
            UpdateShortcutStrip();
        }

        private void UpdateTitle()
        {
            string name = projectPath != null ? Path.GetFileName(projectPath)
                : (sourcePath != null ? Path.GetFileName(sourcePath) : null);
            string t = name == null ? "LaserLayer" : "LaserLayer - " + name;
            if (dirty && name != null) t += " *";
            if (Text != t) Text = t;
        }

        private void UpdateSaveItems()
        {
            bool on = sourceGray != null;
            if (miSave != null) miSave.Enabled = on;
            if (miSaveAs != null) miSaveAs.Enabled = on;
        }

        /// <summary>The project has an unsaved change.</summary>
        private void MarkDirty()
        {
            if (loadingProject || sourceGray == null) return;
            dirty = true;
            UpdateTitle();
        }

        private string lastExportStatus = "";
        private Font boldFont;

        // =====================================================================
        // Shortcuts and legend colours
        // =====================================================================

        private const string LayerKeysText =
            "Ctrl+A select all · Esc clear · Ctrl+L cut · Ctrl+H hole · Ctrl+M merge · Ctrl+J join · Ctrl+E engrave · Ctrl+Z undo";
        private const string GlobalKeysText = "Ctrl+O open · Ctrl+Shift+O open project · Ctrl+S save · Ctrl+Shift+S save as · Ctrl+P preferences · F1 tutorial · Alt+N next · Alt+B back";

        private List<ToolStripMenuItem> shortcutItems = new List<ToolStripMenuItem>();
        private List<Func<bool>> shortcutAvail = new List<Func<bool>>();

        private void AddShortcutItem(ToolStripMenuItem parent, string text, string keys, EventHandler click, Func<bool> avail)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            it.ShortcutKeyDisplayString = keys;
            it.Click += click;
            parent.DropDownItems.Add(it);
            shortcutItems.Add(it);
            shortcutAvail.Add(avail);
        }

        private bool OnLayerPage() { return IsLayerStep(step) && levels != null && processed != null; }

        private ToolStripMenuItem BuildShortcutsMenu()
        {
            ToolStripMenuItem m = new ToolStripMenuItem("&Keyboard shortcuts");
            AddShortcutItem(m, "Open image", "Ctrl+O", delegate { BrowseForImage(); }, delegate { return true; });
            AddShortcutItem(m, "Open project", "Ctrl+Shift+O", delegate { BrowseForProject(); }, delegate { return true; });
            AddShortcutItem(m, "Save project", "Ctrl+S", delegate { SaveProject(); }, delegate { return sourceGray != null; });
            AddShortcutItem(m, "Save project as", "Ctrl+Shift+S", delegate { SaveProjectAs(); }, delegate { return sourceGray != null; });
            AddShortcutItem(m, "Preferences", "Ctrl+P", delegate { ShowPreferences(); }, delegate { return true; });
            AddShortcutItem(m, "Tutorial", "F1", delegate { ShowTutorial(); }, delegate { return true; });
            AddShortcutItem(m, "Next step", "Alt+N", delegate { if (btnNext.Visible && btnNext.Enabled) GoNextClick(); },
                delegate { return btnNext.Visible && btnNext.Enabled; });
            AddShortcutItem(m, "Back one step", "Alt+B", delegate { if (btnBack.Visible && btnBack.Enabled) GoBackClick(); },
                delegate { return btnBack.Visible && btnBack.Enabled; });
            m.DropDownItems.Add(new ToolStripSeparator());
            AddShortcutItem(m, "Undo", "Ctrl+Z", delegate { DoUndo(); }, delegate { return IsLayerStep(step) && undo.Count > 0; });
            AddShortcutItem(m, "Select all on this layer", "Ctrl+A", delegate { if (OnLayerPage()) DoSelectAll(); }, OnLayerPage);
            AddShortcutItem(m, "Clear selection", "Esc", delegate { if (OnLayerPage()) DoClearSelection(); }, OnLayerPage);
            AddShortcutItem(m, "Cut on this layer", "Ctrl+L", delegate { PressToggle(chkOnLayer); }, delegate { return ToggleAvail(chkOnLayer); });
            AddShortcutItem(m, "Through-hole", "Ctrl+H", delegate { PressToggle(chkHole); }, delegate { return ToggleAvail(chkHole); });
            AddShortcutItem(m, "Merge into surrounding", "Ctrl+M", delegate { PressToggle(chkMerge); }, delegate { return ToggleAvail(chkMerge); });
            AddShortcutItem(m, "Join together", "Ctrl+J", delegate { PressToggle(chkJoin); }, delegate { return ToggleAvail(chkJoin); });
            AddShortcutItem(m, "Engrave", "Ctrl+E", delegate { PressToggle(chkEngrave); }, delegate { return ToggleAvail(chkEngrave); });
            m.DropDownOpening += delegate
            {
                for (int i = 0; i < shortcutItems.Count; i++)
                {
                    bool ok;
                    try { ok = shortcutAvail[i](); } catch (Exception) { ok = false; }
                    shortcutItems[i].Enabled = ok;
                }
            };
            return m;
        }

        private bool ToggleAvail(CheckBox c)
        {
            return OnLayerPage() && c.Enabled && c.Visible;
        }

        private void PressToggle(CheckBox c)
        {
            if (ToggleAvail(c)) c.Checked = !c.Checked;
        }

        private bool FocusInTextInput()
        {
            Control c = ActiveControl;
            while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
            return c is TextBoxBase || c is NumericUpDown || c is ComboBox;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (OnLayerPage() && panelLayer.Visible && !FocusInTextInput())
            {
                switch (keyData)
                {
                    case Keys.Control | Keys.A: DoSelectAll(); return true;
                    case Keys.Escape: DoClearSelection(); return true;
                    case Keys.Control | Keys.L: PressToggle(chkOnLayer); return true;
                    case Keys.Control | Keys.H: PressToggle(chkHole); return true;
                    case Keys.Control | Keys.M: PressToggle(chkMerge); return true;
                    case Keys.Control | Keys.J: PressToggle(chkJoin); return true;
                    case Keys.Control | Keys.E: PressToggle(chkEngrave); return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>Show the shortcuts of the current page at the right of the header; hide the strip when it
        /// would overlap the step labels or be clipped (more than 2 lines).</summary>
        private void UpdateShortcutStrip()
        {
            if (lblShortcuts == null || headerBar == null || header == null || smallFont == null) return;
            string text = IsLayerStep(step) ? LayerKeysText : GlobalKeysText;
            if (lblShortcuts.Text != text) lblShortcuts.Text = text;
            int avail = headerBar.ClientSize.Width - header.PreferredSize.Width - UiUtil.S(24);
            bool fits = avail >= UiUtil.S(120);
            if (fits)
            {
                Size m = TextRenderer.MeasureText(text, smallFont, new Size(avail, 0),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                int lineH = TextRenderer.MeasureText("Ag", smallFont, new Size(10000, 0), TextFormatFlags.NoPadding).Height;
                fits = m.Height <= lineH * 2 + 2 && m.Height + UiUtil.S(2) <= lblShortcuts.Height;
            }
            if (lblShortcuts.Visible != fits) lblShortcuts.Visible = fits;
        }

        /// <summary>Legend swatches and the cut-line (ant) colour follow settings.Legend.</summary>
        private void ApplyLegendColors()
        {
            LegendColors lg = settings.Legend;
            if (lg == null) { lg = new LegendColors(); settings.Legend = lg; }
            Color[] cols = { lg.CutLine, lg.Engraved, lg.ThroughHole, lg.Merged, lg.Selected };
            for (int i = 0; i < legendSwatches.Count && i < cols.Length; i++) legendSwatches[i].SwatchColor = cols[i];
            if (cvLayers != null) cvLayers.AntColor = lg.CutLine;
            if (cvPreview != null) cvPreview.AntColor = lg.CutLine;
            if (cvSheet != null) cvSheet.AntColor = lg.CutLine;
        }

        // =====================================================================
        // Opening files
        // =====================================================================

        /// <summary>Shows the open dialog. True if an image was opened.</summary>
        private bool BrowseForImage()
        {
            return BrowseForImage(true);
        }

        private bool BrowseForImage(bool confirm)
        {
            if (Unattended) return false;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Open image";
                d.Filter = "Images (*.jpg;*.jpeg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif|All files (*.*)|*.*";
                if (!string.IsNullOrEmpty(settings.LastOpenFolder) && Directory.Exists(settings.LastOpenFolder))
                    d.InitialDirectory = settings.LastOpenFolder;
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    if (confirm && !ConfirmDiscardChanges()) return false;
                    return OpenImage(d.FileName);
                }
            }
            return false;
        }

        /// <summary>Shows the open-project dialog. True if a project was opened.</summary>
        private bool BrowseForProject()
        {
            if (Unattended) return false;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Open project";
                d.Filter = ProjectFile.Filter + "|All files (*.*)|*.*";
                if (!string.IsNullOrEmpty(settings.LastOpenFolder) && Directory.Exists(settings.LastOpenFolder))
                    d.InitialDirectory = settings.LastOpenFolder;
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    if (!ConfirmDiscardChanges()) return false;
                    return OpenProject(d.FileName);
                }
            }
            return false;
        }

        /// <summary>Before the project is replaced or closed: offer to save unsaved changes. False = stop
        /// (Cancel, or the save was cancelled or failed). Never asks while Unattended (counts as No).</summary>
        private bool ConfirmDiscardChanges()
        {
            if (!dirty || Unattended || sourceGray == null) return true;
            string name = projectPath != null ? Path.GetFileName(projectPath)
                : (sourcePath != null ? Path.GetFileName(sourcePath) : "this project");
            DialogResult r = MessageBox.Show(this, "Save changes to " + name + "?", "LaserLayer",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.No) return true;
            return SaveProject();
        }

        private static bool IsProjectFile(string f)
        {
            return string.Equals(Path.GetExtension(f) ?? "", ProjectFile.Extension, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsImageFile(string f)
        {
            string e = (Path.GetExtension(f) ?? "").ToLowerInvariant();
            return e == ".jpg" || e == ".jpeg" || e == ".png" || e == ".bmp" || e == ".gif";
        }

        private static string DroppedFile(DragEventArgs e)
        {
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return null;
            foreach (string f in files) if (IsImageFile(f) || IsProjectFile(f)) return f;
            return null;
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = DroppedFile(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            string f = DroppedFile(e);
            if (f != null)
            {
                try
                {
                    if (!ConfirmDiscardChanges()) return;
                    if (IsProjectFile(f)) OpenProject(f);
                    else OpenImage(f);
                }
                catch (Exception ex) { ShowError(ex); }
            }
        }

        private void ShowTutorial()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TUTORIAL.txt");
            try
            {
                if (File.Exists(path)) { Process.Start(path); return; }
            }
            catch (Exception) { }
            Msg(
                "1. Open or drop a black-and-white image.\r\n" +
                "2. Enter the final width.\r\n" +
                "3. Choose the number of layers and fix pieces by clicking or lassoing them.\r\n" +
                "4. Check the preview.\r\n" +
                "5. Export, then import every PNG into LaserGRBL at exactly the size shown " +
                "(cutouts: Vectorize, engraves: Line To Line).",
                "LaserLayer tutorial", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // =====================================================================
        // Step 1
        // =====================================================================

        private void DisposeBitmaps()
        {
            previewTimer.Stop();
            if (darkTimer != null) darkTimer.Stop();
            DisposeBmp(ref origBmp); DisposeBmp(ref bwBmp); DisposeBmp(ref sizeBmp);
            if (cvLayers != null) { cvLayers.AntPaths = null; cvLayers.Image = null; }
            DisposeBmp(ref overlayBmp);
            ClearPreviewCache();
            if (cvSheet != null) { cvSheet.AntPaths = null; cvSheet.Image = null; }
            ClearSheetView();
            DisposeStaleSheetBmps();
        }

        private static void DisposeBmp(ref Bitmap b)
        {
            if (b != null) { b.Dispose(); b = null; }
        }

        private static GrayImage Reduced(GrayImage g)
        {
            int max = Math.Max(g.Width, g.Height);
            if (max <= 1400) return g;
            double s = 1400.0 / max;
            return ImageOps.Resize(g, Math.Max(1, (int)Math.Round(g.Width * s)), Math.Max(1, (int)Math.Round(g.Height * s)));
        }

        /// <summary>New image or invert change: rebuild work images and views.</summary>
        private void Rebuild1()
        {
            workGray = chkInvert.Checked ? ImageOps.Invert(sourceGray) : sourceGray;
            dispSrc = Reduced(sourceGray);
            dispWork = chkInvert.Checked ? ImageOps.Invert(dispSrc) : dispSrc;
            otsu = ImageOps.OtsuThreshold(workGray);
            boundsValid = false;
            step2PreviewKey = null;
            suppress = true;
            trackTh.Value = Math.Max(1, Math.Min(254, otsu));
            lblThValue.Text = CurrentThreshold().ToString();
            suppress = false;
            dispColor = sourceColor == null ? null : ReducedColor(sourceColor);
            RefreshOriginal();
            UpdateBw();
            lblInfo.Text = Path.GetFileName(sourcePath) + "    " + sourceGray.Width + " x " + sourceGray.Height + " px";
            emptyLabel.Visible = false;
            imageTable.Visible = true;
        }

        private static ColorImage ReducedColor(ColorImage c)
        {
            int max = Math.Max(c.Width, c.Height);
            if (max <= 1400) return c;
            double sc = 1400.0 / max;
            return ColorSegmenter.Resize(c, Math.Max(1, (int)Math.Round(c.Width * sc)), Math.Max(1, (int)Math.Round(c.Height * sc)));
        }

        /// <summary>The left preview: the image in colour in colour mode, otherwise grey.</summary>
        private void RefreshOriginal()
        {
            if (dispSrc == null) return;
            Bitmap ob = origBmp;
            origBmp = (ColorMode && dispColor != null) ? ColorSegmenter.ToBitmap(dispColor) : ImageOps.ToBitmap(dispSrc);
            cvOriginal.Image = origBmp;
            if (ob != null) ob.Dispose();
        }

        private bool ColorMode { get { return rbModeColors != null && rbModeColors.Checked && sourceColor != null; } }

        private bool ToneMode { get { return rbModeTones != null && rbModeTones.Checked; } }

        private ToneOptions CurrentTones()
        {
            ToneOptions o = new ToneOptions();
            o.ToneDifference = (int)nudToneDiff.Value;
            o.TextureMm = textureMm;
            o.MinWidthMm = toneMinWidthMm;
            return o;
        }

        private void ConfigureTextureBox()
        {
            bool old = suppress;
            suppress = true;
            bool inch = settings.Units == Units.Inches;
            nudTexture.Minimum = 0m;
            nudTexture.Maximum = inch ? 0.080m : 2.00m;
            nudTexture.DecimalPlaces = inch ? 3 : 2;
            nudTexture.Increment = inch ? 0.005m : 0.05m;
            double disp = UnitConv.ToDisplay(textureMm, settings.Units);
            nudTexture.Value = (decimal)Math.Max((double)nudTexture.Minimum, Math.Min((double)nudTexture.Maximum, disp));
            lblTexUnit.Text = UnitConv.Suffix(settings.Units);
            suppress = old;
        }

        /// <summary>Show the controls and the preview title that belong to the chosen shape mode.</summary>
        private void ApplyModeUi()
        {
            bool cols = ColorMode;
            bool tones = ToneMode;
            chkAuto.Visible = !tones && !cols;
            lblThTitle.Visible = !tones && !cols;
            trackTh.Visible = !tones && !cols;
            lblThValue.Visible = !tones && !cols;
            chkInvert.Visible = !cols;
            pnlColors.Visible = cols;
            imageTable.ColumnStyles[0].Width = cols ? UiUtil.S(ColorPanelWidth) : 0;
            lblToneDiff.Visible = tones;
            nudToneDiff.Visible = tones;
            lblTexture.Visible = tones;
            nudTexture.Visible = tones;
            lblTexUnit.Visible = tones;
            flowToneNotes.Visible = tones;
            lblImgTitle2.Text = (tones || cols) ? "Shapes (what will be cut)" : "Black & white (what will be cut)";
            bool have = sourceGray != null;
            lblSugColors.Visible = have && suggestedMode == ShapeMode.Colors;
            lblSugBw.Visible = have && suggestedMode == ShapeMode.BlackWhite;
            lblSugTones.Visible = have && suggestedMode == ShapeMode.Tones;
        }

        private void OnShapeModeChanged()
        {
            if (suppress) return;
            MarkDirty();
            previewTimer.Stop();
            boundsValid = false;
            step2PreviewKey = null;
            ApplyModeUi();
            RefreshOriginal();
            UpdateBw();
            UpdateChrome();
        }

        // ---- colour table ----

        private static int GrayToPct(byte gray) { return (int)Math.Round((255 - gray) / 2.55, MidpointRounding.AwayFromZero); }
        private static byte PctToGray(int pct) { return (byte)Math.Max(0, Math.Min(255, 255 - (int)Math.Round(pct * 2.55, MidpointRounding.AwayFromZero))); }

        private static string HexOf(Color c) { return String.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        private static Bitmap Swatch(Color c, int size)
        {
            Bitmap b = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.White);
                using (SolidBrush br = new SolidBrush(c)) g.FillRectangle(br, 1, 1, size - 3, size - 3);
                g.DrawRectangle(Pens.Gray, 0, 0, size - 2, size - 2);
            }
            return b;
        }

        private void SetRowText(int i)
        {
            ColorEntry e = colorOptions.Palette[i];
            ListViewItem it = lvColors.Items[i];
            it.SubItems[1].Text = HexOf(e.Color);
            it.SubItems[2].Text = (e.Share * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%";
            it.SubItems[3].Text = i == 0 ? "—" : GrayToPct(e.Gray) + "%";
        }

        /// <summary>Rebuild the table rows from colorOptions.Palette.</summary>
        private void FillColorTable()
        {
            bool old = suppress;
            suppress = true;
            lvColors.BeginUpdate();
            lvColors.Items.Clear();
            ImageList oldImages = colorImages;
            ImageList newImages = new ImageList();
            newImages.ColorDepth = ColorDepth.Depth24Bit;
            newImages.ImageSize = new Size(UiUtil.S(16), UiUtil.S(16));
            List<Bitmap> swatches = new List<Bitmap>();
            foreach (ColorEntry pe in colorOptions.Palette)
            {
                Bitmap sw = Swatch(pe.Color, UiUtil.S(16));
                swatches.Add(sw);
                newImages.Images.Add(sw);
            }
            IntPtr forceHandle = newImages.Handle;   // the list copies the bitmaps only when its handle is created
            foreach (Bitmap sw in swatches) sw.Dispose();
            colorImages = newImages;
            lvColors.SmallImageList = colorImages;
            if (oldImages != null) oldImages.Dispose();
            for (int i = 0; i < colorOptions.Palette.Count; i++)
            {
                ColorEntry e = colorOptions.Palette[i];
                ListViewItem it = new ListViewItem(i == 0 ? "Background" : "Colour " + i, i);
                it.SubItems.Add("");
                it.SubItems.Add("");
                it.SubItems.Add("");
                lvColors.Items.Add(it);
                SetRowText(i);
            }
            lvColors.EndUpdate();
            suppress = old;
            OnColorSelectionChanged();
        }

        private void OnColorSelectionChanged()
        {
            int first = -1;
            foreach (int i in lvColors.SelectedIndices) if (i > 0) { first = i; break; }
            bool on = first > 0;
            bool old = suppress;
            suppress = true;
            nudColorGray.Enabled = on;
            foreach (Button b in btnQuickGray) b.Enabled = on;
            if (on) nudColorGray.Value = GrayToPct(colorOptions.Palette[first].Gray);
            suppress = old;
        }

        private void OnColorGrayBox()
        {
            if (suppress) return;
            ApplyGrayPct((int)nudColorGray.Value);
        }

        /// <summary>Set the grey of the selected colour rows (never the background).</summary>
        private void ApplyGrayPct(int pct)
        {
            byte g = PctToGray(pct);
            bool changed = false;
            foreach (int i in lvColors.SelectedIndices)
            {
                if (i <= 0 || i >= colorOptions.Palette.Count) continue;
                colorOptions.Palette[i].Gray = g;
                SetRowText(i);
                changed = true;
            }
            if (!changed) return;
            bool old = suppress;
            suppress = true;
            nudColorGray.Value = Math.Max(0, Math.Min(100, pct));
            suppress = old;
            OnColorsChanged();
        }

        /// <summary>Test hook: set the grey of one palette colour (0 = black .. 255 = white).</summary>
        public void SetColorGray(int paletteIndex, byte gray)
        {
            if (paletteIndex <= 0 || paletteIndex >= colorOptions.Palette.Count) return;
            colorOptions.Palette[paletteIndex].Gray = gray;
            if (paletteIndex < lvColors.Items.Count) SetRowText(paletteIndex);
            OnColorsChanged();
        }

        /// <summary>Test hook: the colours of the palette (background first).</summary>
        public List<Color> PaletteColors
        {
            get
            {
                List<Color> l = new List<Color>();
                foreach (ColorEntry e in colorOptions.Palette) l.Add(e.Color);
                return l;
            }
        }

        /// <summary>Test hook: the greys of the palette (background first).</summary>
        public List<byte> PaletteGrays
        {
            get
            {
                List<byte> l = new List<byte>();
                foreach (ColorEntry e in colorOptions.Palette) l.Add(e.Gray);
                return l;
            }
        }

        private void OnColorsChanged()
        {
            if (suppress) return;
            MarkDirty();
            boundsValid = false;
            step2PreviewKey = null;
            if (sourceColor == null) return;
            previewTimer.Stop();
            previewTimer.Start();
        }

        private void OnColorDiffChanged()
        {
            if (suppress) return;
            RefindPalette();
        }

        /// <summary>Find the colours again at the chosen difference, keeping the greys of colours still there.</summary>
        private void RefindPalette()
        {
            if (sourceColor == null) return;
            int diff = (int)nudColorDiff.Value;
            List<ColorEntry> pal = null;
            UseWaitCursor = true;
            try { pal = ColorSegmenter.FindPalette(sourceColor, diff); }
            finally { UseWaitCursor = false; }
            foreach (ColorEntry ne in pal)
            {
                ColorEntry best = null;
                double bd = double.MaxValue;
                foreach (ColorEntry oe in colorOptions.Palette)
                {
                    double dr = ne.Color.R - oe.Color.R, dg = ne.Color.G - oe.Color.G, db = ne.Color.B - oe.Color.B;
                    double d = Math.Sqrt(dr * dr + dg * dg + db * db);
                    if (d < bd) { bd = d; best = oe; }
                }
                if (best != null && bd <= diff) ne.Gray = best.Gray;
            }
            colorOptions.ColorDifference = diff;
            colorOptions.Palette = pal;
            FillColorTable();
            OnColorsChanged();
        }

        private void UpdateColorPreview()
        {
            Bitmap bmp = null;
            if (colorOptions.Palette.Count > 0)
            {
                double ppm = dispColor.Width / Math.Max(1.0, settings.LastWidthMm);
                UseWaitCursor = true;
                try { bmp = ColorSegmenter.RenderPreview(dispColor, colorOptions, ppm); }
                finally { UseWaitCursor = false; }
            }
            Bitmap old = bwBmp;
            bwBmp = bmp;
            cvBw.Image = bwBmp;
            if (old != null) old.Dispose();
            lblHint.Text = colorOptions.Palette.Count < 2 ? "No colours other than the background were found. Try a smaller colour difference." : "";
        }

        private void OnToneOptionChanged()
        {
            if (suppress) return;
            textureMm = UnitConv.FromDisplay((double)nudTexture.Value, settings.Units);
            MarkDirty();
            boundsValid = false;
            step2PreviewKey = null;
            if (sourceGray == null) return;
            previewTimer.Stop();
            previewTimer.Start();
        }

        private void UpdateTonePreview()
        {
            ToneOptions o = CurrentTones();
            double ppm = dispWork.Width / Math.Max(1.0, settings.LastWidthMm);
            Bitmap bmp = null;
            UseWaitCursor = true;
            try { bmp = ToneSegmenter.RenderPreview(dispWork, o, ppm); }
            finally { UseWaitCursor = false; }
            Bitmap old = bwBmp;
            bwBmp = bmp;
            cvBw.Image = bwBmp;
            if (old != null) old.Dispose();
            lblHint.Text = "";
        }

        private void UpdateBw()
        {
            if (dispWork == null) return;
            if (ColorMode && dispColor != null) { UpdateColorPreview(); return; }
            if (ToneMode) { UpdateTonePreview(); return; }
            int th = CurrentThreshold();
            Mask m = ImageOps.Threshold(dispWork, th);
            Bitmap old = bwBmp;
            bwBmp = ImageOps.MaskToBitmap(m);
            cvBw.Image = bwBmp;
            if (old != null) old.Dispose();
            // border ink fraction
            int w = m.Width, h = m.Height, ink = 0, tot = 0;
            for (int x = 0; x < w; x++)
            {
                if (m.Bits[x]) ink++;
                if (m.Bits[(h - 1) * w + x]) ink++;
                tot += 2;
            }
            for (int y = 1; y < h - 1; y++)
            {
                if (m.Bits[y * w]) ink++;
                if (m.Bits[y * w + w - 1]) ink++;
                tot += 2;
            }
            lblHint.Text = (tot > 0 && ink * 100 > tot * 60)
                ? "This looks like a white-on-black design – tick Invert." : "";
        }

        private void OnThresholdModeChanged()
        {
            if (suppress) return;
            MarkDirty();
            trackTh.Enabled = !chkAuto.Checked;
            suppress = true;
            if (chkAuto.Checked) trackTh.Value = Math.Max(1, Math.Min(254, otsu));
            suppress = false;
            lblThValue.Text = CurrentThreshold().ToString();
            boundsValid = false;
            step2PreviewKey = null;
            UpdateBw();
            UpdateChrome();
        }

        private void OnThresholdSlider()
        {
            if (suppress) return;
            MarkDirty();
            lblThValue.Text = trackTh.Value.ToString();
            boundsValid = false;
            step2PreviewKey = null;
            UpdateBw();
        }

        private void OnInvertChanged()
        {
            if (suppress || sourceGray == null) return;
            MarkDirty();
            Rebuild1();
        }

        // =====================================================================
        // Step 2
        // =====================================================================

        private void EnsureBounds()
        {
            if (boundsValid) return;
            if (ColorMode) bounds = Pipeline.DesignBoundsColors(sourceColor, colorOptions);
            else bounds = ToneMode ? Pipeline.DesignBoundsTones(workGray, CurrentTones()) : Pipeline.DesignBounds(workGray, CurrentThreshold());
            boundsValid = true;
        }

        private void PrepareStep2()
        {
            EnsureBounds();
            if (bounds.IsEmpty || bounds.Width <= 0)
                throw new InvalidOperationException(ColorMode
                    ? "No shapes were found in this image: everything is the background colour. Try a smaller colour difference."
                    : ToneMode
                    ? "No shapes were found in this image: everything is the background tone. Try a smaller tone difference."
                    : "No dark design was found in this image. Check the threshold or the Invert box.");
            string key = sourcePath + "|" + chkInvert.Checked + "|" + ModeKey();
            if (key != step2PreviewKey)
            {
                Bitmap old = sizeBmp;
                if (ColorMode)
                {
                    ColorImage ccrop = ReducedColor(ColorSegmenter.Crop(sourceColor, bounds));
                    sizeBmp = ColorSegmenter.RenderPreview(ccrop, colorOptions, ccrop.Width / Math.Max(1.0, widthMm));
                }
                else if (ToneMode)
                {
                    GrayImage crop = Reduced(ImageOps.Crop(workGray, bounds));
                    sizeBmp = ToneSegmenter.RenderPreview(crop, CurrentTones(), crop.Width / Math.Max(1.0, widthMm));
                }
                else
                {
                    GrayImage crop = Reduced(ImageOps.Crop(workGray, bounds));
                    sizeBmp = ImageOps.MaskToBitmap(ImageOps.Threshold(crop, CurrentThreshold()));
                }
                cvSize.Image = sizeBmp;
                if (old != null) old.Dispose();
                step2PreviewKey = key;
            }
            ConfigureWidthBox();
            SyncLayerRadios();
            UpdateSizeInfo();
        }

        /// <summary>The part of a cache key that depends on how shapes are found.</summary>
        private string ModeKey()
        {
            if (ColorMode)
            {
                StringBuilder sb = new StringBuilder("colors" + colorOptions.ColorDifference.ToString(CultureInfo.InvariantCulture));
                foreach (ColorEntry ce in colorOptions.Palette)
                    sb.Append('/').Append(HexOf(ce.Color)).Append(':').Append(ce.Gray.ToString(CultureInfo.InvariantCulture));
                return sb.ToString();
            }
            if (!ToneMode) return CurrentThreshold().ToString(CultureInfo.InvariantCulture);
            return "tones" + nudToneDiff.Value.ToString(CultureInfo.InvariantCulture) + "/" +
                textureMm.ToString("R", CultureInfo.InvariantCulture) + "/" +
                toneMinWidthMm.ToString("R", CultureInfo.InvariantCulture);
        }

        private void ConfigureWidthBox()
        {
            suppress = true;
            bool inch = settings.Units == Units.Inches;
            decimal min = inch ? 0.2m : 5m, max = inch ? 78m : 2000m;
            nudWidth.Minimum = min;
            nudWidth.Maximum = max;
            nudWidth.DecimalPlaces = inch ? 3 : 1;
            nudWidth.Increment = inch ? 0.1m : 1m;
            double disp = UnitConv.ToDisplay(widthMm, settings.Units);
            double clamped = Math.Max((double)min, Math.Min((double)max, disp));
            if (clamped != disp) widthMm = UnitConv.FromDisplay(clamped, settings.Units);
            nudWidth.Value = (decimal)clamped;
            lblWidthUnit.Text = UnitConv.Suffix(settings.Units);
            suppress = false;
        }

        private void OnWidthChanged()
        {
            if (suppress) return;
            MarkDirty();
            widthMm = UnitConv.FromDisplay((double)nudWidth.Value, settings.Units);
            UpdateSizeInfo();
            UpdateChrome();
        }

        private string SizeText(double wMm, double hMm)
        {
            string s = UnitConv.Format(wMm, settings.Units) + " x " + UnitConv.Format(hMm, settings.Units);
            if (settings.Units == Units.Inches)
                s += "  (= " + UnitConv.Format(wMm, Units.Millimeters) + " x " + UnitConv.Format(hMm, Units.Millimeters) + ")";
            return s;
        }

        private void UpdateSizeInfo()
        {
            if (!boundsValid || bounds.IsEmpty) return;
            double hmm;
            Size s = Pipeline.PredictCanvasPx(bounds, widthMm, settings.PxPerMm, out hmm);
            lblHeight.Text = "Height (locked to the aspect ratio): " + UnitConv.Format(hmm, settings.Units);
            lblCanvas.Text = "Canvas incl. 2 mm margin: " + SizeText(s.Width / settings.PxPerMm, s.Height / settings.PxPerMm);
            lblRes.Text = "Resolution: " + UnitConv.FormatResolution(settings.PxPerMm, settings.Units);
            lblPx.Text = "Output size: " + s.Width + " x " + s.Height + " px";
            if (s.Width > Pipeline.MaxCanvasPx || s.Height > Pipeline.MaxCanvasPx)
                lblWarn.Text = "Too large: the canvas may not exceed " + Pipeline.MaxCanvasPx + " px on a side. Reduce the width or the resolution.";
            else if (s.Width > 6000 || s.Height > 6000)
                lblWarn.Text = "Large canvas - export will be slow.";
            else lblWarn.Text = "";
        }

        // =====================================================================
        // Processing
        // =====================================================================

        /// <summary>
        /// Run slow work on a background thread so the window keeps repainting. A small "working" window appears
        /// only if the work takes longer than a quarter of a second. Exceptions are re-thrown on the UI thread.
        /// The work must not touch any control.
        /// </summary>
        private void RunBusy(string message, ThreadStart work)
        {
            Exception error = null;
            Thread th = new Thread(delegate()
            {
                try { work(); }
                catch (Exception ex) { error = ex; }
            }, 64 * 1024 * 1024);
            th.IsBackground = true;
            th.Start();
            if (Unattended) th.Join();
            else if (!th.Join(250))
            {
                using (BusyForm busy = new BusyForm(message, delegate { return !th.IsAlive; }))
                    busy.ShowDialog(this);
                th.Join();
            }
            if (error != null) throw error;
        }

        private void EnsureProcessed()
        {
            string key = sourcePath + "|" + chkInvert.Checked + "|" + ModeKey() + "|" +
                widthMm.ToString("R", CultureInfo.InvariantCulture) + "|" +
                settings.PxPerMm.ToString("R", CultureInfo.InvariantCulture);
            if (processed != null && key == processedKey) return;
            SetStatus("Preparing…");
            status.Refresh();
            ProcessedSource p = null;
            GrayImage wg = workGray;
            int th = CurrentThreshold();
            bool tones = ToneMode, cols = ColorMode;
            ToneOptions to = CurrentTones();
            ColorImage sc = sourceColor;
            ColorOptions co = colorOptions.Clone();
            double wmm = widthMm, ppm = settings.PxPerMm;
            RunBusy("Preparing the design…", delegate
            {
                if (cols) p = Pipeline.PrepareColors(sc, co, wmm, ppm);
                else p = tones ? Pipeline.PrepareTones(wg, to, wmm, ppm) : Pipeline.Prepare(wg, th, wmm, ppm);
            });
            processed = p;
            processedKey = key;
            selection.Clear();
            levels = null;
            result = null;
            InvalidateSheet();
        }

        private void EnsureResult()
        {
            if (result != null) return;
            SetStatus("Building layers…");
            status.Refresh();
            ProcessedSource ps = processed;
            LayerPlan pl = LayerBuilder.ClonePlan(plan);
            LayerResult r = null;
            RunBusy("Building layers…", delegate { r = LayerBuilder.Build(ps, pl); });
            result = r;
            exportedFolder = null;
            btnOpenFolder.Enabled = false;
        }

        private void InvalidateResult()
        {
            result = null;
            InvalidateSheet();
            exportedFolder = null;
        }

        /// <summary>The sheet layouts (full and ticked subset) must be built again.</summary>
        private void InvalidateSheet()
        {
            sheetResult = null;
            sheetView = null;
        }

        // =====================================================================
        // Layer pages (one panel, re-bound to level curLevel each time it is shown)
        // =====================================================================

        private void SyncLayerRadios()
        {
            bool old = suppress;
            suppress = true;
            for (int i = 0; i < 4; i++) rbLayers[i].Checked = (i + 1 == LayerCount());
            suppress = old;
        }

        private void OnLayerCountChanged(object sender, EventArgs e)
        {
            if (suppress) return;
            RadioButton rb = (RadioButton)sender;
            if (!rb.Checked) return;
            int n = (int)rb.Tag;
            if (plan == null) return;
            plan.LayerCount = n;
            MarkDirty();
            settings.LastLayerCount = n;
            InvalidateResult();
            RebuildHeader();
            try
            {
                if (processed != null) levels = LayerBuilder.BuildLevels(processed, plan);
                else levels = null;
            }
            catch (NotImplementedException) { throw; }
            catch (Exception ex) { levels = null; ShowError(ex); }
            UpdateChrome();
        }

        private void BindLayerPage(int level)
        {
            curLevel = level;
            selection.Clear();
            lblLayerTitle.Text = LayerNaming.LongName(level);
            if (levels == null) levels = LayerBuilder.BuildLevels(processed, plan);
            RefreshLayerView(true);
        }

        private void RebuildLevels()
        {
            levels = LayerBuilder.BuildLevels(processed, plan);
            RefreshLayerView(true);
        }

        /// <summary>Re-render the picture of the current layer page; retrace the cut-line ants only when the
        /// levels changed (a selection change alone does not need it).</summary>
        private void RefreshLayerView(bool retrace)
        {
            if (processed == null || levels == null) return;
            Bitmap bmp = LayerOverlay.RenderPage(processed, levels, curLevel, selection, settings.WoodColor, settings.Legend);
            Bitmap old = overlayBmp;
            overlayBmp = bmp;
            cvLayers.Image = bmp;
            if (old != null) old.Dispose();
            if (retrace)
                cvLayers.AntPaths = Contours.Trace(LayerBuilder.LayerMask(levels, processed.CanvasWidthPx, processed.CanvasHeightPx, curLevel));
            UpdateLayerInfo();
        }

        private int PiecesOnCurrentLayer()
        {
            if (levels == null || levels.PieceCounts == null || curLevel >= levels.PieceCounts.Length) return 0;
            return levels.PieceCounts[curLevel];
        }

        private bool CurrentLayerEngraves()
        {
            return levels != null && levels.LayerHasEngrave != null && curLevel < levels.LayerHasEngrave.Length &&
                levels.LayerHasEngrave[curLevel];
        }

        private void UpdateLayerInfo()
        {
            int c = selection.Count;
            bool any = c > 0;
            bool have = processed != null && levels != null;
            int n = PiecesOnCurrentLayer();
            lblLayerInfo.Text = "This layer: " + n + (n == 1 ? " piece" : " pieces") + " · engraving: " +
                (CurrentLayerEngraves() ? "yes" : "no");
            lblSelCount.Text = c == 0 ? "Nothing selected" : (c + (c == 1 ? " piece selected" : " pieces selected"));
            RefreshTools();
            btnSelAll.Enabled = have;
            btnClearSel.Enabled = any;
            btnResetSel.Enabled = any;
            btnUndo.Enabled = undo.Count > 0;
            btnResetLayer.Enabled = plan != null && PageHasEdits(curLevel);
            if (miUndo != null) miUndo.Enabled = IsLayerStep(step) && undo.Count > 0;
        }

        private bool PageHasEdits(int level)
        {
            foreach (RegionEdit e in plan.Edits) if (e != null && e.Page == level) return true;
            foreach (JoinShape j in plan.Joins) if (j != null && j.Page == level) return true;
            return false;
        }

        /// <summary>Show what the selected pieces already have: pressed toggles and the effect box. Fires no action.</summary>
        private void RefreshTools()
        {
            bool old = suppressTools;
            suppressTools = true;
            try
            {
                ToolState st = (levels != null && processed != null)
                    ? LayerBuilder.GetToolState(levels, selection, curLevel) : new ToolState();
                bool any = selection.Count > 0 && levels != null;
                chkOnLayer.Checked = st.AllOnLayer;
                chkHole.Checked = st.AllHole;
                chkMerge.Checked = st.AllMerged;
                chkJoin.Checked = st.AllJoined;
                chkEngrave.Checked = st.AllEngraved;
                int ci = st.CommonEffect;
                if (ci < 0 || ci >= cboEffect.Items.Count) ci = -1;
                cboEffect.SelectedIndex = ci;
                chkOnLayer.Enabled = any;
                chkHole.Enabled = any;
                chkMerge.Enabled = any;
                chkJoin.Enabled = any && (st.AllJoined || selection.Count >= 2);
                chkEngrave.Enabled = any;
                cboEffect.Enabled = any;
                lblEffectDesc.Text = ci >= 0 ? EngraveEffects.Description((EngraveEffect)ci) : "";
                darkTimer.Stop();
                darkRow.Visible = any && ci >= 0;
                trkDark.Value = st.CommonDarkness >= 0 ? st.CommonDarkness : 100;
                lblDarkVal.Text = st.CommonDarkness >= 0 ? st.CommonDarkness + "%" : "mixed";
                CheckBox[] all = { chkOnLayer, chkHole, chkMerge, chkJoin, chkEngrave };
                foreach (CheckBox c in all) PaintToggle(c);
            }
            finally { suppressTools = old; }
        }

        private static void PaintToggle(CheckBox c)
        {
            if (c.Checked) { c.UseVisualStyleBackColor = false; c.BackColor = Color.FromArgb(170, 205, 245); }
            else { c.UseVisualStyleBackColor = true; c.BackColor = SystemColors.Control; }
        }

        private void PushUndo()
        {
            undo.Push(LayerBuilder.ClonePlan(plan));
        }

        private void AfterEdit()
        {
            MarkDirty();
            InvalidateResult();
            RebuildLevels();
            UpdateChrome();
        }

        /// <summary>Every action: undo snapshot, apply, rebuild the levels, re-render, keep the selection.</summary>
        private void LayerAction(int minSelection, ThreadStart apply)
        {
            if (processed == null || levels == null || selection.Count < minSelection)
            {
                if (levels != null && processed != null) RefreshTools();
                return;
            }
            PushUndo();
            try
            {
                apply();
                AfterEdit();
            }
            catch (Exception ex)
            {
                if (undo.Count > 0) undo.Pop();
                ShowError(ex);
                RefreshTools();
            }
        }

        private List<int> SelectionList()
        {
            return new List<int>(selection);
        }

        private void OnToolToggled(object sender, EventArgs e)
        {
            if (suppressTools) return;
            CheckBox c = (CheckBox)sender;
            bool on = c.Checked;
            if (c == chkOnLayer)
                LayerAction(1, delegate { LayerBuilder.SetOnLayer(processed, plan, levels, SelectionList(), curLevel, on); });
            else if (c == chkHole)
                LayerAction(1, delegate { LayerBuilder.SetHole(processed, plan, levels, SelectionList(), curLevel, on); });
            else if (c == chkMerge)
                LayerAction(1, delegate { LayerBuilder.SetMerged(processed, plan, levels, SelectionList(), curLevel, on); });
            else if (c == chkJoin)
                LayerAction(on ? 2 : 1, delegate { LayerBuilder.SetJoined(processed, plan, SelectionList(), curLevel, on); });
            else if (c == chkEngrave)
                LayerAction(1, delegate { LayerBuilder.SetEngrave(processed, plan, SelectionList(), curLevel, on); });
        }

        private void OnEffectChanged(object sender, EventArgs e)
        {
            if (suppressTools) return;
            int i = cboEffect.SelectedIndex;
            if (i < 0) return;
            EngraveEffect eff = (EngraveEffect)i;
            LayerAction(1, delegate { LayerBuilder.SetEffect(processed, plan, SelectionList(), curLevel, eff); });
        }

        /// <summary>Darkness slider released (debounced): apply to the selected pieces on this layer.</summary>
        private void ApplyDarkness()
        {
            if (processed == null || levels == null || selection.Count == 0) return;
            int v = trkDark.Value;
            LayerAction(1, delegate { LayerBuilder.SetDarkness(processed, plan, SelectionList(), curLevel, v); });
        }

        /// <summary>Test hook: set the darkness slider and apply it at once.</summary>
        public void SetDarkness(int value)
        {
            trkDark.Value = Math.Max(0, Math.Min(100, value));
            darkTimer.Stop();
            ApplyDarkness();
        }

        private void DoResetSelection()
        {
            LayerAction(1, delegate { LayerBuilder.ResetRegions(processed, plan, SelectionList()); });
        }

        private void DoSelectAll()
        {
            if (processed == null || levels == null) return;
            selection.Clear();
            foreach (int id in LayerBuilder.RegionsOnLayer(levels, curLevel)) selection.Add(id);
            RefreshLayerView(false);
        }

        private void DoClearSelection()
        {
            selection.Clear();
            RefreshLayerView(false);
        }

        private void DoResetLayer()
        {
            if (plan == null || processed == null || levels == null || !PageHasEdits(curLevel)) return;
            if (Msg("Remove every change you made on this layer?", "Reset this layer",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                PushUndo();
                LayerBuilder.ResetPage(plan, curLevel);
                AfterEdit();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void DoUndo()
        {
            if (!IsLayerStep(step) || undo.Count == 0 || processed == null) return;
            try
            {
                int count = plan.LayerCount;
                plan = undo.Pop();
                plan.LayerCount = count;
                plan.KerfMm = settings.KerfMm;
                plan.TinyAreaMm2 = settings.TinyAreaMm2;
                AfterEdit();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void OnPixelClicked(object sender, CanvasMouseEventArgs e)
        {
            if (processed == null) return;
            int id = processed.Map.LabelAt(e.X, e.Y);
            bool add = e.Shift || e.Ctrl;
            if (id == 0)
            {
                if (!add) selection.Clear();
            }
            else if (add)
            {
                if (!selection.Remove(id)) selection.Add(id);
            }
            else
            {
                selection.Clear();
                selection.Add(id);
            }
            RefreshLayerView(false);
        }

        private void OnLassoCompleted(object sender, CanvasLassoEventArgs e)
        {
            if (processed == null) return;
            int w = processed.Map.Width, h = processed.Map.Height;
            Mask m = Morphology.RasterizePolygon(w, h, e.Polygon);
            int[] labels = processed.Map.Labels;
            int[] cnt = new int[processed.Map.Regions.Count];
            bool[] bits = m.Bits;
            for (int i = 0; i < labels.Length; i++) if (bits[i]) cnt[labels[i]]++;
            if (!e.Shift) selection.Clear();
            for (int id = 1; id < cnt.Length; id++)
                if (cnt[id] > 0 && cnt[id] >= processed.Map.Regions[id].Area) selection.Add(id);
            RefreshLayerView(false);
        }

        private void OnPixelHover(object sender, CanvasMouseEventArgs e)
        {
            if (processed == null || levels == null || !IsLayerStep(step)) return;
            int id = processed.Map.LabelAt(e.X, e.Y);
            if (id == 0) { SetStatus("Outside the design"); return; }
            RegionInfo ri = processed.Map.Regions[id];
            double mm2 = ri.Area / (processed.PxPerMm * processed.PxPerMm);
            int lv = levels.RegionLevel[id];
            string where;
            if (lv <= 0) where = "through-hole";
            else if (lv == 1) where = LayerNaming.Name(1).ToLowerInvariant();
            else where = LayerNaming.Name(1).ToLowerInvariant() + " to " + LayerNaming.Name(lv);
            string s = "Piece: " + where;
            if (levels.RegionEngrave != null && id < levels.RegionEngrave.Length &&
                (levels.RegionEngrave[id] & (1 << curLevel)) != 0)
            {
                s += " · engraved here";
                if (levels.RegionEffect != null && curLevel < levels.RegionEffect.Length && levels.RegionEffect[curLevel] != null &&
                    id < levels.RegionEffect[curLevel].Length)
                    s += " (" + EngraveEffects.Name(levels.RegionEffect[curLevel][id]) + ")";
            }
            s += " · " + UnitConv.FormatArea(mm2, settings.Units);
            if (processed.Mode == ShapeMode.Tones) s += " · tone " + ri.Tone;
            else if (processed.Mode == ShapeMode.Colors && id > 0) s += " · grey " + GrayToPct(ri.Tone) + "%";
            if (levels.RegionMerged[id]) s += " · merged";
            SetStatus(s);
        }

        // =====================================================================
        // Preview step
        // =====================================================================

        private void ClearPreviewCache()
        {
            if (cvPreview != null) { cvPreview.AntPaths = null; cvPreview.Image = null; }
            foreach (KeyValuePair<int, Bitmap> kv in previewCache) kv.Value.Dispose();
            previewCache.Clear();
            previewAnts.Clear();
        }

        // ---- several designs on one sheet: model ----

        private static string TrayKey(int id, int level) { return "t" + id.ToString(CultureInfo.InvariantCulture) + "|" + level; }

        /// <summary>A new image was opened: forget where the previous current design sat on the sheet.</summary>
        private void DropCurrentFromSheet()
        {
            List<SheetItem> items = new List<SheetItem>();
            List<string> keys = new List<string>();
            List<int> cells = new List<int>();
            for (int i = 0; i < sheetKeys.Count; i++)
            {
                if (sheetKeys[i].StartsWith("cur|", StringComparison.Ordinal)) continue;
                items.Add(sheetItems[i]); keys.Add(sheetKeys[i]); cells.Add(sheetCells[i]);
            }
            sheetItems = items; sheetKeys = keys; sheetCells = cells.ToArray();
            InvalidateSheet();
            sheetSel = -1;
            shownSheet = 0;
            ClearSheetView();
        }

        /// <summary>Rebuild the item list: every tray design, then the current design. Items keep their cells;
        /// new items go into the first free cells; items of removed designs are dropped.</summary>
        private void RebuildSheetItems()
        {
            Dictionary<string, int> old = new Dictionary<string, int>();
            for (int i = 0; i < sheetKeys.Count && i < sheetCells.Length; i++) old[sheetKeys[i]] = sheetCells[i];
            List<SheetItem> items = new List<SheetItem>();
            List<string> keys = new List<string>();
            foreach (TrayDesign td in sheetTray)
                foreach (SheetItem it in SheetBuilder.ItemsFor(td.Name, td.Src, td.Result))
                {
                    items.Add(it);
                    keys.Add(TrayKey(td.Id, it.Level));
                }
            if (processed != null && result != null && sourcePath != null)
                foreach (SheetItem it in SheetBuilder.ItemsFor(BaseName(), processed, result))
                {
                    items.Add(it);
                    keys.Add("cur|" + it.Level);
                }
            if (pendingCells != null && processed != null && result != null)
            {
                // cells read from a project file: they are listed in item order (tray designs, then this one)
                old.Clear();
                for (int i = 0; i < items.Count && i < pendingCells.Length; i++) old[keys[i]] = pendingCells[i];
                pendingCells = null;
            }
            int[] cells = new int[items.Count];
            HashSet<int> used = new HashSet<int>();
            for (int i = 0; i < items.Count; i++)
            {
                int c;
                if (old.TryGetValue(keys[i], out c) && c >= 0 && used.Add(c)) cells[i] = c; else cells[i] = -1;
            }
            int next = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (cells[i] >= 0) continue;
                while (used.Contains(next)) next++;
                cells[i] = next;
                used.Add(next);
            }
            sheetItems = items;
            sheetKeys = keys;
            sheetCells = cells;
            sheetGrid = items.Count > 0 ? SheetBuilder.Grid(items, settings.SheetWidthMm, settings.SheetHeightMm, settings.PxPerMm) : null;
        }

        /// <summary>Builds (and caches until something changes) the one-sheet layout. Leaves it null when no
        /// layer canvas fits on the sheet.</summary>
        private void EnsureSheet()
        {
            if (sheetView != null || result == null || processed == null) return;
            RebuildSheetItems();
            if (sheetGrid == null || sheetGrid.PerSheet <= 0) return;
            List<SheetItem> items = sheetItems;
            int[] cells = (int[])sheetCells.Clone();
            int[] exportCells = ExportCells();
            bool all = true, any = false;
            foreach (int c in exportCells) { if (c >= 0) any = true; }
            for (int i = 0; i < cells.Length; i++) if (exportCells[i] != cells[i]) all = false;
            double sw = settings.SheetWidthMm, sh = settings.SheetHeightMm, ppm = settings.PxPerMm;
            SheetResult view = null, sub = null;
            SetStatus("Laying out the sheet…");
            status.Refresh();
            try
            {
                RunBusy("Laying out the sheet…", delegate
                {
                    view = SheetBuilder.Build(items, cells, sw, sh, ppm);
                    if (all) sub = view;
                    else if (any) sub = SheetBuilder.Build(items, exportCells, sw, sh, ppm);
                });
            }
            catch (InvalidOperationException) { view = null; sub = null; }
            sheetView = view;
            sheetResult = view == null ? null : (any ? sub : null);
            ClearSheetView();
        }

        /// <summary>Is the design a sheet item belongs to ticked? (key = "cur|level" or "t&lt;id&gt;|level")</summary>
        private bool KeyIncluded(string key)
        {
            if (key.StartsWith("cur|", StringComparison.Ordinal)) return curIncluded;
            foreach (TrayDesign td in sheetTray)
                if (key.StartsWith("t" + td.Id.ToString(CultureInfo.InvariantCulture) + "|", StringComparison.Ordinal))
                    return td.Include;
            return true;
        }

        /// <summary>The sheet cells with every piece of an unticked design set to -1 (not on the sheet).</summary>
        private int[] ExportCells()
        {
            int[] c = (int[])sheetCells.Clone();
            for (int i = 0; i < c.Length && i < sheetKeys.Count; i++)
                if (!KeyIncluded(sheetKeys[i])) c[i] = -1;
            return c;
        }

        /// <summary>Names of the ticked designs in sheet order (tray designs first, then this one).</summary>
        private List<string> TickedNames()
        {
            List<string> names = new List<string>();
            foreach (TrayDesign td in sheetTray) if (td.Include) names.Add(td.Name);
            if (sourcePath != null && curIncluded) names.Add(BaseName());
            return names;
        }

        private int TickedCount()
        {
            return TickedNames().Count;
        }

        /// <summary>Test hook: base name of the sheet export, from the ticked designs ("ori", "ori-Axe").</summary>
        public string SheetBaseName
        {
            get { return Exporter.SheetBaseName(TickedNames()); }
        }

        /// <summary>Test hook: tick or untick a design on the sheet (index in the designs list: tray designs in
        /// order, then this design).</summary>
        public void SetDesignIncluded(int index, bool included)
        {
            int total = sheetTray.Count + (sourcePath != null ? 1 : 0);
            if (index < 0 || index >= total) throw new ArgumentOutOfRangeException("index");
            SetIncludeFlag(index, included);
            ApplyIncludeChange();
        }

        private void SetIncludeFlag(int index, bool included)
        {
            if (index < sheetTray.Count) sheetTray[index].Include = included;
            else curIncluded = included;
        }

        private void ApplyIncludeChange()
        {
            InvalidateSheet();
            sheetSel = -1;
            MarkDirty();
            if (step == ExportStep && result != null && processed != null) FillExport();
            UpdateChrome();
        }

        /// <summary>Test hook: the cell of every sheet item (tray designs first, then this design).</summary>
        public int[] SheetCells
        {
            get
            {
                if (result != null && processed != null) RebuildSheetItems();
                return (int[])sheetCells.Clone();
            }
        }

        /// <summary>Test hook: number of layer pieces on the sheet (all designs).</summary>
        public int SheetItemCount
        {
            get
            {
                if (result != null && processed != null) RebuildSheetItems();
                return sheetItems.Count;
            }
        }

        /// <summary>Swap the contents of two cells (global cell numbers, 0-based); an empty cell means a move.</summary>
        public void SheetSwapCells(int cellA, int cellB)
        {
            if (result != null && processed != null) RebuildSheetItems();
            if (cellA == cellB || cellA < 0 || cellB < 0) return;
            for (int i = 0; i < sheetCells.Length; i++)
            {
                if (sheetCells[i] == cellA) sheetCells[i] = cellB;
                else if (sheetCells[i] == cellB) sheetCells[i] = cellA;
            }
            SheetChanged();
        }

        /// <summary>Add a copy of this design (same layers) to the sheet.</summary>
        public void AddCopyToSheet()
        {
            if (processed == null || plan == null) return;
            try
            {
                EnsureResult();
                RebuildSheetItems();
                TrayDesign td = new TrayDesign();
                td.Id = ++trayCounter;
                td.Name = BaseName();     // a copy keeps the design's name, so the sheet name counts it once
                td.IsCopy = true;
                td.Src = processed;
                td.Result = result;
                td.Recipe = CurrentRecipe();
                sheetTray.Add(td);
                settings.LastExportMode = ExportMode.Sheet;
                SheetChanged();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        /// <summary>Something about the sheet changed (cells, tray): rebuild it and refresh the page.</summary>
        private void SheetChanged()
        {
            InvalidateSheet();
            sheetSel = -1;
            exportedFolder = null;
            MarkDirty();
            if (step == ExportStep && result != null && processed != null) FillExport();
            UpdateChrome();
        }

        private void DoAddDesign()
        {
            if (result == null || processed == null) return;
            RebuildSheetItems();
            TrayDesign td = new TrayDesign();
            td.Id = ++trayCounter;
            td.Name = BaseName();
            td.Src = processed;
            td.Result = result;
            td.Recipe = CurrentRecipe();
            td.Include = curIncluded;
            string keepProject = projectPath;
            bool keepDirty = dirty;
            for (int i = 0; i < sheetKeys.Count; i++)
                if (sheetKeys[i].StartsWith("cur|", StringComparison.Ordinal))
                    sheetKeys[i] = TrayKey(td.Id, int.Parse(sheetKeys[i].Substring(4), CultureInfo.InvariantCulture));
            sheetTray.Add(td);
            settings.LastExportMode = ExportMode.Sheet;
            bool opened = false;
            try { opened = BrowseForImage(false); }
            catch (Exception ex) { ShowError(ex); }
            if (opened)
            {
                // the new image joins the same project: the tray changed, so there is something to save
                projectPath = keepProject;
                curIncluded = true;
                dirty = true;
                UpdateTitle();
                return;
            }
            // cancelled: put the design back
            sheetTray.Remove(td);
            curIncluded = td.Include;
            string prefix = "t" + td.Id.ToString(CultureInfo.InvariantCulture) + "|";
            for (int i = 0; i < sheetKeys.Count; i++)
                if (sheetKeys[i].StartsWith(prefix, StringComparison.Ordinal))
                    sheetKeys[i] = "cur|" + sheetKeys[i].Substring(prefix.Length);
            SheetChanged();
            dirty = keepDirty;
            UpdateTitle();
        }

        private void DoRemoveDesign()
        {
            int i = lstDesigns.SelectedIndex;
            if (i < 0 || i >= sheetTray.Count) return;
            sheetTray.RemoveAt(i);
            SheetChanged();
        }

        // ---- sheet grid view ----

        private int SheetShownCount()
        {
            return sheetView == null ? 0 : sheetView.SheetCount + 1;   // one more (empty) sheet can always be viewed
        }

        private void ClearSheetView()
        {
            foreach (KeyValuePair<int, Bitmap> kv in sheetBmps) staleSheetBmps.Add(kv.Value);
            sheetBmps.Clear();
            sheetAnts.Clear();
        }

        private List<Bitmap> staleSheetBmps = new List<Bitmap>();

        private void DisposeStaleSheetBmps()
        {
            foreach (Bitmap b in staleSheetBmps) b.Dispose();
            staleSheetBmps.Clear();
        }

        private Bitmap SheetBitmap(int i)
        {
            Bitmap bmp;
            if (sheetBmps.TryGetValue(i, out bmp)) return bmp;
            if (i < sheetView.SheetCount)
            {
                bmp = SheetBuilder.RenderPreview(sheetView, i, settings.WoodColor, settings.Legend);
                FadeUntickedPieces(bmp, i);
            }
            else
            {
                int w = Math.Min(sheetView.SheetWidthPx, 1200);
                int h = Math.Max(1, (int)Math.Round((double)w * sheetView.SheetHeightPx / sheetView.SheetWidthPx));
                bmp = new Bitmap(w, h);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    using (Pen pn = new Pen(Color.FromArgb(150, 150, 150), 2f)) g.DrawRectangle(pn, 1, 1, w - 2, h - 2);
                }
            }
            sheetBmps[i] = bmp;
            return bmp;
        }

        /// <summary>Draw the pieces of unticked designs about 70% towards white.</summary>
        private void FadeUntickedPieces(Bitmap bmp, int sheet)
        {
            double sc = bmp.Width / (double)sheetView.SheetWidthPx;
            using (Graphics g = Graphics.FromImage(bmp))
            using (Brush veil = new SolidBrush(Color.FromArgb(179, 255, 255, 255)))
            {
                foreach (SheetPlacement pl in sheetView.Placements)
                {
                    if (pl.Sheet != sheet || pl.Item < 0 || pl.Item >= sheetKeys.Count) continue;
                    if (KeyIncluded(sheetKeys[pl.Item])) continue;
                    g.FillRectangle(veil, (float)(pl.X * sc), (float)(pl.Y * sc),
                        (float)Math.Ceiling(pl.Width * sc), (float)Math.Ceiling(pl.Height * sc));
                }
            }
        }

        private void ShowSheetView()
        {
            if (sheetView == null || sheetGrid == null)
            {
                cvSheet.AntPaths = null;
                cvSheet.Image = null;
                DisposeStaleSheetBmps();
                lblSheetNo.Text = "";
                btnSheetPrev.Enabled = false;
                btnSheetNext.Enabled = false;
                return;
            }
            int count = SheetShownCount();
            if (shownSheet >= count) shownSheet = count - 1;
            if (shownSheet < 0) shownSheet = 0;
            Bitmap bmp = SheetBitmap(shownSheet);
            List<PointF[]> ants = null;
            if (shownSheet < sheetView.SheetCount && !sheetAnts.TryGetValue(shownSheet, out ants))
            {
                // cut lines only around the ticked designs (the subset layout has the same cells)
                if (sheetResult != null && shownSheet < sheetResult.SheetCount)
                    ants = Contours.Trace(sheetResult.ExactMasks[shownSheet]);
                else ants = new List<PointF[]>();
                sheetAnts[shownSheet] = ants;
            }
            cvSheet.Image = bmp;
            cvSheet.AntPaths = ants;
            DisposeStaleSheetBmps();
            lblSheetNo.Text = shownSheet < sheetView.SheetCount
                ? "Sheet " + (shownSheet + 1) + " of " + sheetView.SheetCount
                : "Sheet " + (shownSheet + 1) + " (new, empty)";
            btnSheetPrev.Enabled = shownSheet > 0;
            btnSheetNext.Enabled = shownSheet < count - 1;
        }

        private string NoSuffix(double mm)
        {
            string suffix = " " + UnitConv.Suffix(settings.Units);
            string w = UnitConv.Format(mm, settings.Units);
            return w.EndsWith(suffix) ? w.Substring(0, w.Length - suffix.Length) : w;
        }

        private void RefreshSheetPanel()
        {
            fillingSheet = true;
            try
            {
                int sel = lstDesigns.SelectedIndex;
                lstDesigns.Items.Clear();
                foreach (TrayDesign td in sheetTray)
                    lstDesigns.Items.Add(td.IsCopy ? td.Name + " (copy)" : td.Name, td.Include);
                if (sourcePath != null) lstDesigns.Items.Add("(this design) " + BaseName(), curIncluded);
                if (sel >= 0 && sel < lstDesigns.Items.Count) lstDesigns.SelectedIndex = sel;
            }
            finally { fillingSheet = false; }
            btnRemoveDesign.Enabled = lstDesigns.SelectedIndex >= 0 && lstDesigns.SelectedIndex < sheetTray.Count;
            btnAddCopy.Enabled = result != null && processed != null;
            btnAddDesign.Enabled = result != null && processed != null;
            if (sheetView != null && sheetGrid != null)
            {
                int designs = TickedCount();
                int pieces = 0;
                foreach (int c in ExportCells()) if (c >= 0) pieces++;
                lblSheetInfo.Text = sheetGrid.Cols + " x " + sheetGrid.Rows + " cells per sheet, each " +
                    NoSuffix(sheetGrid.CellWidthPx / sheetGrid.PxPerMm) + " x " +
                    UnitConv.Format(sheetGrid.CellHeightPx / sheetGrid.PxPerMm, settings.Units) + " · " +
                    designs + (designs == 1 ? " design, " : " designs, ") + pieces +
                    (pieces == 1 ? " piece" : " pieces") + " · " + (sheetResult == null ? 0 : sheetResult.SheetCount) +
                    ((sheetResult != null && sheetResult.SheetCount == 1) ? " sheet" : " sheets");
            }
            else lblSheetInfo.Text = "";
            ShowSheetView();
            cvSheet.Invalidate();
        }

        private void UpdateSheetPanelVisible()
        {
            bool on = rbOutSheet.Checked && rbOutSheet.Enabled && sheetView != null;
            sheetLeft.Visible = on;
            sheetRight.Visible = on;
            exportMid.ColumnStyles[0] = on ? new ColumnStyle(SizeType.Absolute, UiUtil.S(470)) : new ColumnStyle(SizeType.Percent, 100f);
            exportMid.ColumnStyles[1] = on ? new ColumnStyle(SizeType.Percent, 100f) : new ColumnStyle(SizeType.Absolute, 0f);
        }

        private int SheetCellAtImage(int ix, int iy)
        {
            if (sheetGrid == null || sheetGrid.PerSheet <= 0 || cvSheet.Image == null) return -1;
            double sc = cvSheet.Image.Width / (double)sheetGrid.SheetWidthPx;
            int x = (int)(ix / sc), y = (int)(iy / sc);
            int col = x / sheetGrid.CellWidthPx, row = y / sheetGrid.CellHeightPx;
            if (x < 0 || y < 0 || col >= sheetGrid.Cols || row >= sheetGrid.Rows) return -1;
            return shownSheet * sheetGrid.PerSheet + row * sheetGrid.Cols + col;
        }

        private int ItemInCell(int cell)
        {
            for (int i = 0; i < sheetCells.Length; i++) if (sheetCells[i] == cell) return i;
            return -1;
        }

        private void OnSheetClicked(object sender, CanvasMouseEventArgs e)
        {
            int cell = SheetCellAtImage(e.X, e.Y);
            if (cell < 0) return;
            if (sheetSel < 0) { sheetSel = cell; cvSheet.Invalidate(); }
            else if (sheetSel == cell) { sheetSel = -1; cvSheet.Invalidate(); }
            else if (ItemInCell(sheetSel) < 0 && ItemInCell(cell) < 0) { sheetSel = cell; cvSheet.Invalidate(); }
            else
            {
                int a = sheetSel;
                sheetSel = -1;
                SheetSwapCells(a, cell);
            }
        }

        private void OnSheetHover(object sender, CanvasMouseEventArgs e)
        {
            int cell = SheetCellAtImage(e.X, e.Y);
            if (cell < 0) return;
            int it = ItemInCell(cell);
            SetStatus("Cell " + (cell + 1) + ": " + (it >= 0 ? sheetItems[it].Label : "empty"));
        }

        private void OnSheetRightClicked(object sender, CanvasMouseEventArgs e)
        {
            int cell = SheetCellAtImage(e.X, e.Y);
            if (cell < 0 || sheetItems.Count == 0) return;
            if (cellMenu != null) cellMenu.Dispose();
            cellMenu = new ContextMenuStrip();
            int occupant = ItemInCell(cell);
            for (int i = 0; i < sheetItems.Count; i++)
            {
                ToolStripMenuItem mi = new ToolStripMenuItem(sheetItems[i].Label);
                mi.Checked = i == occupant;
                int item = i;
                mi.Click += delegate { AssignItemToCell(item, cell); };
                cellMenu.Items.Add(mi);
            }
            cellMenu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem empty = new ToolStripMenuItem("(empty)");
            empty.Checked = occupant < 0;
            empty.Click += delegate { EmptyCell(cell); };
            cellMenu.Items.Add(empty);
            cellMenu.Show(cvSheet, e.Client);
        }

        /// <summary>Put an item in a cell; the previous occupant goes to the item's old cell.</summary>
        private void AssignItemToCell(int item, int cell)
        {
            if (item < 0 || item >= sheetCells.Length) return;
            int oldCell = sheetCells[item];
            if (oldCell == cell) return;
            SheetSwapCells(oldCell, cell);
        }

        /// <summary>Empty a cell: its piece moves to the first free cell after all used cells.</summary>
        private void EmptyCell(int cell)
        {
            int occ = ItemInCell(cell);
            if (occ < 0) return;
            int max = -1;
            foreach (int c in sheetCells) if (c > max) max = c;
            sheetCells[occ] = max + 1;
            SheetChanged();
        }

        private void PaintSheetOverlay(object sender, PaintEventArgs e)
        {
            if (sheetGrid == null || sheetGrid.PerSheet <= 0 || cvSheet.Image == null || sheetView == null) return;
            Graphics g = e.Graphics;
            double sc = cvSheet.Image.Width / (double)sheetGrid.SheetWidthPx;
            Color selCol = settings.Legend != null ? settings.Legend.Selected : Color.FromArgb(0, 120, 215);
            using (Pen grid = new Pen(Color.FromArgb(150, 90, 90, 90), 1f))
            using (Pen selPen = new Pen(selCol, Math.Max(2f, UiUtil.S(3))))
            using (Brush selBrush = new SolidBrush(Color.FromArgb(70, selCol)))
            using (Brush tagBack = new SolidBrush(Color.FromArgb(210, 255, 255, 255)))
            {
                for (int slot = 0; slot < sheetGrid.PerSheet; slot++)
                {
                    int cell = shownSheet * sheetGrid.PerSheet + slot;
                    int sh;
                    Rectangle r = SheetBuilder.CellRect(sheetGrid, cell, out sh);
                    PointF p0 = cvSheet.ImageToClient(new PointF((float)(r.X * sc), (float)(r.Y * sc)));
                    PointF p1 = cvSheet.ImageToClient(new PointF((float)(r.Right * sc), (float)(r.Bottom * sc)));
                    RectangleF rf = new RectangleF(p0.X, p0.Y, p1.X - p0.X, p1.Y - p0.Y);
                    if (cell == sheetSel) g.FillRectangle(selBrush, rf);
                    g.DrawRectangle(grid, rf.X, rf.Y, rf.Width, rf.Height);
                    if (cell == sheetSel) g.DrawRectangle(selPen, rf.X, rf.Y, rf.Width, rf.Height);
                    string num = (cell + 1).ToString(CultureInfo.InvariantCulture);
                    int it = ItemInCell(cell);
                    string tag = it >= 0 && rf.Width > UiUtil.S(140) ? num + "  " + sheetItems[it].Label : num;
                    Size ts = TextRenderer.MeasureText(tag, smallFont);
                    float tw = Math.Min(ts.Width, rf.Width - 4);
                    if (tw < 8) continue;
                    RectangleF tr = new RectangleF(rf.X + 2, rf.Y + 2, tw, ts.Height);
                    g.FillRectangle(tagBack, tr);
                    TextRenderer.DrawText(g, tag, smallFont, Rectangle.Round(tr), Color.Black,
                        TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.Left);
                }
            }
        }

        private void OnSheetPage(int delta)
        {
            if (sheetView == null) return;
            shownSheet = Math.Max(0, Math.Min(SheetShownCount() - 1, shownSheet + delta));
            ShowSheetView();
            cvSheet.Invalidate();
        }

        /// <summary>Sizes note of the sheet export (all designs on the sheet).</summary>
        private string SheetSizesText(string bn, List<ExportFile> files)
        {
            List<SheetItem> ticked = new List<SheetItem>();
            for (int i = 0; i < sheetItems.Count; i++)
                if (i < sheetKeys.Count && KeyIncluded(sheetKeys[i])) ticked.Add(sheetItems[i]);
            return Exporter.BuildSheetSizesText(bn, ticked, sheetResult, files, settings.Units, plan.KerfMm);
        }

        /// <summary>"12.000 x 12.000 in" (the sheet size in the user's units).</summary>
        private string SheetSizeText()
        {
            string suffix = " " + UnitConv.Suffix(settings.Units);
            string w = UnitConv.Format(settings.SheetWidthMm, settings.Units);
            if (w.EndsWith(suffix)) w = w.Substring(0, w.Length - suffix.Length);
            string r = w + " x " + UnitConv.Format(settings.SheetHeightMm, settings.Units);
            if (settings.Units == Units.Millimeters)
                r += " = " + (settings.SheetWidthMm / 25.4).ToString("0.0#", CultureInfo.InvariantCulture) + " x " +
                    (settings.SheetHeightMm / 25.4).ToString("0.0#", CultureInfo.InvariantCulture) + " in";
            return r;
        }

        private void FillPreview()
        {
            ClearPreviewCache();
            previewKeys.Clear();
            fillingPreview = true;
            try
            {
                lstPreview.Items.Clear();
                lstPreview.Items.Add("Stacked preview");
                previewKeys.Add("S");
                for (int k = 1; k <= result.LayerCount; k++)
                {
                    lstPreview.Items.Add(LayerNaming.LongName(k));
                    previewKeys.Add("L" + k);
                }
                EnsureSheet();
                if (sheetResult != null)
                {
                    for (int i = 0; i < sheetResult.SheetCount; i++)
                    {
                        string label = sheetResult.SheetCount == 1
                            ? "Sheet layout (" + SheetSizeText() + ")"
                            : "Sheet " + (i + 1) + " of " + sheetResult.SheetCount + " (" + SheetSizeText() + ")";
                        lstPreview.Items.Add(label);
                        previewKeys.Add("H" + i);
                    }
                }
                lstPreview.SelectedIndex = 0;
            }
            finally { fillingPreview = false; }
            ShowSelectedPreview();
        }

        private void ShowSelectedPreview()
        {
            int i = lstPreview.SelectedIndex;
            if (i < 0 || result == null || i >= previewKeys.Count) return;
            string key = previewKeys[i];
            int arg = key.Length > 1 ? int.Parse(key.Substring(1), CultureInfo.InvariantCulture) : 0;
            Bitmap bmp;
            if (!previewCache.TryGetValue(i, out bmp))
            {
                if (key[0] == 'S') bmp = StackPreview.Render(processed, result, settings.WoodColor, settings.Legend);
                else if (key[0] == 'L') bmp = LayerOverlay.RenderLayer(processed, result, arg, settings.WoodColor, settings.Legend);
                else bmp = SheetBuilder.RenderPreview(sheetResult, arg, settings.WoodColor, settings.Legend);
                previewCache[i] = bmp;
            }
            List<PointF[]> ants = null;
            if (key[0] != 'S' && !previewAnts.TryGetValue(i, out ants))
            {
                if (key[0] == 'L')
                    ants = Contours.Trace(LayerBuilder.LayerMask(result, processed.CanvasWidthPx, processed.CanvasHeightPx, arg));
                else
                    ants = Contours.Trace(sheetResult.ExactMasks[arg]);
                previewAnts[i] = ants;
            }
            cvPreview.Image = bmp;
            cvPreview.AntPaths = ants;
        }

        // =====================================================================
        // Export step
        // =====================================================================

        private string BaseName()
        {
            if (designName != null) return designName;
            return Exporter.SafeName(Path.GetFileNameWithoutExtension(sourcePath));
        }

        private string OutputFolder()
        {
            string parent = exportParent != null ? exportParent : settings.DefaultOutputFolder;
            if (SheetMode()) return Exporter.SheetOutputFolderFor(sourcePath, parent, SheetBaseName);
            return Exporter.OutputFolderFor(sourcePath, parent);
        }

        /// <summary>True when the "one sheet" output is chosen and possible.</summary>
        private bool SheetMode()
        {
            return rbOutSheet != null && rbOutSheet.Checked && rbOutSheet.Enabled && sheetView != null;
        }

        /// <summary>Base name of the files: the ticked designs' letters on a sheet, the design name otherwise.</summary>
        private string ExportBaseName()
        {
            return SheetMode() ? SheetBaseName : BaseName();
        }

        private List<ExportFile> ExportFilesNow(string bn)
        {
            if (SheetMode())
                return sheetResult == null ? new List<ExportFile>() : Exporter.PlanSheetFiles(bn, sheetResult);
            return Exporter.PlanFiles(bn, result);
        }

        private void FillExport()
        {
            EnsureSheet();
            bool can = sheetView != null;
            fillingExport = true;
            try
            {
                rbOutSheet.Text = "One sheet with all layers side by side (" + SheetSizeText() + ")" +
                    (can ? "" : " – the design is larger than the sheet (change the sheet size in Preferences)");
                rbOutSheet.Enabled = can;
                bool useSheet = can && settings.LastExportMode == ExportMode.Sheet;
                rbOutSheet.Checked = useSheet;
                rbOutLayers.Checked = !useSheet;
            }
            finally { fillingExport = false; }
            if (sheetView != null && shownSheet >= SheetShownCount()) shownSheet = 0;
            UpdateSheetPanelVisible();
            RefreshSheetPanel();
            RefreshExportList();
        }

        private void OnOutputModeChanged()
        {
            if (fillingExport) return;
            MarkDirty();
            if (rbOutSheet.Enabled) settings.LastExportMode = rbOutSheet.Checked ? ExportMode.Sheet : ExportMode.Layers;
            UpdateSheetPanelVisible();
            RefreshExportList();
        }

        private void RefreshExportList()
        {
            lvFiles.Items.Clear();
            string bn = ExportBaseName();
            txtFolder.Text = OutputFolder();
            foreach (ExportFile f in ExportFilesNow(bn))
            {
                ListViewItem it = new ListViewItem(f.FileName);
                it.SubItems.Add(f.Description);
                lvFiles.Items.Add(it);
            }
            ListViewItem s = new ListViewItem(Exporter.SizesFileName(bn));
            s.SubItems.Add("Sizes and assembly notes (text)");
            lvFiles.Items.Add(s);
            if (SheetMode())
                lblSizeBig.Text = "In LaserGRBL, import both sheet files at exactly " +
                    SizeText(settings.SheetWidthMm, settings.SheetHeightMm);
            else
                lblSizeBig.Text = "In LaserGRBL, import every file at exactly " +
                    SizeText(processed.CanvasWidthMm, processed.CanvasHeightMm);
            lblSepNote.Visible = !SheetMode() && sheetTray.Count > 0;
            btnOpenFolder.Enabled = exportedFolder != null;
            btnExport.Enabled = !(SheetMode() && sheetResult == null);
        }

        private void ChangeOutputFolder()
        {
            if (Unattended) return;
            using (FolderBrowserDialog fd = new FolderBrowserDialog())
            {
                fd.Description = "Choose the folder that will contain the " + BaseName() + "_layers folder.";
                if (fd.ShowDialog(this) == DialogResult.OK)
                {
                    exportParent = fd.SelectedPath;
                    exportedFolder = null;
                    btnOpenFolder.Enabled = false;
                    txtFolder.Text = OutputFolder();
                }
            }
        }

        private void CopySize()
        {
            double w = SheetMode() ? settings.SheetWidthMm : processed.CanvasWidthMm;
            double h = SheetMode() ? settings.SheetHeightMm : processed.CanvasHeightMm;
            string s = string.Format(CultureInfo.InvariantCulture, "{0:0.##} x {1:0.##} mm", w, h);
            try { Clipboard.SetText(s); SetStatus("Copied: " + s); }
            catch (Exception ex) { ShowError(ex); }
        }

        private void DoExport()
        {
            if (result == null || processed == null) return;
            try
            {
                bool sheetMode = SheetMode();
                if (sheetMode && sheetResult == null) return;     // nothing ticked
                string folder = OutputFolder();
                string bn = ExportBaseName();
                List<ExportFile> files = ExportFilesNow(bn);
                List<string> names = new List<string>();
                foreach (ExportFile f in files) names.Add(f.FileName);
                names.Add(Exporter.SizesFileName(bn));
                List<string> existing = Exporter.FindExisting(folder, names);
                if (existing.Count > 0)
                {
                    if (Msg("Replace " + existing.Count + " existing file" + (existing.Count == 1 ? "" : "s") + "?",
                        "LaserLayer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                }
                List<string> stale = Exporter.FindStale(folder, bn, files);
                bool recycleStale = false;
                if (stale.Count > 0)
                {
                    List<string> shortNames = new List<string>();
                    foreach (string s in stale) shortNames.Add("  " + Path.GetFileName(s));
                    recycleStale = Msg(
                        "This folder also has " + stale.Count + " layer file" + (stale.Count == 1 ? "" : "s") +
                        " from an earlier export that this export will not replace:\r\n\r\n" + string.Join("\r\n", shortNames.ToArray()) +
                        "\r\n\r\nMove " + (stale.Count == 1 ? "it" : "them") + " to the Recycle Bin so the folder only holds this export?",
                        "LaserLayer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                }
                SetStatus("Saving…");
                status.Refresh();
                string sizes = sheetMode
                    ? SheetSizesText(bn, files)
                    : Exporter.BuildSizesText(bn, processed, result, files, settings.Units, plan.KerfMm);
                ProcessedSource ps = processed;
                RunBusy("Saving files…", delegate { Exporter.WriteAll(folder, bn, files, ps.Dpi, sizes); });
                if (recycleStale)
                {
                    foreach (string s in stale)
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(s,
                            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                exportedFolder = folder;
                btnOpenFolder.Enabled = true;
                lastExportStatus = "Saved " + names.Count + " files to " + folder;
                SetStatus(lastExportStatus);
            }
            catch (Exception ex) { ShowError(ex); }
            finally { UseWaitCursor = false; }
        }

        private void OpenOutputFolder()
        {
            if (exportedFolder == null) return;
            try { Process.Start("explorer.exe", "\"" + exportedFolder + "\""); }
            catch (Exception ex) { ShowError(ex); }
        }

        // =====================================================================
        // Project files (.laserlayer)
        // =====================================================================

        /// <summary>Test hook: the project file this window is working on (null = none yet).</summary>
        public string ProjectPath { get { return projectPath; } }

        /// <summary>Test hook: true when there are unsaved changes.</summary>
        public bool Dirty { get { return dirty; } }

        /// <summary>The recipe of the design being edited.</summary>
        private DesignRecipe CurrentRecipe()
        {
            DesignRecipe r = new DesignRecipe();
            r.Name = BaseName();
            r.SourcePath = sourcePath ?? "";
            r.SourceGray = sourceGray;
            r.Invert = chkInvert.Checked;
            r.AutoThreshold = chkAuto.Checked;
            r.Threshold = trackTh.Value;
            r.WidthMm = widthMm;
            r.Mode = ColorMode ? ShapeMode.Colors : (ToneMode ? ShapeMode.Tones : ShapeMode.BlackWhite);
            r.Tones = CurrentTones();
            r.SourceColor = sourceColor;
            r.Colors = colorOptions.Clone();
            r.Plan = LayerBuilder.ClonePlan(plan);
            return r;
        }

        private LaserLayerProject BuildProject()
        {
            LaserLayerProject p = new LaserLayerProject();
            p.Current = CurrentRecipe();
            foreach (TrayDesign td in sheetTray)
            {
                DesignRecipe r = td.Recipe;
                p.Tray.Add(r);
            }
            if (result != null && processed != null) RebuildSheetItems();
            p.SheetCells = pendingCells != null ? (int[])pendingCells.Clone() : (int[])sheetCells.Clone();
            bool[] inc = new bool[sheetTray.Count + 1];
            for (int i = 0; i < sheetTray.Count; i++) inc[i] = sheetTray[i].Include;
            inc[sheetTray.Count] = curIncluded;
            p.SheetInclude = inc;
            p.ExportMode = rbOutSheet.Checked ? ExportMode.Sheet : ExportMode.Layers;
            p.Step = step;
            p.PxPerMm = settings.PxPerMm;
            return p;
        }

        /// <summary>Save to the project's file; asks for a file name first if it has none. True if saved.</summary>
        private bool SaveProject()
        {
            if (sourceGray == null) return false;
            if (projectPath == null) return SaveProjectAs();
            return SaveProjectTo(projectPath);
        }

        private bool SaveProjectAs()
        {
            if (sourceGray == null || Unattended) return false;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Save project";
                d.Filter = ProjectFile.Filter;
                d.DefaultExt = "laserlayer";
                d.AddExtension = true;
                d.OverwritePrompt = true;
                d.FileName = BaseName() + ProjectFile.Extension;
                try
                {
                    string dir = projectPath != null ? Path.GetDirectoryName(projectPath) : Path.GetDirectoryName(Path.GetFullPath(sourcePath));
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) d.InitialDirectory = dir;
                }
                catch (Exception) { }
                if (d.ShowDialog(this) != DialogResult.OK) return false;
                return SaveProjectTo(d.FileName);
            }
        }

        /// <summary>Test hook: save the project to this file without any dialog. True if it was saved.</summary>
        public bool SaveProjectTo(string path)
        {
            if (sourceGray == null || plan == null) return false;
            try
            {
                string full = Path.GetFullPath(path);
                ProjectFile.Save(full, BuildProject());
                projectPath = full;
            }
            catch (Exception ex)
            {
                ShowError(ex);
                return false;
            }
            dirty = false;
            UpdateTitle();
            SetStatus("Saved project to " + projectPath);
            lastExportStatus = status.Text;
            return true;
        }

        /// <summary>Open a project file: the current design, the designs waiting on the sheet, the cells, ticks,
        /// export mode and the step it was saved at. False (after telling the user) if it cannot be opened.</summary>
        public bool OpenProject(string path)
        {
            LaserLayerProject proj;
            try
            {
                proj = ProjectFile.Load(path);
            }
            catch (InvalidDataException ex)
            {
                Msg(ex.Message, "LaserLayer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            // rebuild the tray designs first: nothing of the open project is touched until this worked
            List<TrayDesign> tray = new List<TrayDesign>();
            try
            {
                double ppm = settings.PxPerMm;
                List<DesignRecipe> recipes = proj.Tray;
                ProcessedSource[] srcs = new ProcessedSource[recipes.Count];
                LayerResult[] results = new LayerResult[recipes.Count];
                RunBusy("Opening the project…", delegate
                {
                    for (int i = 0; i < recipes.Count; i++)
                    {
                        GrayImage wg;
                        int th;
                        ProjectFile.Rebuild(recipes[i], ppm, out wg, out th, out srcs[i], out results[i]);
                    }
                });
                for (int i = 0; i < recipes.Count; i++)
                {
                    TrayDesign td = new TrayDesign();
                    td.Recipe = recipes[i];
                    td.Name = Exporter.SafeName(recipes[i].Name);
                    td.Src = srcs[i];
                    td.Result = results[i];
                    td.Include = proj.SheetInclude == null || i >= proj.SheetInclude.Length || proj.SheetInclude[i];
                    tray.Add(td);
                }
            }
            catch (NotImplementedException) { throw; }
            catch (Exception ex)
            {
                Msg("Could not open the project.\r\n\r\n" + ex.Message, "LaserLayer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            string full = Path.GetFullPath(path);
            loadingProject = true;
            try
            {
                DesignRecipe cur = proj.Current;
                sheetTray.Clear();
                foreach (TrayDesign td in tray) { td.Id = ++trayCounter; sheetTray.Add(td); }
                sourcePath = cur.SourcePath;
                sourceGray = cur.SourceGray;
                sourceColor = cur.SourceColor;
                colorOptions = cur.Colors != null ? cur.Colors.Clone() : new ColorOptions();
                designName = Exporter.SafeName(cur.Name);
                plan = cur.Plan;
                plan.LayerCount = Math.Max(1, Math.Min(4, plan.LayerCount));
                undo.Clear();
                selection.Clear();
                processed = null; processedKey = null; levels = null; result = null;
                curLevel = 1;
                widthMm = cur.WidthMm;
                sheetItems = new List<SheetItem>();
                sheetKeys = new List<string>();
                sheetCells = new int[0];
                sheetGrid = null;
                pendingCells = proj.SheetCells == null ? null : (int[])proj.SheetCells.Clone();
                InvalidateSheet();
                sheetSel = -1;
                shownSheet = 0;
                ClearSheetView();
                curIncluded = proj.SheetInclude == null || proj.SheetInclude.Length <= tray.Count ||
                    proj.SheetInclude[tray.Count];
                exportedFolder = null; exportParent = null; step2PreviewKey = null;
                lastExportStatus = "";
                suppress = true;
                chkInvert.Checked = cur.Invert;
                chkAuto.Checked = cur.AutoThreshold;
                trackTh.Enabled = !cur.AutoThreshold;
                ToneOptions ct = cur.Tones ?? new ToneOptions();
                nudToneDiff.Value = Math.Max(nudToneDiff.Minimum, Math.Min(nudToneDiff.Maximum, ct.ToneDifference));
                textureMm = ct.TextureMm;
                toneMinWidthMm = ct.MinWidthMm;
                ConfigureTextureBox();
                nudColorDiff.Value = Math.Max(nudColorDiff.Minimum, Math.Min(nudColorDiff.Maximum, colorOptions.ColorDifference));
                suggestedMode = sourceColor != null ? ShapeMode.Colors : ToneSegmenter.SuggestMode(sourceGray);
                bool curColors = cur.Mode == ShapeMode.Colors && sourceColor != null;
                rbModeColors.Enabled = sourceColor != null;
                rbModeColors.Checked = curColors;
                rbModeTones.Checked = !curColors && cur.Mode == ShapeMode.Tones;
                rbModeBw.Checked = !curColors && cur.Mode != ShapeMode.Tones;
                FillColorTable();
                ApplyModeUi();
                suppress = false;
                settings.LastLayerCount = plan.LayerCount;
                RebuildHeader();
                try
                {
                    string dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir)) settings.LastOpenFolder = dir;
                }
                catch (Exception) { }
                Rebuild1();
                suppress = true;
                if (!cur.AutoThreshold)
                {
                    trackTh.Value = Math.Max(1, Math.Min(254, cur.Threshold));
                    lblThValue.Text = trackTh.Value.ToString();
                }
                suppress = false;
                UpdateBw();
                settings.LastExportMode = proj.ExportMode;
                fillingExport = true;
                try
                {
                    rbOutSheet.Checked = proj.ExportMode == ExportMode.Sheet;
                    rbOutLayers.Checked = proj.ExportMode != ExportMode.Sheet;
                }
                finally { fillingExport = false; }
                projectPath = full;
                dirty = false;
                ShowStep(1);
                int target = Math.Max(1, Math.Min(StepCount, proj.Step));
                if (target > 1) GoToStep(target);
            }
            catch (NotImplementedException) { throw; }
            catch (Exception ex)
            {
                ShowError(ex);
                return false;
            }
            finally
            {
                suppress = false;
                loadingProject = false;
            }
            projectPath = full;
            dirty = false;
            UpdateChrome();
            SetStatus("Opened project " + Path.GetFileName(full));
            lastExportStatus = status.Text;
            return true;
        }

        // =====================================================================
        // Preferences
        // =====================================================================

        private void ShowPreferences()
        {
            if (Unattended) return;
            double oldPx = settings.PxPerMm;
            using (PreferencesForm pf = new PreferencesForm(settings))
            {
                if (pf.ShowDialog(this) != DialogResult.OK) return;
            }
            ApplyPreferences(oldPx);
        }

        private void ApplyPreferences(double oldPx)
        {
            ApplyLegendColors();
            if (plan != null)
            {
                plan.KerfMm = settings.KerfMm;
                plan.TinyAreaMm2 = settings.TinyAreaMm2;
            }
            InvalidateResult();
            levels = null;
            if (Math.Abs(oldPx - settings.PxPerMm) > 1e-9) { processed = null; processedKey = null; }
            try
            {
                ConfigureTextureBox();
                if (step == 2) { ConfigureWidthBox(); UpdateSizeInfo(); }
                else if (step >= 3)
                {
                    int s = step;
                    ShowStep(s);
                }
            }
            catch (Exception ex) { ShowError(ex); }
            UpdateChrome();
        }
    }
}
