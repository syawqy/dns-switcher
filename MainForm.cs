using System.Diagnostics;

namespace DnsSwitcher;

public sealed class MainForm : Form
{
    private static readonly Color BgWindow = Color.FromArgb(18, 22, 29);
    private static readonly Color BgCard = Color.FromArgb(28, 34, 44);
    private static readonly Color BgCardHover = Color.FromArgb(37, 45, 58);
    private static readonly Color BorderSubtle = Color.FromArgb(48, 57, 72);
    private static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
    private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);

    private readonly ComboBox _cboAdapters = new();
    private readonly Button _btnRefresh = new();
    private readonly Label _lblStatusBadge = new();
    private readonly Label _lblCurrentMode = new();
    private readonly Label _lblCurrentDns = new();
    private readonly Label _lblFooterStatus = new();
    private readonly Button _btnFlushDns = new();
    private readonly CheckBox _chkMinimizeToTray = new();
    private readonly Panel _adminBanner = new();

    private readonly Dictionary<string, PresetRowControls> _presetRows = new(StringComparer.OrdinalIgnoreCase);

    private readonly NotifyIcon _notifyIcon = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly ToolStripMenuItem _trayStatusItem = new();
    private readonly Dictionary<string, ToolStripMenuItem> _trayPresetItems = new(StringComparer.OrdinalIgnoreCase);

    private List<AdapterInfo> _adapters = [];
    private Icon? _currentIcon;
    private bool _isBusy;
    private bool _allowRealClose;
    private bool _isRefreshingAdapters;

    private sealed record PresetRowControls(
        Panel Container,
        Panel AccentBar,
        Label TitleLabel,
        Label SubtitleLabel,
        Label CheckLabel,
        DnsPreset Preset);

    public MainForm()
    {
        InitializeWindow();
        BuildLayout();
        BuildTrayIcon();

        Load += (_, _) =>
        {
            RefreshAdapters();
            UpdateStatusIcon(null);
            RefreshStatusUi();
        };

        FormClosing += OnMainFormClosing;
        Resize += OnMainFormResize;
    }

    private void InitializeWindow()
    {
        Text = "DNS Switcher";
        ClientSize = new Size(430, 575);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgWindow;
        ForeColor = TextPrimary;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 1,
            RowCount = 6,
            BackColor = BgWindow
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Header
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Admin banner
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Adapter row
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Current DNS card
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // Presets list
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Footer

        // 1. Header
        var headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 38,
            Margin = new Padding(0, 0, 0, 10)
        };

        var lblTitle = new Label
        {
            Text = "DNS Switcher",
            Font = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = TextPrimary,
            AutoSize = true,
            Location = new Point(0, 4)
        };

        _lblStatusBadge.Text = "Memuat...";
        _lblStatusBadge.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        _lblStatusBadge.ForeColor = TextPrimary;
        _lblStatusBadge.BackColor = BgCard;
        _lblStatusBadge.Padding = new Padding(10, 4, 10, 4);
        _lblStatusBadge.AutoSize = true;
        _lblStatusBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _lblStatusBadge.Location = new Point(headerPanel.Width - 130, 7);
        headerPanel.SizeChanged += (_, _) =>
        {
            _lblStatusBadge.Left = Math.Max(0, headerPanel.Width - _lblStatusBadge.Width);
        };

        headerPanel.Controls.Add(lblTitle);
        headerPanel.Controls.Add(_lblStatusBadge);
        root.Controls.Add(headerPanel, 0, 0);

        // 2. Admin warning banner (hidden when running elevated)
        _adminBanner.Dock = DockStyle.Top;
        _adminBanner.Height = 40;
        _adminBanner.BackColor = Color.FromArgb(69, 39, 25);
        _adminBanner.Margin = new Padding(0, 0, 0, 10);
        _adminBanner.Padding = new Padding(10, 6, 8, 6);
        _adminBanner.Visible = !DnsService.IsAdministrator();

        var lblAdminWarn = new Label
        {
            Text = "Butuh akses Admin untuk ubah DNS",
            ForeColor = Color.FromArgb(253, 186, 116),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point),
            AutoSize = true,
            Location = new Point(10, 11)
        };

        var btnElevate = new Button
        {
            Text = "Jalankan Admin",
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(234, 88, 12),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point),
            Size = new Size(108, 26),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Cursor = Cursors.Hand
        };
        btnElevate.FlatAppearance.BorderSize = 0;
        btnElevate.Location = new Point(_adminBanner.Width - btnElevate.Width - 8, 7);
        btnElevate.Click += (_, _) => RestartAsAdministrator();
        _adminBanner.SizeChanged += (_, _) =>
        {
            btnElevate.Left = _adminBanner.Width - btnElevate.Width - 8;
        };

        _adminBanner.Controls.Add(lblAdminWarn);
        _adminBanner.Controls.Add(btnElevate);
        root.Controls.Add(_adminBanner, 0, 1);

        // 3. Adapter selector
        var adapterContainer = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            RowCount = 2,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        };
        adapterContainer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        adapterContainer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lblAdapter = new Label
        {
            Text = "Network Adapter Aktif",
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };
        adapterContainer.Controls.Add(lblAdapter, 0, 0);
        adapterContainer.SetColumnSpan(lblAdapter, 2);

        _cboAdapters.Dock = DockStyle.Fill;
        _cboAdapters.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboAdapters.BackColor = BgCard;
        _cboAdapters.ForeColor = TextPrimary;
        _cboAdapters.FlatStyle = FlatStyle.Flat;
        _cboAdapters.Margin = new Padding(0, 0, 8, 0);
        _cboAdapters.SelectedIndexChanged += (_, _) =>
        {
            if (!_isRefreshingAdapters)
            {
                RefreshStatusUi();
            }
        };

        _btnRefresh.Text = "Refresh";
        _btnRefresh.FlatStyle = FlatStyle.Flat;
        _btnRefresh.BackColor = BgCard;
        _btnRefresh.ForeColor = TextPrimary;
        _btnRefresh.Size = new Size(76, 28);
        _btnRefresh.Cursor = Cursors.Hand;
        _btnRefresh.FlatAppearance.BorderColor = BorderSubtle;
        _btnRefresh.Click += (_, _) =>
        {
            RefreshAdapters();
            RefreshStatusUi();
            SetFooterStatus("Daftar adapter diperbarui.", false);
        };

        adapterContainer.Controls.Add(_cboAdapters, 0, 1);
        adapterContainer.Controls.Add(_btnRefresh, 1, 1);
        root.Controls.Add(adapterContainer, 0, 2);

        // 4. Current DNS info card
        var statusCard = new Panel
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = BgCard,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0, 0, 0, 12)
        };
        statusCard.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderSubtle);
            e.Graphics.DrawRectangle(pen, 0, 0, statusCard.Width - 1, statusCard.Height - 1);
        };

        _lblCurrentMode.Text = "Mode: -";
        _lblCurrentMode.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
        _lblCurrentMode.ForeColor = TextPrimary;
        _lblCurrentMode.AutoSize = true;
        _lblCurrentMode.Location = new Point(12, 10);

        _lblCurrentDns.Text = "DNS Aktif: -";
        _lblCurrentDns.Font = new Font("Consolas", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
        _lblCurrentDns.ForeColor = TextSecondary;
        _lblCurrentDns.AutoSize = true;
        _lblCurrentDns.Location = new Point(12, 34);

        statusCard.Controls.Add(_lblCurrentMode);
        statusCard.Controls.Add(_lblCurrentDns);
        root.Controls.Add(statusCard, 0, 3);

        // 5. Presets list
        var presetsContainer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Margin = new Padding(0)
        };

        var lblPresets = new Label
        {
            Text = "Pilih DNS Preset (1-Klik Switch)",
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6)
        };
        presetsContainer.Controls.Add(lblPresets);

        foreach (var preset in DnsPreset.All)
        {
            var isPrimaryOption = preset.Id is "auto" or "adguard";
            var row = CreatePresetRow(preset, isPrimaryOption);
            presetsContainer.Controls.Add(row.Container);
            _presetRows[preset.Id] = row;
        }

        presetsContainer.SizeChanged += (_, _) =>
        {
            var width = Math.Max(200, presetsContainer.ClientSize.Width - 4);
            foreach (var row in _presetRows.Values)
            {
                row.Container.Width = width;
            }
        };

        root.Controls.Add(presetsContainer, 0, 4);

        // 6. Footer
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            ColumnCount = 2,
            RowCount = 2,
            AutoSize = true,
            Margin = new Padding(0, 8, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _chkMinimizeToTray.Text = "Tutup ke System Tray";
        _chkMinimizeToTray.Checked = true;
        _chkMinimizeToTray.ForeColor = TextSecondary;
        _chkMinimizeToTray.AutoSize = true;
        _chkMinimizeToTray.Margin = new Padding(0, 4, 0, 0);

        _btnFlushDns.Text = "Flush DNS";
        _btnFlushDns.FlatStyle = FlatStyle.Flat;
        _btnFlushDns.BackColor = BgCard;
        _btnFlushDns.ForeColor = TextPrimary;
        _btnFlushDns.Size = new Size(96, 28);
        _btnFlushDns.Cursor = Cursors.Hand;
        _btnFlushDns.FlatAppearance.BorderColor = BorderSubtle;
        _btnFlushDns.Click += async (_, _) => await HandleFlushDnsAsync();

        _lblFooterStatus.Text = "Siap digunakan.";
        _lblFooterStatus.ForeColor = TextSecondary;
        _lblFooterStatus.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        _lblFooterStatus.AutoSize = true;
        _lblFooterStatus.Margin = new Padding(0, 6, 0, 0);

        footer.Controls.Add(_chkMinimizeToTray, 0, 0);
        footer.Controls.Add(_btnFlushDns, 1, 0);
        footer.Controls.Add(_lblFooterStatus, 0, 1);
        footer.SetColumnSpan(_lblFooterStatus, 2);

        root.Controls.Add(footer, 0, 5);
        Controls.Add(root);
    }

    private PresetRowControls CreatePresetRow(DnsPreset preset, bool isPrimaryOption)
    {
        var height = isPrimaryOption ? 58 : 50;
        var container = new Panel
        {
            Width = 390,
            Height = height,
            BackColor = BgCard,
            Margin = new Padding(0, 0, 0, 7),
            Cursor = Cursors.Hand,
            Tag = preset
        };

        var accentBar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 4,
            BackColor = preset.AccentColor
        };

        var titleLabel = new Label
        {
            Text = preset.Name,
            Font = new Font("Segoe UI", isPrimaryOption ? 10f : 9.5f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = TextPrimary,
            AutoSize = true,
            Location = new Point(14, isPrimaryOption ? 8 : 6),
            Cursor = Cursors.Hand
        };

        var subtitleLabel = new Label
        {
            Text = $"{preset.Subtitle}  ({preset.DisplayServers})",
            Font = new Font("Segoe UI", 8.2f, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = TextSecondary,
            AutoSize = true,
            Location = new Point(14, isPrimaryOption ? 31 : 26),
            Cursor = Cursors.Hand
        };

        var checkLabel = new Label
        {
            Text = string.Empty,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = preset.AccentColor,
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(container.Width - 32, (height - 22) / 2),
            Cursor = Cursors.Hand
        };

        container.SizeChanged += (_, _) =>
        {
            checkLabel.Left = container.Width - 30;
        };

        container.Paint += (_, e) =>
        {
            var isActive = container.Tag is ValueTuple<DnsPreset, bool> state && state.Item2;
            var borderColor = isActive ? preset.AccentColor : BorderSubtle;
            using var pen = new Pen(borderColor, isActive ? 1.5f : 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, container.Width - 1, container.Height - 1);
        };

        void WireEvents(Control ctrl)
        {
            ctrl.MouseEnter += (_, _) =>
            {
                if (!_isBusy)
                {
                    container.BackColor = BgCardHover;
                }
            };
            ctrl.MouseLeave += (_, _) =>
            {
                var clientPos = container.PointToClient(Cursor.Position);
                if (!container.ClientRectangle.Contains(clientPos))
                {
                    container.BackColor = BgCard;
                }
            };
            ctrl.Click += async (_, _) => await HandlePresetClickAsync(preset);
        }

        container.Controls.Add(checkLabel);
        container.Controls.Add(subtitleLabel);
        container.Controls.Add(titleLabel);
        container.Controls.Add(accentBar);

        WireEvents(container);
        WireEvents(accentBar);
        WireEvents(titleLabel);
        WireEvents(subtitleLabel);
        WireEvents(checkLabel);

        return new PresetRowControls(container, accentBar, titleLabel, subtitleLabel, checkLabel, preset);
    }

    private void BuildTrayIcon()
    {
        _trayStatusItem.Enabled = false;
        _trayMenu.Items.Add(_trayStatusItem);
        _trayMenu.Items.Add(new ToolStripSeparator());

        foreach (var preset in DnsPreset.All)
        {
            var item = new ToolStripMenuItem(preset.Name)
            {
                Tag = preset
            };
            item.Click += async (_, _) => await HandlePresetClickAsync(preset);
            _trayMenu.Items.Add(item);
            _trayPresetItems[preset.Id] = item;
        }

        _trayMenu.Items.Add(new ToolStripSeparator());

        var flushItem = new ToolStripMenuItem("Flush DNS Cache");
        flushItem.Click += async (_, _) => await HandleFlushDnsAsync();
        _trayMenu.Items.Add(flushItem);

        var openItem = new ToolStripMenuItem("Buka Window");
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);
        openItem.Click += (_, _) => RestoreFromTray();
        _trayMenu.Items.Add(openItem);

        var exitItem = new ToolStripMenuItem("Keluar");
        exitItem.Click += (_, _) =>
        {
            _allowRealClose = true;
            Close();
        };
        _trayMenu.Items.Add(exitItem);

        _notifyIcon.ContextMenuStrip = _trayMenu;
        _notifyIcon.Text = "DNS Switcher";
        _notifyIcon.Visible = true;
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                if (Visible && WindowState != FormWindowState.Minimized)
                {
                    HideToTray();
                }
                else
                {
                    RestoreFromTray();
                }
            }
        };
    }

    private AdapterInfo? SelectedAdapter => _cboAdapters.SelectedItem as AdapterInfo;

    private void RefreshAdapters()
    {
        _isRefreshingAdapters = true;
        try
        {
            var previousGuid = SelectedAdapter?.Guid;
            _adapters = DnsService.GetActiveAdapters();

            _cboAdapters.BeginUpdate();
            _cboAdapters.Items.Clear();
            foreach (var adapter in _adapters)
            {
                _cboAdapters.Items.Add(adapter);
            }
            _cboAdapters.EndUpdate();

            if (_adapters.Count == 0)
            {
                return;
            }

            var matchIndex = previousGuid is null
                ? -1
                : _adapters.FindIndex(a => string.Equals(a.Guid, previousGuid, StringComparison.OrdinalIgnoreCase));

            if (matchIndex >= 0)
            {
                _cboAdapters.SelectedIndex = matchIndex;
            }
            else
            {
                var firstPhysical = _adapters.FindIndex(a => a.IsPhysical);
                _cboAdapters.SelectedIndex = firstPhysical >= 0 ? firstPhysical : 0;
            }
        }
        finally
        {
            _isRefreshingAdapters = false;
        }
    }

    private void RefreshStatusUi()
    {
        var adapter = SelectedAdapter;
        if (adapter is null)
        {
            _lblStatusBadge.Text = "Tidak ada adapter";
            _lblStatusBadge.BackColor = Color.FromArgb(127, 29, 29);
            _lblCurrentMode.Text = "Mode: Tidak ada koneksi aktif";
            _lblCurrentDns.Text = "DNS Aktif: -";
            _trayStatusItem.Text = "Adapter tidak ditemukan";
            UpdateActivePresetHighlight(null);
            UpdateStatusIcon(null);
            return;
        }

        var status = DnsService.GetDnsStatus(adapter);
        var matchedPreset = DnsPreset.MatchPreset(status);

        if (status.IsAutomatic)
        {
            _lblStatusBadge.Text = "Automatic (DHCP)";
            _lblStatusBadge.BackColor = Color.FromArgb(30, 58, 138);
            _lblCurrentMode.Text = "Mode: Automatic / DHCP (Kosong)";
        }
        else if (matchedPreset is not null)
        {
            _lblStatusBadge.Text = matchedPreset.Name;
            _lblStatusBadge.BackColor = Color.FromArgb(
                Math.Max(20, matchedPreset.AccentColor.R / 2),
                Math.Max(20, matchedPreset.AccentColor.G / 2),
                Math.Max(20, matchedPreset.AccentColor.B / 2));
            _lblCurrentMode.Text = $"Mode: Static ({matchedPreset.Name})";
        }
        else
        {
            _lblStatusBadge.Text = "Custom DNS";
            _lblStatusBadge.BackColor = Color.FromArgb(120, 53, 15);
            _lblCurrentMode.Text = "Mode: Custom Static DNS";
        }

        var dnsText = status.EffectiveIpv4.Length > 0
            ? string.Join(", ", status.EffectiveIpv4)
            : "(Kosong / belum ada IP DNS)";
        _lblCurrentDns.Text = $"DNS Aktif: {dnsText}";

        var shortStatus = matchedPreset?.Name ?? (status.IsAutomatic ? "Automatic (DHCP)" : "Custom DNS");
        _trayStatusItem.Text = $"{adapter.Name}: {shortStatus}";

        var trayTooltip = $"DNS Switcher — {adapter.Name}: {shortStatus}";
        _notifyIcon.Text = trayTooltip.Length > 63 ? trayTooltip[..63] : trayTooltip;

        UpdateActivePresetHighlight(matchedPreset);
        UpdateStatusIcon(matchedPreset);
    }

    private void UpdateActivePresetHighlight(DnsPreset? matchedPreset)
    {
        foreach (var row in _presetRows.Values)
        {
            var isActive = matchedPreset is not null &&
                           string.Equals(row.Preset.Id, matchedPreset.Id, StringComparison.OrdinalIgnoreCase);

            row.Container.Tag = (row.Preset, isActive);
            row.CheckLabel.Text = isActive ? "✓" : string.Empty;
            row.Container.Invalidate();
        }

        foreach (var kvp in _trayPresetItems)
        {
            kvp.Value.Checked = matchedPreset is not null &&
                                string.Equals(kvp.Key, matchedPreset.Id, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void UpdateStatusIcon(DnsPreset? matchedPreset)
    {
        Color iconColor;
        var isShield = false;

        if (matchedPreset is null)
        {
            iconColor = Color.FromArgb(245, 158, 11); // Amber for custom/unknown
        }
        else
        {
            iconColor = matchedPreset.AccentColor;
            isShield = matchedPreset.Id.StartsWith("adguard", StringComparison.OrdinalIgnoreCase);
        }

        var newIcon = TrayIconFactory.CreateStatusIcon(iconColor, isShield);
        var previousIcon = _currentIcon;

        _currentIcon = newIcon;
        Icon = newIcon;
        _notifyIcon.Icon = newIcon;

        previousIcon?.Dispose();
    }

    private async Task HandlePresetClickAsync(DnsPreset preset)
    {
        if (_isBusy)
        {
            return;
        }

        var adapter = SelectedAdapter;
        if (adapter is null)
        {
            SetFooterStatus("Tidak ada network adapter aktif yang dipilih.", true);
            return;
        }

        if (!DnsService.IsAdministrator())
        {
            SetFooterStatus("Harap jalankan sebagai Administrator untuk mengubah DNS.", true);
            return;
        }

        SetBusyState(true, $"Mengubah DNS {adapter.Name} ke {preset.Name}...");
        try
        {
            var (success, message) = await DnsService.ApplyPresetAsync(adapter, preset);
            RefreshStatusUi();
            SetFooterStatus(message, !success);

            if (!Visible && success)
            {
                _notifyIcon.ShowBalloonTip(
                    2000,
                    "DNS Switcher",
                    $"{adapter.Name} -> {preset.Name}",
                    ToolTipIcon.Info);
            }
        }
        catch (Exception ex)
        {
            SetFooterStatus($"Terjadi kesalahan: {ex.Message}", true);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private async Task HandleFlushDnsAsync()
    {
        if (_isBusy)
        {
            return;
        }

        SetBusyState(true, "Membersihkan DNS cache...");
        try
        {
            var (success, message) = await DnsService.FlushDnsAsync();
            SetFooterStatus(message, !success);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private void SetBusyState(bool busy, string? statusText = null)
    {
        _isBusy = busy;
        _cboAdapters.Enabled = !busy;
        _btnRefresh.Enabled = !busy;
        _btnFlushDns.Enabled = !busy;

        foreach (var row in _presetRows.Values)
        {
            row.Container.Enabled = !busy;
        }

        foreach (var item in _trayPresetItems.Values)
        {
            item.Enabled = !busy;
        }

        if (!string.IsNullOrWhiteSpace(statusText))
        {
            SetFooterStatus(statusText, false);
        }
    }

    private void SetFooterStatus(string text, bool isError)
    {
        _lblFooterStatus.Text = text;
        _lblFooterStatus.ForeColor = isError
            ? Color.FromArgb(248, 113, 113)
            : TextSecondary;
    }

    private void OnMainFormResize(object? sender, EventArgs e)
    {
        if (WindowState == FormWindowState.Minimized && _chkMinimizeToTray.Checked)
        {
            HideToTray();
        }
    }

    private void OnMainFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_allowRealClose &&
            e.CloseReason == CloseReason.UserClosing &&
            _chkMinimizeToTray.Checked)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayMenu.Dispose();
        _currentIcon?.Dispose();
        _currentIcon = null;
    }

    private void HideToTray()
    {
        Hide();
        ShowInTaskbar = false;
    }

    private void RestoreFromTray()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = FormWindowState.Normal;
        Activate();
        RefreshAdapters();
        RefreshStatusUi();
    }

    private static void RestartAsAdministrator()
    {
        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            });
            Application.Exit();
        }
        catch
        {
            // User cancelled UAC prompt; keep current window open.
        }
    }
}
