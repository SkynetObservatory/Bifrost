namespace BifrostDemo;

partial class Form1
{
    private System.ComponentModel.IContainer components = null;

    private Label   gaiaCacheLabel = null!;
    private TableLayoutPanel gaiaCacheRow = null!;
    private TextBox gaiaCacheTextBox = null!;
    private Button  gaiaCacheBrowseButton = null!;
    private FolderBrowserDialog gaiaCacheFolderDialog = null!;
    private Label   inputLabel = null!;
    private TableLayoutPanel fileRow = null!;
    private TextBox inputTextBox = null!;
    private Button  browseButton = null!;
    private Label   infoLabel = null!;
    private TableLayoutPanel metricsPanel = null!;
    private Label   outputLabel = null!;
    private TextBox outputTextBox = null!;
    private OpenFileDialog openFileDialog = null!;

    // One value label per metric row. To expose a new diagnostic, add a
    // field here and an AddMetricRow call below.
    private Label val_Dimensions     = null!;
    private Label val_Ra             = null!;
    private Label val_Dec            = null!;
    private Label val_FocalLength    = null!;
    private Label val_PixelSize      = null!;
    private Label val_PixelScale     = null!;
    private Label val_Fov            = null!;
    private Label val_DetectedStars  = null!;
    private Label val_BrightestStar  = null!;
    private Label val_GaiaStars      = null!;
    private Label val_GaiaSparsified = null!;
    private Label val_PixelQuads     = null!;
    private Label val_GaiaQuads      = null!;
    private Label val_HashPairs      = null!;
    private Label val_WcsMatches     = null!;
    private Label val_WcsCenter      = null!;
    private Label val_WcsCenterPix   = null!;
    private Label val_WcsScale       = null!;
    private Label val_WcsAtImageCtr  = null!;
    private Label val_GridCells      = null!;
    private Label val_GridWinner     = null!;
    private Label val_GridMatches    = null!;
    private Label val_GridAtImageCtr = null!;
    private Label val_Summary        = null!;

    private int _rowParity;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();

        BackColor = Theme.Background;
        ForeColor = Theme.TextPrimary;
        Font      = new Font("Segoe UI", 9.5f);

        gaiaCacheLabel = new Label
        {
            Text = "Gaia cache:",
            Location = new Point(12, 12),
            AutoSize = true,
            ForeColor = Theme.TextPrimary,
        };

        // Gaia-cache row. Mirrors the FITS-file row but the Browse
        // button opens a folder picker and persists the selection.
        gaiaCacheRow = new TableLayoutPanel
        {
            Location = new Point(12, 34),
            Size = new Size(1070, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = Theme.Background,
        };
        gaiaCacheRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,  100));
        gaiaCacheRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));

        gaiaCacheTextBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Input,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 0, 6, 0),
        };
        gaiaCacheRow.Controls.Add(gaiaCacheTextBox, 0, 0);

        gaiaCacheBrowseButton = new Button
        {
            Text = "Browse…",
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Input,
            ForeColor = Theme.TextPrimary,
            Cursor = Cursors.Hand,
            Margin = new Padding(0),
        };
        gaiaCacheBrowseButton.FlatAppearance.BorderColor = Theme.Border;
        gaiaCacheBrowseButton.FlatAppearance.MouseOverBackColor = Theme.Border;
        gaiaCacheBrowseButton.Click += gaiaCacheBrowseButton_Click;
        gaiaCacheRow.Controls.Add(gaiaCacheBrowseButton, 1, 0);

        gaiaCacheFolderDialog = new FolderBrowserDialog
        {
            Description = "Select the folder containing the Gaia cache files (.bif).",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
        };

        inputLabel = new Label
        {
            Text = "FITS file:",
            Location = new Point(12, 72),
            AutoSize = true,
            ForeColor = Theme.TextPrimary,
        };

        // File-selection row: textbox (column 0, stretchy) + Browse button
        // (column 1, fixed width). Dock = Fill in each cell guarantees
        // both controls share a single row height — alignment is automatic.
        fileRow = new TableLayoutPanel
        {
            Location = new Point(12, 94),
            Size = new Size(1070, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = Theme.Background,
        };
        fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,  100));
        fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));

        inputTextBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Input,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 0, 6, 0),
        };
        fileRow.Controls.Add(inputTextBox, 0, 0);

        browseButton = new Button
        {
            Text = "Browse…",
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Input,
            ForeColor = Theme.TextPrimary,
            Cursor = Cursors.Hand,
            Margin = new Padding(0),
        };
        browseButton.FlatAppearance.BorderColor = Theme.Border;
        browseButton.FlatAppearance.MouseOverBackColor = Theme.Border;
        browseButton.Click += browseButton_Click;
        fileRow.Controls.Add(browseButton, 1, 0);

        infoLabel = new Label
        {
            Text = "No file selected.",
            Location = new Point(12, 128),
            Size = new Size(1070, 20),
            AutoEllipsis = true,
            ForeColor = Theme.TextSecondary,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };

        // Two-column key/value panel. BackColor bleeds through the 1-px
        // bottom Margin on each label to draw row separators "for free".
        metricsPanel = new TableLayoutPanel
        {
            Location = new Point(12, 156),
            Size = new Size(1070, 742),
            ColumnCount = 2,
            AutoSize = false,
            AutoScroll = true,
            CellBorderStyle = TableLayoutPanelCellBorderStyle.None,
            BackColor = Theme.Border,
            Padding = new Padding(0),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        };
        metricsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270));
        metricsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        val_Dimensions     = AddMetricRow(metricsPanel, "Dimensions");
        val_Ra             = AddMetricRow(metricsPanel, "RA (deg)");
        val_Dec            = AddMetricRow(metricsPanel, "Dec (deg)");
        val_FocalLength    = AddMetricRow(metricsPanel, "Focal length (mm)");
        val_PixelSize      = AddMetricRow(metricsPanel, "Pixel size (µm)");
        val_PixelScale     = AddMetricRow(metricsPanel, "Pixel scale (″/px)");
        val_Fov            = AddMetricRow(metricsPanel, "Field of view (deg)");
        val_DetectedStars  = AddMetricRow(metricsPanel, "Detected stars");
        val_BrightestStar  = AddMetricRow(metricsPanel, "Brightest star (x, y, flux)");
        val_GaiaStars      = AddMetricRow(metricsPanel, "Gaia stars in 1.2 × FOV");
        val_GaiaSparsified = AddMetricRow(metricsPanel, "After sparsify (0.01°)");
        val_PixelQuads     = AddMetricRow(metricsPanel, "Pixel quads (top 20)");
        val_GaiaQuads      = AddMetricRow(metricsPanel, "Gaia quads (top 30 sparse)");
        val_HashPairs      = AddMetricRow(metricsPanel, "Matching quad-hash pairs");
        val_WcsMatches     = AddMetricRow(metricsPanel, "WCS cross-match (initial / final)");
        val_WcsCenter      = AddMetricRow(metricsPanel, "Solved CRVAL (RA, Dec)");
        val_WcsCenterPix   = AddMetricRow(metricsPanel, "Solved CRPIX (x, y)");
        val_WcsScale       = AddMetricRow(metricsPanel, "Solved pixel scale (″/px)");
        val_WcsAtImageCtr  = AddMetricRow(metricsPanel, "Image-center → (RA, Dec)");
        val_GridCells      = AddMetricRow(metricsPanel, "Grid solve cells (tried / total)");
        val_GridWinner     = AddMetricRow(metricsPanel, "Grid winning hint (RA, Dec)");
        val_GridMatches    = AddMetricRow(metricsPanel, "Grid solve cross-match");
        val_GridAtImageCtr = AddMetricRow(metricsPanel, "Grid → image-center (RA, Dec)");
        val_Summary        = AddMetricRow(metricsPanel, "Result", 70f);

        outputLabel = new Label
        {
            Text = "Log:",
            Location = new Point(12, 908),
            AutoSize = true,
            ForeColor = Theme.TextPrimary,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
        };

        outputTextBox = new TextBox
        {
            Location = new Point(12, 930),
            Size = new Size(1070, 144),
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            ReadOnly = true,
            Font = new Font(FontFamily.GenericMonospace, 9f),
            BackColor = Theme.Panel,
            ForeColor = Theme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        };

        openFileDialog = new OpenFileDialog
        {
            Title = "Select a FITS image",
            Filter = "FITS images (*.fits;*.fit;*.fts)|*.fits;*.fit;*.fts|All files (*.*)|*.*",
            CheckFileExists = true,
        };

        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(1094, 1086);
        MinimumSize = new Size(540, 780);
        Controls.Add(gaiaCacheLabel);
        Controls.Add(gaiaCacheRow);
        Controls.Add(inputLabel);
        Controls.Add(fileRow);
        Controls.Add(infoLabel);
        Controls.Add(metricsPanel);
        Controls.Add(outputLabel);
        Controls.Add(outputTextBox);
        Text = "Bifrost demo";
    }

    /// <summary>
    /// Append one (label, value) row to the panel. Rows alternate background
    /// colour and default to a fixed 28-px height (enough for descenders);
    /// pass a larger value for multi-line summary rows. Returns the value
    /// label so the caller can update it later.
    /// </summary>
    private Label AddMetricRow(TableLayoutPanel panel, string title, float height = 28f)
    {
        int row = panel.RowCount;
        panel.RowCount = row + 1;
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));

        Color rowBg = (_rowParity++ % 2 == 0) ? Theme.RowBgEven : Theme.RowBgOdd;

        var titleLbl = new Label
        {
            Text = title,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 6, 0),
            ForeColor = Theme.TextPrimary,
            BackColor = rowBg,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            Margin = new Padding(0, 0, 0, 1),
        };

        var valueLbl = new Label
        {
            Text = "—",
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 6, 0),
            ForeColor = Theme.TextSecondary,
            BackColor = rowBg,
            Font = new Font("Consolas", 9.5f),
            Margin = new Padding(0, 0, 0, 1),
        };

        panel.Controls.Add(titleLbl, 0, row);
        panel.Controls.Add(valueLbl, 1, row);
        return valueLbl;
    }
}
