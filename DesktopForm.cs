using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Win11Master;

public sealed class DesktopForm : Form
{
    public bool SwitchToConsoleRequested { get; private set; }

    private readonly bool _isAdmin;
    private readonly Panel _topBar;
    private readonly Panel _navBar;
    private readonly Panel _contentHost;
    private readonly Label _statusLabel;

    private readonly List<Button> _navButtons = new();
    private int _activeTab;

    // Вкладка Деинсталлятор (Revo-style)
    private ListView? _appsList;
    private TextBox? _appsSearchBox;
    private readonly List<(string Name, string Publisher, string Version, string UninstallCmd, bool IsUwp, string FullName)> _allApps = new();

    // Вкладка Очистка
    private ListView? _cleanList;
    private ProgressBar? _cleanProgress;
    private Label? _cleanSummary;
    private List<CleanupCategory> _cleanCategories = new();
    private CleanerSettings _cleanSettings = new();

    // Вкладка Автозагрузка
    private ListView? _startupList;

    public DesktopForm(bool isAdmin)
    {
        _isAdmin = isAdmin;

        Text = $"{AppConfig.AppDisplayName} v{AppConfig.CurrentVersion}";
        Size = new Size(1060, 680);
        MinimumSize = new Size(880, 560);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(244, 246, 250);
        Font = new Font("Segoe UI", 9.5f);

        _topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = Color.FromArgb(24, 34, 52),
            Padding = new Padding(16, 10, 16, 10)
        };

        var titleLbl = new Label
        {
            Text = $"{AppConfig.AppDisplayName}  v{AppConfig.CurrentVersion}",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(16, 14)
        };

        var adminBadge = new Label
        {
            Text = isAdmin ? L.T("Администратор", "Administrator") : L.T("Обычный пользователь", "Standard User"),
            ForeColor = isAdmin ? Color.FromArgb(110, 231, 183) : Color.FromArgb(253, 224, 71),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(Width - 320, 19)
        };

        var switchBtn = new Button
        {
            Text = L.T("Консольный вид", "Console Mode"),
            Width = 135,
            Height = 32,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(45, 62, 92),
            ForeColor = Color.White,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(Width - 165, 12),
            Cursor = Cursors.Hand
        };
        switchBtn.FlatAppearance.BorderSize = 0;
        switchBtn.Click += (_, _) =>
        {
            AppConfig.Current.UiDesign = UiDesignMode.Console;
            AppConfig.Save();
            SwitchToConsoleRequested = true;
            Close();
        };

        _topBar.Controls.Add(titleLbl);
        _topBar.Controls.Add(adminBadge);
        _topBar.Controls.Add(switchBtn);

        _navBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = Color.FromArgb(230, 235, 243),
            Padding = new Padding(12, 6, 12, 6)
        };

        string[] tabTitles =
        [
            L.T("Деинсталлятор", "Uninstaller"),
            L.T("Очистка системы", "System Cleaner"),
            L.T("Автозагрузка", "Startup"),
            L.T("Мониторинг (OSD)", "Game Monitor"),
            L.T("Все инструменты", "All Tools"),
            L.T("Настройки", "Settings")
        ];

        int x = 12;
        for (int i = 0; i < tabTitles.Length; i++)
        {
            int idx = i;
            var btn = new Button
            {
                Text = tabTitles[i],
                Location = new Point(x, 6),
                Height = 34,
                Width = 148,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += (_, _) => SelectTab(idx);
            _navBar.Controls.Add(btn);
            _navButtons.Add(btn);
            x += 154;
        }

        var bottomBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 28,
            BackColor = Color.FromArgb(232, 236, 242),
            Padding = new Padding(12, 5, 12, 4)
        };
        _statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            Text = UiHelpers.GetSystemDriveFreeSpace(),
            ForeColor = Color.FromArgb(60, 70, 85),
            Font = new Font("Segoe UI", 8.5f)
        };
        bottomBar.Controls.Add(_statusLabel);

        _contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14)
        };

        Controls.Add(_contentHost);
        Controls.Add(_navBar);
        Controls.Add(_topBar);
        Controls.Add(bottomBar);

        SelectTab(0);
    }

    private Color GetThemeAccent() => AppConfig.Current.Theme switch
    {
        AppTheme.Emerald => Color.FromArgb(16, 145, 95),
        AppTheme.Amber => Color.FromArgb(202, 138, 4),
        AppTheme.Purple => Color.FromArgb(126, 34, 206),
        AppTheme.Crimson => Color.FromArgb(185, 28, 28),
        AppTheme.Monochrome => Color.FromArgb(55, 65, 81),
        _ => Color.FromArgb(2, 132, 199)
    };

    private void SelectTab(int idx)
    {
        _activeTab = idx;
        Color accent = GetThemeAccent();

        for (int i = 0; i < _navButtons.Count; i++)
        {
            bool active = i == idx;
            _navButtons[i].BackColor = active ? accent : Color.FromArgb(215, 222, 234);
            _navButtons[i].ForeColor = active ? Color.White : Color.FromArgb(30, 41, 59);
        }

        _contentHost.Controls.Clear();
        switch (idx)
        {
            case 0: BuildUninstallerTab(); break;
            case 1: BuildCleanerTab(); break;
            case 2: BuildStartupTab(); break;
            case 3: BuildMonitorTab(); break;
            case 4: BuildAllToolsTab(); break;
            case 5: BuildSettingsTab(); break;
        }
    }

    private void BuildUninstallerTab()
    {
        var topPanel = new Panel { Dock = DockStyle.Top, Height = 44 };
        var searchLbl = new Label { Text = L.T("Поиск:", "Search:"), AutoSize = true, Location = new Point(0, 11) };
        _appsSearchBox = new TextBox { Location = new Point(58, 8), Width = 280 };
        _appsSearchBox.TextChanged += (_, _) => FilterInstalledApps();

        var refreshBtn = MakeActionBtn(L.T("Обновить список", "Refresh"), new Point(350, 6), 130, Color.FromArgb(71, 85, 105));
        refreshBtn.Click += (_, _) => LoadInstalledApps();

        var uninstallBtn = MakeActionBtn(L.T("Удалить выбранное", "Uninstall Selected"), new Point(490, 6), 165, Color.FromArgb(220, 38, 38));
        uninstallBtn.Click += (_, _) => UninstallSelectedApp();

        topPanel.Controls.AddRange([searchLbl, _appsSearchBox, refreshBtn, uninstallBtn]);

        _appsList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            BackColor = Color.White
        };
        _appsList.Columns.Add(L.T("Программа", "Program"), 330);
        _appsList.Columns.Add(L.T("Издатель", "Publisher"), 230);
        _appsList.Columns.Add(L.T("Версия", "Version"), 120);
        _appsList.Columns.Add(L.T("Тип", "Type"), 100);

        _contentHost.Controls.Add(_appsList);
        _contentHost.Controls.Add(topPanel);

        LoadInstalledApps();
    }

    private void LoadInstalledApps()
    {
        _allApps.Clear();
        ReadUninstallKey(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall");
        ReadUninstallKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
        ReadUninstallKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall");

        // Также UWP пакеты
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -Command \"Get-AppxPackage | Where-Object { -not $_.NonRemovable -and -not $_.IsFramework } | ForEach-Object { '{0}|{1}' -f $_.Name, $_.PackageFullName }\"")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p is not null)
            {
                string outStr = p.StandardOutput.ReadToEnd();
                p.WaitForExit(8000);
                foreach (string line in outStr.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = line.Trim().Split('|', 2);
                    if (parts.Length == 2)
                        _allApps.Add((parts[0], "Microsoft Store / UWP", "-", "", true, parts[1]));
                }
            }
        }
        catch { }

        FilterInstalledApps();
    }

    private void ReadUninstallKey(RegistryKey root, string subKey)
    {
        try
        {
            using var key = root.OpenSubKey(subKey, false);
            if (key is null) return;
            foreach (string name in key.GetSubKeyNames())
            {
                try
                {
                    using var sub = key.OpenSubKey(name, false);
                    string? disp = sub?.GetValue("DisplayName")?.ToString();
                    string? uninst = sub?.GetValue("UninstallString")?.ToString();
                    if (string.IsNullOrWhiteSpace(disp) || string.IsNullOrWhiteSpace(uninst)) continue;
                    if (sub?.GetValue("SystemComponent") is int sc && sc == 1) continue;

                    string pub = sub?.GetValue("Publisher")?.ToString() ?? "";
                    string ver = sub?.GetValue("DisplayVersion")?.ToString() ?? "";
                    if (!_allApps.Any(a => a.Name.Equals(disp, StringComparison.OrdinalIgnoreCase)))
                        _allApps.Add((disp, pub, ver, uninst, false, name));
                }
                catch { }
            }
        }
        catch { }
    }

    private void FilterInstalledApps()
    {
        if (_appsList is null) return;
        string q = _appsSearchBox?.Text.Trim() ?? "";
        _appsList.BeginUpdate();
        _appsList.Items.Clear();

        foreach (var app in _allApps.OrderBy(a => a.Name))
        {
            if (!string.IsNullOrEmpty(q) &&
                !app.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !app.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;

            var item = new ListViewItem(app.Name) { Tag = app };
            item.SubItems.Add(app.Publisher);
            item.SubItems.Add(app.Version);
            item.SubItems.Add(app.IsUwp ? "UWP" : "Win32");
            _appsList.Items.Add(item);
        }

        _appsList.EndUpdate();
        _statusLabel.Text = L.T($"Программ в списке: {_appsList.Items.Count}", $"Listed apps: {_appsList.Items.Count}") + "  |  " + UiHelpers.GetSystemDriveFreeSpace();
    }

    private void UninstallSelectedApp()
    {
        if (_appsList?.SelectedItems.Count is not > 0) return;
        var app = ((string Name, string Publisher, string Version, string UninstallCmd, bool IsUwp, string FullName))_appsList.SelectedItems[0].Tag!;

        if (MessageBox.Show(
                L.T($"Удалить «{app.Name}»?", $"Uninstall \"{app.Name}\"?"),
                AppConfig.AppDisplayName,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        try
        {
            if (app.IsUwp)
            {
                string safeFull = app.FullName.Replace("'", "''");
                using var p = Process.Start(new ProcessStartInfo("powershell.exe",
                    $"-NoProfile -Command \"Remove-AppxPackage -Package '{safeFull}'\"")
                { UseShellExecute = false, CreateNoWindow = true });
                p?.WaitForExit(15000);
            }
            else
            {
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c {app.UninstallCmd}") { UseShellExecute = true });
            }
            LoadInstalledApps();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, AppConfig.AppDisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void BuildCleanerTab()
    {
        _cleanCategories = CleaningEngine.BuildCategories();
        _cleanSettings = CleaningEngine.LoadSettings(_cleanCategories);

        var topPanel = new Panel { Dock = DockStyle.Top, Height = 44 };
        var analyzeBtn = MakeActionBtn(L.T("Анализ (без удаления)", "Analyze (Dry-Run)"), new Point(0, 6), 175, GetThemeAccent());
        var cleanBtn = MakeActionBtn(L.T("Очистить выбранное", "Clean Selected"), new Point(185, 6), 175, Color.FromArgb(22, 163, 74));

        topPanel.Controls.AddRange([analyzeBtn, cleanBtn]);

        var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 58 };
        _cleanProgress = new ProgressBar { Dock = DockStyle.Top, Height = 20 };
        _cleanSummary = new Label { Dock = DockStyle.Fill, Text = L.T("Выберите категории и нажмите Анализ или Очистить.", "Select categories and click Analyze or Clean."), Padding = new Padding(0, 6, 0, 0) };
        bottomPanel.Controls.Add(_cleanSummary);
        bottomPanel.Controls.Add(_cleanProgress);

        _cleanList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            CheckBoxes = true,
            FullRowSelect = true,
            GridLines = true,
            BackColor = Color.White
        };
        _cleanList.Columns.Add(L.T("Категория", "Category"), 420);
        _cleanList.Columns.Add(L.T("Права", "Rights"), 100);
        _cleanList.Columns.Add(L.T("Результат", "Result"), 220);

        foreach (var cat in _cleanCategories)
        {
            var lvi = new ListViewItem(cat.Name) { Checked = cat.Enabled, Tag = cat };
            lvi.SubItems.Add(cat.RequiresAdmin ? L.T("Админ", "Admin") : L.T("Обычные", "User"));
            lvi.SubItems.Add("-");
            _cleanList.Items.Add(lvi);
        }

        _cleanList.ItemChecked += (_, e) =>
        {
            if (e.Item.Tag is CleanupCategory c) c.Enabled = e.Item.Checked;
        };

        analyzeBtn.Click += (_, _) => RunGuiCleanup(analyzeOnly: true);
        cleanBtn.Click += (_, _) => RunGuiCleanup(analyzeOnly: false);

        _contentHost.Controls.Add(_cleanList);
        _contentHost.Controls.Add(bottomPanel);
        _contentHost.Controls.Add(topPanel);
    }

    private void RunGuiCleanup(bool analyzeOnly)
    {
        if (_cleanList is null || _cleanProgress is null || _cleanSummary is null) return;
        CleaningEngine.SaveSettings(_cleanSettings, _cleanCategories);

        var selected = _cleanCategories.Where(c => c.Enabled).ToList();
        if (selected.Count == 0) return;

        if (!analyzeOnly && MessageBox.Show(
                L.T($"Очистить выбранные категории ({selected.Count})?", $"Clean {selected.Count} selected categories?"),
                AppConfig.AppDisplayName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        _cleanProgress.Maximum = selected.Count;
        _cleanProgress.Value = 0;

        long totalBytes = 0;
        int totalFiles = 0;

        foreach (ListViewItem item in _cleanList.Items)
        {
            if (item.Tag is not CleanupCategory cat || !cat.Enabled) continue;
            var stats = CleaningEngine.ProcessCategory(cat, _cleanSettings, analyzeOnly, _isAdmin);
            long b = analyzeOnly ? stats.BytesFound : stats.BytesFreed;
            int f = analyzeOnly ? stats.FilesFound : stats.FilesDeleted;
            totalBytes += b;
            totalFiles += f;

            item.SubItems[2].Text = !string.IsNullOrEmpty(stats.Note)
                ? stats.Note
                : $"{UiHelpers.FormatBytes(b)} ({f})";
            if (_cleanProgress.Value < _cleanProgress.Maximum) _cleanProgress.Value++;
            Application.DoEvents();
        }

        _cleanSummary.Text = analyzeOnly
            ? L.T($"Найдено к очистке: {UiHelpers.FormatBytes(totalBytes)} ({totalFiles} файлов)", $"Found to clean: {UiHelpers.FormatBytes(totalBytes)} ({totalFiles} files)")
            : L.T($"Освобождено: {UiHelpers.FormatBytes(totalBytes)} (удалено {totalFiles} файлов)", $"Freed: {UiHelpers.FormatBytes(totalBytes)} ({totalFiles} files deleted)");
    }

    private void BuildStartupTab()
    {
        var topPanel = new Panel { Dock = DockStyle.Top, Height = 44 };
        var refreshBtn = MakeActionBtn(L.T("Обновить", "Refresh"), new Point(0, 6), 130, GetThemeAccent());
        var disableBtn = MakeActionBtn(L.T("Отключить (в бэкап)", "Disable (to Backup)"), new Point(140, 6), 175, Color.FromArgb(220, 38, 38));

        topPanel.Controls.AddRange([refreshBtn, disableBtn]);

        _startupList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            BackColor = Color.White
        };
        _startupList.Columns.Add(L.T("Источник", "Source"), 130);
        _startupList.Columns.Add(L.T("Имя", "Name"), 220);
        _startupList.Columns.Add(L.T("Команда / Путь", "Command / Path"), 480);

        void LoadList()
        {
            _startupList.Items.Clear();
            void AddReg(RegistryKey root, string src)
            {
                try
                {
                    using var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false);
                    if (k is null) return;
                    foreach (string n in k.GetValueNames())
                    {
                        var lvi = new ListViewItem(src) { Tag = (root == Registry.LocalMachine, n) };
                        lvi.SubItems.Add(n);
                        lvi.SubItems.Add(k.GetValue(n)?.ToString() ?? "");
                        _startupList.Items.Add(lvi);
                    }
                }
                catch { }
            }
            AddReg(Registry.CurrentUser, "HKCU\\Run");
            AddReg(Registry.LocalMachine, "HKLM\\Run");
        }

        refreshBtn.Click += (_, _) => LoadList();
        disableBtn.Click += (_, _) =>
        {
            if (_startupList.SelectedItems.Count == 0) return;
            var (isMachine, valName) = ((bool, string))_startupList.SelectedItems[0].Tag!;
            if (isMachine && !_isAdmin)
            {
                MessageBox.Show(L.T("Требуются права Администратора!", "Administrator rights required!"), AppConfig.AppDisplayName);
                return;
            }
            try
            {
                var root = isMachine ? Registry.LocalMachine : Registry.CurrentUser;
                using var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                k?.DeleteValue(valName, false);
                LoadList();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        };

        _contentHost.Controls.Add(_startupList);
        _contentHost.Controls.Add(topPanel);
        LoadList();
    }

    private void BuildMonitorTab()
    {
        MonitorConfig.Load();
        var cfg = MonitorConfig.Current;

        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(20) };
        bool running = GameMonitorMenu.IsOverlayRunning;

        var toggleBtn = MakeActionBtn(
            running ? L.T("Остановить OSD-оверлей", "Stop OSD Overlay") : L.T("Запустить OSD-оверлей поверх игр", "Launch In-Game OSD Overlay"),
            new Point(20, 20), 290, running ? Color.FromArgb(220, 38, 38) : Color.FromArgb(22, 163, 74));

        toggleBtn.Click += (_, _) =>
        {
            if (GameMonitorMenu.IsOverlayRunning) GameMonitorMenu.StopOverlay();
            else GameMonitorMenu.StartOverlaySilent();
            SelectTab(3);
        };

        var cbFps = new CheckBox { Text = "FPS & Frametime", Checked = cfg.ShowFps, Location = new Point(20, 75), AutoSize = true };
        var cbGpu = new CheckBox { Text = "GPU Temp / Load / Clock", Checked = cfg.ShowGpuTemp, Location = new Point(20, 105), AutoSize = true };
        var cbVram = new CheckBox { Text = "GPU VRAM", Checked = cfg.ShowGpuVram, Location = new Point(20, 135), AutoSize = true };
        var cbCpu = new CheckBox { Text = "CPU Temp / Load", Checked = cfg.ShowCpuTemp, Location = new Point(20, 165), AutoSize = true };
        var cbRam = new CheckBox { Text = "RAM Usage", Checked = cfg.ShowRam, Location = new Point(20, 195), AutoSize = true };

        var opLbl = new Label { Text = L.T($"Прозрачность фона: {(int)Math.Round(cfg.BackgroundOpacity / 255.0 * 100)}%", $"Background Opacity: {(int)Math.Round(cfg.BackgroundOpacity / 255.0 * 100)}%"), Location = new Point(260, 75), AutoSize = true };
        var opTrack = new TrackBar { Minimum = 0, Maximum = 100, Value = (int)Math.Round(cfg.BackgroundOpacity / 255.0 * 100), Width = 240, Location = new Point(260, 100), TickFrequency = 10 };

        void SaveMonitor()
        {
            cfg.ShowFps = cbFps.Checked;
            cfg.ShowGpuTemp = cbGpu.Checked;
            cfg.ShowGpuLoad = cbGpu.Checked;
            cfg.ShowGpuVram = cbVram.Checked;
            cfg.ShowCpuTemp = cbCpu.Checked;
            cfg.ShowCpuLoad = cbCpu.Checked;
            cfg.ShowRam = cbRam.Checked;
            cfg.BackgroundOpacity = (int)Math.Round(opTrack.Value / 100.0 * 255.0);
            opLbl.Text = L.T($"Прозрачность фона: {opTrack.Value}%", $"Background Opacity: {opTrack.Value}%");
            MonitorConfig.Save();
        }

        cbFps.CheckedChanged += (_, _) => SaveMonitor();
        cbGpu.CheckedChanged += (_, _) => SaveMonitor();
        cbVram.CheckedChanged += (_, _) => SaveMonitor();
        cbCpu.CheckedChanged += (_, _) => SaveMonitor();
        cbRam.CheckedChanged += (_, _) => SaveMonitor();
        opTrack.Scroll += (_, _) => SaveMonitor();

        var hintLbl = new Label
        {
            Text = L.T("Оверлей можно перетаскивать мышкой прямо поверх игры. Горячие клавиши: F10 (скрыть), F11 (сброс FPS), F12 (закрыть).",
                       "You can drag the overlay with the mouse. Hotkeys: F10 (toggle), F11 (reset FPS), F12 (close)."),
            Location = new Point(20, 245),
            AutoSize = true,
            ForeColor = Color.DimGray
        };

        panel.Controls.AddRange([toggleBtn, cbFps, cbGpu, cbVram, cbCpu, cbRam, opLbl, opTrack, hintLbl]);
        _contentHost.Controls.Add(panel);
    }

    private void BuildAllToolsTab()
    {
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.White,
            Padding = new Padding(14)
        };

        void AddToolCard(string title, string desc, Action action)
        {
            var card = new Panel
            {
                Width = 305,
                Height = 105,
                BackColor = Color.FromArgb(248, 250, 252),
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(8)
            };
            var lbl = new Label { Text = title, Font = new Font("Segoe UI", 10f, FontStyle.Bold), Location = new Point(10, 10), Width = 280, Height = 24 };
            var d = new Label { Text = desc, ForeColor = Color.DimGray, Location = new Point(10, 36), Width = 280, Height = 34 };
            var btn = MakeActionBtn(L.T("Открыть", "Open"), new Point(10, 72), 110, GetThemeAccent());
            btn.Height = 26;
            btn.Click += (_, _) => RunConsoleToolFromGui(action);
            card.Controls.AddRange([lbl, d, btn]);
            flow.Controls.Add(card);
        }

        AddToolCard(L.T("Экспресс-диагностика ПК", "PC Express Health Check"), L.T("Диски, ОЗУ, батарея, ошибки System", "Drives, RAM, Battery, System Logs"), () => HealthCheck.Run(_isAdmin));
        AddToolCard(L.T("Антивирусный сканер", "Antivirus Scanner"), L.T("SHA-256 базы, быстрая/полная проверка, карантин", "SHA-256 DB, scan & quarantine"), () => VirusScanner.Run(_isAdmin));
        AddToolCard(L.T("Поиск дубликатов файлов", "Duplicate Files Finder"), L.T("Поиск копий по размеру и SHA-256", "Find duplicate files by SHA-256"), () => DuplicateFinder.Run(_isAdmin));
        AddToolCard(L.T("Умный сортировщик Загрузок", "Smart Downloads Sorter"), L.T("Разбор файлов по типам и датам", "Sort files by type or date"), () => SmartSorter.Run(_isAdmin));
        AddToolCard(L.T("Автоудаление пустых папок", "Empty Folders Cleaner"), L.T("Поиск и очистка пустых каталогов", "Find and delete empty directories"), () => EmptyFolderCleaner.Run(_isAdmin));
        AddToolCard(L.T("Таймер питания ПК", "PC Power Timer"), L.T("Выключение, перезагрузка, сон через N min", "Shutdown, restart, sleep timer"), () => PowerTimer.Run(_isAdmin));
        AddToolCard(L.T("Центр обновлений (winget)", "App Update Center (winget)"), L.T("Обновление и установка программ", "Update and install apps"), () => WingetManager.Run(_isAdmin));
        AddToolCard(L.T("Игровой профиль [Win 11]", "Gaming Profile [Win 11]"), L.T("Game Mode, HAGS, HVCI, Ultimate Power", "Game Mode, HAGS, HVCI, Ultimate Power"), () => Win11GamingPower.Run(_isAdmin));
        AddToolCard(L.T("Песочница и WSL2 [Win 11]", "Sandbox & WSL2 [Win 11]"), L.T("Windows Sandbox и сжатие ext4.vhdx", "Windows Sandbox & VHDX compact"), () => SandboxWslManager.Run(_isAdmin));

        _contentHost.Controls.Add(flow);
    }

    private void RunConsoleToolFromGui(Action action)
    {
        Hide();
        Program.SetConsoleVisible(true);
        try
        {
            action();
        }
        finally
        {
            Program.SetConsoleVisible(false);
            Show();
            Activate();
        }
    }

    private void BuildSettingsTab()
    {
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(20) };
        var cfg = AppConfig.Current;

        var designLbl = new Label { Text = L.T("Дизайн приложения:", "App Design:"), Location = new Point(20, 24), AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
        var toConsoleBtn = MakeActionBtn(L.T("Переключить на Консольный дизайн (CMD)", "Switch to Console Design (CMD)"), new Point(220, 18), 310, GetThemeAccent());
        toConsoleBtn.Click += (_, _) =>
        {
            cfg.UiDesign = UiDesignMode.Console;
            AppConfig.Save();
            SwitchToConsoleRequested = true;
            Close();
        };

        var langLbl = new Label { Text = L.T("Язык / Language:", "Language / Язык:"), Location = new Point(20, 74), AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
        var langBtn = MakeActionBtn(L.IsEnglish ? "English -> Switch to Русский" : "Русский -> Переключить на English", new Point(220, 68), 310, Color.FromArgb(71, 85, 105));
        langBtn.Click += (_, _) =>
        {
            L.Toggle();
            Text = $"{AppConfig.AppDisplayName} v{AppConfig.CurrentVersion}";
            SelectTab(5);
        };

        var themeLbl = new Label { Text = L.T($"Тема акцентов: {cfg.Theme}", $"Accent Theme: {cfg.Theme}"), Location = new Point(20, 124), AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
        var themeBtn = MakeActionBtn(L.T("Сменить цветовую тему", "Cycle Accent Theme"), new Point(220, 118), 310, GetThemeAccent());
        themeBtn.Click += (_, _) =>
        {
            int count = Enum.GetValues<AppTheme>().Length;
            cfg.Theme = (AppTheme)(((int)cfg.Theme + 1) % count);
            AppConfig.Save();
            SelectTab(5);
        };

        var autoUpdCb = new CheckBox
        {
            Text = L.T("Автопроверка обновлений при запуске", "Auto-check updates on startup"),
            Checked = cfg.AutoCheckAppUpdates,
            Location = new Point(20, 175),
            AutoSize = true
        };
        autoUpdCb.CheckedChanged += (_, _) => { cfg.AutoCheckAppUpdates = autoUpdCb.Checked; AppConfig.Save(); };

        var updBtn = MakeActionBtn(L.T("Проверить обновления (приложение и базы)", "Check Updates (App & Virus DB)"), new Point(20, 215), 320, Color.FromArgb(22, 163, 74));
        updBtn.Click += (_, _) => RunConsoleToolFromGui(() => AppUpdater.CheckAllUpdatesMenu(_isAdmin));

        panel.Controls.AddRange([designLbl, toConsoleBtn, langLbl, langBtn, themeLbl, themeBtn, autoUpdCb, updBtn]);
        _contentHost.Controls.Add(panel);
    }

    private static Button MakeActionBtn(string text, Point loc, int width, Color backColor)
    {
        var btn = new Button
        {
            Text = text,
            Location = loc,
            Width = width,
            Height = 32,
            FlatStyle = FlatStyle.Flat,
            BackColor = backColor,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }
}
