using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayLite
{
    public sealed partial class MainForm : Form, IAnimationPreference
    {
        readonly Settings settings = Settings.Load();
        Recorder recorder;
        string lastAudioSummary;
        bool lastAudioDegraded;
        bool recoveryPending;
        int recoveryFailures;
        DateTime nextRecovery;
        DateTime recoveryHealthySince;
        readonly SelectBox duration = new SelectBox(), fps = new SelectBox(), sound = new SelectBox(), display = new SelectBox();
        readonly NumberBox rate = new NumberBox();
        readonly HotkeyBox hotkey = new HotkeyBox(); readonly Label hotkeyInfo = new ThemeLabel();
        List<MonitorChoice> monitors = new List<MonitorChoice>();
        bool hotkeyRegistered;
        readonly ActionButton update = new ActionButton(); bool updating, monitorRefresh;
        readonly PictureBox appLogo = new PictureBox(); readonly BrandTitle appName = new BrandTitle();
        int updateFlashTicks;
        readonly ToggleSwitch startup = new ToggleSwitch(); readonly Label startupInfo = new ThemeLabel();
        readonly bool startInTray;
        bool startupCanceled;
        readonly System.Threading.CancellationTokenSource updateCancel = new System.Threading.CancellationTokenSource();
        DateTime nextUpdateCheck = DateTime.MinValue;
        bool checkingUpdates, updateDialogOpen, startupChanging, lastBalloonWasUpdate;
        ReleaseInfo availableRelease; Version notifiedVersion;
        readonly TextBox folder = new TextBox();
        readonly ActionButton start = new ActionButton(), save = new ActionButton(), browse = new ActionButton(), openFolder = new ActionButton();
        readonly Panel recordingPage = new Panel(), settingsPage = new Panel();
        readonly ActionButton settingsGear = new ActionButton(), settingsBack = new ActionButton();
        readonly Label pageHeading = new ThemeLabel(); bool settingsOpen;
        readonly Label settingsNote = new ThemeLabel(), videoSummary = new ThemeLabel();
        readonly string appVersion = typeof(MainForm).Assembly.GetName().Version.ToString(3);
        readonly Label state = new ThemeLabel(), stateDetail = new ThemeLabel();
        readonly Label cpuValue = new ThemeLabel(), ramValue = new ThemeLabel(), bufferValue = new ThemeLabel(), diskValue = new ThemeLabel();
        readonly StatusBadge badge = new StatusBadge(); readonly BufferBar progress = new BufferBar();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem traySave = new ToolStripMenuItem(), trayToggle = new ToolStripMenuItem(), trayUpdate = new ToolStripMenuItem();
        readonly Timer timer = new Timer { Interval = 1000 };
        readonly ToolTip tips = new ThemeToolTip();
        Icon[] icons;
        Bitmap brand;
        TrayState trayState = TrayState.Idle;
        bool busy, saving, closing, quitting, released, testing, bufferReady;
        double lastCpu, lastTime;
        string lastReplay;
        readonly Stopwatch clock = Stopwatch.StartNew();

        public MainForm(bool launchInTray = false, bool testMode = false)
        {
            startInTray = launchInTray; testing = testMode; L.SetLanguage(settings.Language); Theme.TranslateText = L.T; Theme.SetPalette(settings.Palette);
            Text = "ReplayLite v" + appVersion; ClientSize = new Size(1136, 644); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Background; ForeColor = Theme.Text; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.None;
            RebuildBranding(); DoubleBuffered = true;
            sidebar.SetBounds(0, 0, 200, 644); sidebar.BackColor = Theme.Background; Controls.Add(sidebar); divider.BackColor = Theme.Border; divider.SetBounds(199, 0, 1, 644); sidebar.Controls.Add(divider);
            appLogo.SetBounds(18, 20, 30, 30); appLogo.SizeMode = PictureBoxSizeMode.Zoom; appLogo.BackColor = Theme.Background; appLogo.AccessibleName = "ReplayLite"; sidebar.Controls.Add(appLogo);
            appName.Text = "ReplayLite"; appName.VersionText = "v" + appVersion; appName.SetBounds(56, 10, 134, 48); appName.Font = new Font("Segoe UI", 13, FontStyle.Bold); appName.BackColor = Theme.Background; appName.ForeColor = Theme.Text; sidebar.Controls.Add(appName);
            NavigationButton(recordButton, "video", L.T("Запись"), 76); NavigationButton(libraryButton, "clapperboard", L.T("Повторы"), 114); NavigationButton(highlightsButton, "mark-kill", L.T("Хайлайты"), 152); NavigationButton(settingsGear, "settings", L.T("Настройки"), 190);
            for (int i = 0; i < 7; i++) { int tab = i; var item = new ActionButton(); StyleButton(item, L.T(SettingsTabs[i]), settingsPage, 131 * SettingsOrder[i], 0, 122, 34, false); item.IconName = SettingsIcons[i]; item.Menu = true; item.Radius = 17; item.Font = new Font("Segoe UI", 9); item.BackColor = Theme.Background; item.AccessibleName = L.T(settingsTitles[i]); Tip(item, L.T(settingsTitles[i])); item.Click += delegate { SelectSettingsTab(tab); }; settingsTabs.Add(item); }
            NavigationButton(update, "download", L.T("Обновления"), 596); update.AccessibleName = L.T("Проверить обновления"); update.Click += async delegate { await OpenUpdates(); };
            BuildSidebarToggle(); AllowDrop = true;
            recordButton.Click += delegate { ShowSettings(false); }; settingsGear.Click += delegate { ShowSettings(true); }; settingsBack.Click += delegate { NavigateBack(); };
            libraryButton.Click += delegate { if (player != null && !highlightsView) ClosePlayer(); else ShowLibrary(); }; highlightsButton.Click += delegate { if (player != null && highlightsView) ClosePlayer(); else ShowLibrary(true); };
            dock.SetBounds(214, 14, 908, 86); dock.BackColor = Theme.Background; Controls.Add(dock); badge.SetBounds(972, 110, 150, 28); badge.BackColor = Theme.Background; Controls.Add(badge);
            StyleButton(settingsBack, "", this, 214, 106, 36, 36, false); settingsBack.Glyph = NavigationGlyph.Back; settingsBack.AccessibleName = L.T("Назад"); settingsBack.Fill = Theme.Background; settingsBack.Radius = 18;
            pageHeading.SetBounds(214, 106, 700, 36); pageHeading.TextAlign = ContentAlignment.MiddleLeft; pageHeading.Font = new Font("Segoe UI", 15, FontStyle.Bold); pageHeading.ForeColor = Theme.Text; pageHeading.BackColor = Theme.Background; pageHeading.AutoEllipsis = true; Controls.Add(pageHeading);
            foreach (var page in new[] { recordingPage, libraryPage, settingsPage }) { page.SetBounds(214, 148, 908, 484); page.BackColor = Theme.Background; page.Visible = page == recordingPage; Controls.Add(page); }

            state.SetBounds(20, 10, 300, 24); state.Font = new Font("Segoe UI", 11, FontStyle.Bold); state.ForeColor = Theme.Text; state.BackColor = Theme.Card; state.AutoEllipsis = true; dock.Controls.Add(state);
            stateDetail.SetBounds(20, 35, 300, 45); stateDetail.Font = new Font("Segoe UI", 8); stateDetail.ForeColor = Theme.Muted; stateDetail.BackColor = Theme.Card; stateDetail.AutoEllipsis = true; dock.Controls.Add(stateDetail);
            bufferValue.SetBounds(336, 20, 158, 24); bufferValue.Font = new Font("Segoe UI", 11, FontStyle.Bold); bufferValue.ForeColor = Theme.Text; bufferValue.BackColor = Theme.Card; dock.Controls.Add(bufferValue); progress.SetBounds(336, 54, 158, 6); dock.Controls.Add(progress);
            StyleButton(markButton, "", dock, 512, 22, 42, 42, false); markButton.Radius = 21; markButton.IconName = "bookmark"; markButton.AccessibleName = L.T("Поставить метку"); markButton.Enabled = false; markButton.Click += delegate { MarkMoment(); };
            StyleButton(start, L.T("Начать запись"), dock, 566, 22, 142, 42, false); start.Radius = 21; start.Fill = Theme.Text; start.ForeColor = Theme.Background; start.Font = new Font("Segoe UI", 9, FontStyle.Bold);
            StyleButton(save, L.T("Сохранить повтор"), dock, 720, 16, 172, 54, true); save.Radius = 18; save.Enabled = false;
            start.Click += async delegate { await Toggle(); }; save.Click += async delegate { await SaveReplay(); };
            BuildHome();

            InitializePreferenceInputs();
            UpdateOptionsSummary(); ShowSettings(false);
            tray.Icon = icons[0]; SetTrayCaption(L.T("ReplayLite — буфер выключен")); tray.Visible = true;
            var menu = new RoundedMenu { Font = Font, ShowImageMargin = true, ImageScalingSize = new Size(Math.Max(16, Font.Height - 2), Math.Max(16, Font.Height - 2)) };
            menu.Items.Add(L.T("Открыть ReplayLite"), menu.AddIcon(MenuGlyph.Open), delegate { Restore(); }); menu.Items.Add(new ToolStripSeparator());
            traySave.Image = menu.AddIcon(MenuGlyph.Save); trayToggle.Image = menu.AddIcon(MenuGlyph.Record);
            traySave.Text = L.T("Сохранить повтор"); traySave.Enabled = false; traySave.Click += async delegate { await SaveReplay(); }; menu.Items.Add(traySave);
            trayToggle.Text = L.T("Включить буфер"); trayToggle.Click += async delegate { await Toggle(); }; menu.Items.Add(trayToggle);
            menu.Items.Add(L.T("Папка повторов"), menu.AddIcon(MenuGlyph.Folder), delegate { OpenFolder(); }); menu.Items.Add(new ToolStripSeparator()); menu.Items.Add(L.T("Выход"), menu.AddIcon(MenuGlyph.Exit), async delegate { await Quit(); }); tray.ContextMenuStrip = menu;
            trayUpdate.Text = L.T("Доступно обновление"); trayUpdate.Image = menu.AddIcon(MenuGlyph.Open); trayUpdate.Visible = false; trayUpdate.Click += async delegate { await OpenUpdates(); }; menu.Items.Insert(1, trayUpdate);
            tray.DoubleClick += delegate { Restore(); };
            tray.BalloonTipClicked += async delegate { if (lastBalloonWasUpdate && availableRelease != null) await OpenUpdates(); };
            menu.Opening += delegate { if (recorder != null && recorder.Running && !busy) UpdateSaveAvailability(recorder.BufferedSeconds); };
            SetState(L.T("Готово к записи"));
            timer.Tick += async delegate { await RefreshState(); }; timer.Start();
            VisibleChanged += delegate { LibraryVisibilityChanged(); if (!Visible) { CancelHotkeyCapture(); StopAnimations(); } else if (recorder != null && recorder.Running && !busy) RefreshBufferMetrics(); };
            Deactivate += delegate { CancelHotkeyCapture(); };
            Resize += delegate { LibraryVisibilityChanged(); if (WindowState == FormWindowState.Minimized) { CancelHotkeyCapture(); StopAnimations(); } };
            FormClosing += async delegate(object sender, FormClosingEventArgs e) { if (quitting) return; if (e.CloseReason == CloseReason.WindowsShutDown) { EndWindowsSession(); return; } e.Cancel = true; if (settings.CloseToTray) Hide(); else await Quit(); };
            ScaleUi(); ApplySidebar(); ApplyTransparency(); LocalizedUi.Attach(this); LocalizedUi.Attach(tray.ContextMenuStrip, this); L.Changed += LanguageChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged += PowerChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch += SessionChanged;
        }

        internal static float ForcedScale;
        void ScaleUi()
        {
            using (var screen = Graphics.FromHwnd(IntPtr.Zero)) uiScale = screen.DpiX / 96f; if (uiScale > 1) { var area = Screen.PrimaryScreen.WorkingArea; uiScale = Math.Max(1, Math.Min(uiScale, Math.Min(area.Width / 1152f, area.Height / 684f))); }
            if (ForcedScale > 0) uiScale = ForcedScale; if (Math.Abs(uiScale - 1) < .01f) { uiScale = 1; return; } var size = ClientSize; Scale(new SizeF(uiScale, uiScale)); ClientSize = new Size((int)Math.Round(size.Width * uiScale), (int)Math.Round(size.Height * uiScale));
        }
        CardPanel Card(Control parent, int x, int y, int width, int height) { var card = new CardPanel(); card.SetBounds(x, y, width, height); parent.Controls.Add(card); return card; }
        Label LabelAt(Control parent, string text, int x, int y, int width, int height, float size, bool bold, Color color)
        { var label = new ThemeLabel { Text = text, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = color, BackColor = parent == this ? Theme.Background : Theme.Card, AutoEllipsis = true }; label.SetBounds(x, y, width, height); parent.Controls.Add(label); return label; }
        void Metric(Control card, Label value, string title, int y)
        { LabelAt(card, title, 18, y + 4, 106, 20, 9, false, Theme.Muted); value.SetBounds(112, y, 90, 26); value.TextAlign = ContentAlignment.MiddleRight; value.Font = new Font("Segoe UI", 11, FontStyle.Bold); value.ForeColor = Theme.Text; value.BackColor = Theme.Card; value.Text = "—"; card.Controls.Add(value); }
        int SelectedSeconds { get { return duration.SelectedIndex == 0 ? 30 : duration.SelectedIndex == 2 ? 300 : duration.SelectedIndex == 3 ? 600 : 120; } }
        static string ClockTime(double seconds) { return TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"m\:ss", System.Globalization.CultureInfo.InvariantCulture); }
        bool SelectedMonitorSupported { get { return display.SelectedIndex >= 0 && display.SelectedIndex < monitors.Count && monitors[display.SelectedIndex].CanEncode(settings.Encoder); } }
        void ShowSettings(bool show)
        {
            if (libraryOpen) CloseLibrary();
            CancelHotkeyCapture(); if (show) CancelRecent();
            CloseSettingsPopups(); settingsOpen = show;
            if (show && advancedOptions == null) BuildAdvancedSettings();
            recordingPage.Visible = !show; settingsPage.Visible = show; libraryPage.Visible = false;
            UpdateNavigation(); if (!show) RefreshRecent();
        }
        void UpdateNavigation()
        {
            var items = new List<ActionButton>(settingsTabs) { recordButton, libraryButton, highlightsButton, settingsGear };
            foreach (var item in items)
            {
                bool active = item == settingsTabs[settingsTab] || item == (libraryOpen ? highlightsView ? highlightsButton : libraryButton : settingsOpen ? settingsGear : recordButton);
                item.Selected = active; item.Fill = active ? Theme.Input : Theme.Background; item.ForeColor = Theme.Text; item.Invalidate();
            }
            settingsBack.Visible = libraryOpen && player != null; RefreshUpdateIndicator(false);
            pageHeading.Text = libraryOpen ? (player != null ? player.Filename : L.T(highlightsView ? "Хайлайты" : "Повторы")) : settingsOpen ? L.T(settingsTitles[settingsTab]) : L.T("Запись");
            int left = settingsBack.Left + (settingsBack.Visible ? settingsBack.Width * 13 / 10 : 0), right = badge.Left - 8; pageHeading.SetBounds(left, pageHeading.Top, right - left, pageHeading.Height);
        }
        void NavigateBack() { if (libraryOpen && player != null) ClosePlayer(); else ShowSettings(false); }
        void UpdateOptionsSummary()
        {
            bool active = recorder != null && recorder.Running;
            var config = recorder != null ? recorder.Config : settings.For(GamePath); bool own = config != settings, shrink = config.Resolution != "native";
            videoSummary.Text = BufferText + " · " + (active ? recorder.AudioSummary : own ? L.T(sound.Items[Array.IndexOf(AudioModes, config.Audio)].ToString()) : sound.Text) + "\n" + (shrink ? config.Resolution + "p · " : "") + ((own ? config.Fps == 60 : fps.SelectedIndex == 1) ? "60" : "30") + L.T(" кадров/с · ") + (own ? config.Mbps : rate.Value) + L.T(" Мбит/с") + (config.WindowOnly ? " · " + L.T("только окно игры") : "") + (own ? " · " + L.T("свои настройки") : "");
            Tip(videoSummary, display.Text + "\n" + videoSummary.Text + (active && recorder.AudioDegraded ? L.T("\nВыбрано: ") + sound.Text + L.T(". Недоступные устройства подключатся автоматически.") : "")); Tip(folder, folder.Text); Tip(openFolder, folder.Text);
            if (recorder == null) bufferValue.Text = "0:00 / " + ClockTime(own ? config.Seconds : SelectedSeconds);
            UpdateHotkeyLabels(); RefreshGamePanel();
        }
        void ReadCaptureOptions()
        {
            settings.Seconds = SelectedSeconds; settings.Fps = fps.SelectedIndex == 1 ? 60 : 30; settings.Mbps = rate.Value;
            settings.Audio = AudioModes[sound.SelectedIndex]; settings.Folder = folder.Text;
            if (display.SelectedIndex >= 0 && display.SelectedIndex < monitors.Count)
            { var monitor = monitors[display.SelectedIndex]; settings.Display = monitor.Output; settings.DisplayAdapter = monitor.Adapter; settings.MonitorId = monitor.Id; settings.Rotation = monitor.Rotation; }
        }
        void CaptureOptionsChanged(object sender, EventArgs e)
        {
            if (advancedSync) return;
            UpdateOptionsSummary(); if (recorder == null && !busy) SetState(L.T("Готово к записи"));
            if (testing || recorder != null || busy || closing || monitorRefresh) return;
            try { ReadCaptureOptions(); settings.Save(); settingsNote.ForeColor = Theme.Muted; settingsNote.Text = ""; }
            catch (Exception error) { settingsNote.ForeColor = Theme.Red; settingsNote.Text = L.T("Не удалось сохранить настройки"); Tip(settingsNote, error.Message); }
        }
        void AddInput(Control parent, Control control, int x, int y, int width, string name)
        {
            control.AccessibleName = name;
            var rangeInput = control as RangeBox; if (rangeInput != null) rangeInput.SetInputName(name);
            var numberInput = control as NumberBox; if (numberInput != null) numberInput.SetInputName(name);
            control.SetBounds(x, y, width, 40); parent.Controls.Add(control);
        }
        void StyleButton(ActionButton button, string text, Control parent, int x, int y, int width, int height, bool accent)
        { button.Text = text; button.SetBounds(x, y, width, height); button.BackColor = parent is CardPanel ? Theme.Card : parent.BackColor; button.Font = new Font("Segoe UI", 10, FontStyle.Bold); button.ForeColor = accent ? Theme.AccentText : Theme.Text; button.Fill = accent ? Theme.Accent : Theme.Input; parent.Controls.Add(button); }
        void StopAnimations() { updateFlashTicks = 0; RefreshUpdateIndicator(false); foreach (var button in AllActionButtons(this)) button.FinishAnimation(); progress.FinishAnimation(); badge.FinishAnimation(); }
        async Task OpenUpdates()
        {
            if (updating || updateDialogOpen || closing || released) return;
            updateDialogOpen = true; Restore();
            try { using (var dialog = new UpdateForm(ApplyUpdate, availableRelease, release => { nextUpdateCheck = DateTime.UtcNow.AddMinutes(5); SetAvailableRelease(release); })) dialog.ShowDialog(this); }
            finally { updateDialogOpen = false; }
            if (updating) await Quit();
        }
        bool UpdateCheckDue(DateTime now)
        { return settings.CheckUpdatesOnStartup && !checkingUpdates && !updateDialogOpen && !updating && !closing && !released && now >= nextUpdateCheck; }
        async Task CheckForUpdates(Func<System.Threading.CancellationToken, Task<ReleaseInfo>> lookup = null)
        {
            if ((testing && lookup == null) || !UpdateCheckDue(DateTime.UtcNow)) return;
            checkingUpdates = true; nextUpdateCheck = DateTime.UtcNow.AddMinutes(5);
            try { var release = await (lookup ?? Updates.Latest)(updateCancel.Token); if (!released && !closing && settings.CheckUpdatesOnStartup) SetAvailableRelease(release); }
            catch (Exception) { /* Automatic checks stay quiet when offline or rate limited. */ }
            finally { checkingUpdates = false; }
        }
        bool SetAvailableRelease(ReleaseInfo release)
        {
            availableRelease = release != null && release.Version > typeof(MainForm).Assembly.GetName().Version ? release : null;
            update.Text = availableRelease == null ? L.T("Обновления") : L.T("Обновить до ") + availableRelease.Version.ToString(3);
            update.AccessibleName = availableRelease == null ? L.T("Проверить обновления") : update.Text; RefreshUpdateIndicator(false); RefreshTrayIcon();
            Tip(update, update.AccessibleName);
            trayUpdate.Visible = availableRelease != null; trayUpdate.Text = update.Text;
            if (availableRelease == null || availableRelease.Version == notifiedVersion) return false;
            notifiedVersion = availableRelease.Version;
            updateFlashTicks = update.Visible && Visible && WindowState != FormWindowState.Minimized && !updateDialogOpen ? 6 : 0; RefreshUpdateIndicator(false);
            if (!testing && !updateDialogOpen) { lastBalloonWasUpdate = true; tray.ShowBalloonTip(5000, L.T("Доступно обновление ReplayLite"), L.T("Версия ") + notifiedVersion.ToString(3) + L.T(". Нажмите, чтобы открыть обновление."), ToolTipIcon.Info); }
            return true;
        }
        void RefreshUpdateIndicator(bool tick)
        {
            if (!update.Visible || !Visible || WindowState == FormWindowState.Minimized || updateDialogOpen || closing || availableRelease == null) updateFlashTicks = 0;
            bool flash = updateFlashTicks > 0 && updateFlashTicks % 2 == 0;
            if (tick && updateFlashTicks > 0) updateFlashTicks--;
            bool attention = availableRelease != null;
            update.Fill = attention ? Theme.Mix(Theme.Background, Theme.Accent, flash ? .32f : .14f) : Theme.Background;
            update.ForeColor = attention ? Theme.Accent : Theme.Muted;
            if (update.AttentionDot != attention) { update.AttentionDot = attention; update.Invalidate(); }
        }
        int ActiveAnimations { get { int count = 0; foreach (var button in AllActionButtons(this)) if (button.Animating) count++; return count + (progress.Animating ? 1 : 0) + (badge.Animating ? 1 : 0); } }
        void SetState(string text, TrayState? explicitState = null)
        {
            var status = explicitState ?? (recorder != null && recorder.Running ? TrayState.Recording : TrayState.Idle);
            state.Text = text.StartsWith(L.T("Сохранено:")) ? L.T("Повтор сохранён") : text;
            stateDetail.Text = text.StartsWith(L.T("Сохранено:")) ? text.Substring(L.T("Сохранено:").Length).Trim() + L.T("\nЗапись продолжается. Новые кадры остаются для следующего повтора.") : status == TrayState.Saving ? L.T("Дождитесь завершения текущего действия.") : status == TrayState.Recording ? L.T("Сохраните последние моменты кнопкой или сочетанием клавиш.\nЗапись продолжится, если скрыть окно в трей.") : status == TrayState.Error ? L.T("Проверьте экран, звук и папку сохранения.\nЗатем повторите запуск.") : L.T("Включите запись до игры или нужного события.\nСохранить можно уже записанный фрагмент из буфера.");
            if (waitGame && recorder == null && status == TrayState.Idle) stateDetail.Text = L.T("Запись начнётся сама, когда откроется окно игры.");
            if (recorder != null && recorder.WindowLost) stateDetail.Text = L.T("Последний повтор можно сохранить ещё минуту.");
            if (text == L.T("Накапливаем первые кадры…")) stateDetail.Text = L.T("Запись началась. Через несколько секунд\nпоявится возможность сохранить первый повтор.");
            if (status == TrayState.Recording && recorder != null && recorder.AudioDegraded && !text.StartsWith(L.T("Сохранено:"))) stateDetail.Text = L.T("Звук: ") + recorder.AudioSummary + L.T(". Запись продолжается.\nНедоступные устройства подключатся автоматически.");
            if (status == TrayState.Idle && !SelectedMonitorSupported)
            { state.Text = L.T("Выберите экран для записи"); stateDetail.Text = L.T("Видеокарта этого экрана не поддерживается.\nВ разделе «Видео» можно выбрать кодировщик «Процессор»."); }
            badge.Set(status == TrayState.Recording ? L.T("Идёт запись") : status == TrayState.Saving ? L.T("Подождите…") : status == TrayState.Error ? L.T("Ошибка") : L.T("Не записывает"), status == TrayState.Recording ? Theme.Accent : status == TrayState.Saving ? Theme.Blue : status == TrayState.Error ? Theme.Red : Theme.Muted);
            if (trayState != status) { trayState = status; RefreshTrayIcon(); }
            var tooltip = "ReplayLite — " + text; SetTrayCaption(tooltip);
            SyncActions();
        }
        void SyncActions()
        {
            bool active = recorder != null && (recorder.Running || recoveryPending || recorder.WindowLost);
            start.Enabled = !busy && !closing && (active || SelectedMonitorSupported); start.Text = active ? L.T("Остановить запись") : waitGame ? L.T("Не ждать игру") : L.T("Начать запись");
            start.Fill = active ? Theme.Mix(Theme.Card, Theme.Red, .16f) : Theme.Input; start.ForeColor = active ? Theme.Red : Theme.Text;
            UpdateSaveAvailability(bufferReady ? 1 : 0);
            trayToggle.Enabled = start.Enabled; trayToggle.Text = start.Text;
            hotkey.Enabled = !busy && !closing;
            update.Enabled = !busy && !saving && !closing && !updating;
            trayUpdate.Enabled = update.Enabled;
            RefreshUpdateIndicator(false);
            UpdateHotkeyLabels(); RefreshGamePanel();
        }
        void UpdateSaveAvailability(double seconds)
        { bufferReady = seconds > 0; save.Enabled = recorder != null && recorder.CanSave && bufferReady && !recoveryPending && !busy && !saving && !closing; traySave.Enabled = save.Enabled; markButton.Enabled = recorder != null && recorder.Running && !recoveryPending && !busy && !closing; }
        void Restore() { Show(); WindowState = FormWindowState.Normal; Activate(); if (!testing && UpdateCheckDue(DateTime.UtcNow)) { var pending = CheckForUpdates(); } }
        void OpenFolder() { Directory.CreateDirectory(settings.Folder); Process.Start("explorer.exe", Recorder.Quote(settings.Folder)); }
        void Inputs(bool enabled) { foreach (var control in new Control[] { duration, fps, sound, rate, display, browse }) control.Enabled = enabled; AdvancedInputs(enabled); settingsNote.ForeColor = Theme.Muted; settingsNote.Text = enabled ? "" : L.T("Для изменения остановите запись"); }
        void RefreshMonitors()
        {
            string previous = recorder != null && !string.IsNullOrEmpty(recorder.Config.MonitorId) ? recorder.Config.MonitorId : display.SelectedIndex >= 0 && display.SelectedIndex < monitors.Count ? monitors[display.SelectedIndex].Id : settings.MonitorId;
            display.ClosePopup(); monitors = MonitorCatalog.Enumerate(); display.Items.Clear();
            foreach (var monitor in monitors) display.Items.Add(monitor);
            if (monitors.Count == 0) { display.Items.Add(L.T("Мониторы не обнаружены")); display.SelectedIndex = 0; return; }
            int selected = monitors.FindIndex(m => !string.IsNullOrEmpty(previous) && m.Id == previous);
            if (selected < 0) selected = monitors.FindIndex(m => m.CanEncode(settings.Encoder) && m.Adapter == settings.DisplayAdapter && m.Output == settings.Display);
            if (selected < 0) selected = monitors.FindIndex(m => m.CanEncode(settings.Encoder));
            display.SelectedIndex = selected < 0 ? 0 : selected;
        }
        void UpdateHotkeyLabels()
        { string key = settings.Hotkey.ToString(); string length = BufferText; save.Detail = length + " · " + key; save.AccessibleName = L.T("Сохранить последние ") + length + ", " + key; save.Invalidate(); traySave.Text = L.T("Сохранить повтор   ") + key; Tip(save, L.T("Сохранить уже записанный фрагмент. Длительность: ") + duration.Text + L.T(". Горячая клавиша: ") + key); }
        void RegisterConfiguredHotkey()
        {
            if (released || !IsHandleCreated) return;
            if (hotkeyRegistered) Native.UnregisterHotKey(Handle, 1);
            hotkeyRegistered = Native.RegisterHotKey(Handle, 1, 0x4000 | settings.Hotkey.Modifiers, (uint)settings.Hotkey.Key);
            hotkey.Binding = settings.Hotkey; hotkey.Error = !hotkeyRegistered; hotkey.Invalidate();
            hotkeyInfo.ForeColor = hotkeyRegistered ? Theme.Muted : Theme.Red;
            hotkeyInfo.Text = hotkeyRegistered ? "" : L.T("Сочетание занято другой программой.\nВыберите другое или сохраните повтор кнопкой.");
            UpdateHotkeyLabels(); RegisterMarkHotkey();
        }
        bool TryChangeHotkey(KeyBinding binding)
        {
            if (!binding.Valid) { hotkey.Error = true; hotkey.Invalidate(); hotkeyInfo.ForeColor = Theme.Red; hotkeyInfo.Text = L.T("Выбери обычную клавишу или сочетание. F12 зарезервирована Windows; Ctrl/Alt/Shift/Win отдельно не назначаются."); return false; }
            if (binding.Same(settings.MarkHotkey)) { hotkey.Error = true; hotkey.Invalidate(); hotkeyInfo.ForeColor = Theme.Red; hotkeyInfo.Text = L.T("Эта комбинация уже ставит метку. Выбери другую."); return false; }
            var previous = settings.Hotkey;
            if (hotkeyRegistered) Native.UnregisterHotKey(Handle, 1);
            hotkeyRegistered = false;
            if (!Native.RegisterHotKey(Handle, 1, 0x4000 | binding.Modifiers, (uint)binding.Key))
            { RegisterConfiguredHotkey(); hotkey.Error = true; hotkey.Invalidate(); hotkeyInfo.ForeColor = Theme.Red; hotkeyInfo.Text = L.T("Эта комбинация занята. Выбери другую. Прежняя настройка сохранена."); return false; }
            try { settings.Hotkey = binding; settings.Save(); }
            catch (Exception e) { Native.UnregisterHotKey(Handle, 1); settings.Hotkey = previous; RegisterConfiguredHotkey(); hotkeyInfo.ForeColor = Theme.Red; hotkeyInfo.Text = L.T("Не удалось сохранить: ") + e.Message; return false; }
            hotkeyRegistered = true; hotkey.Binding = binding; hotkeyInfo.ForeColor = Theme.Muted; hotkeyInfo.Text = ""; UpdateHotkeyLabels(); return true;
        }
        async Task Toggle(bool background = false)
        {
            if (Native.SessionEnding) return;
            if (!background) startupCanceled = true;
            if (busy || closing) return;
            if (!background) { gameStarted = false; handledGame = games == null ? 0 : games.WatchedPid; }
            busy = true; SyncActions(); Exception error = null;
            try
            {
                if (recorder == null && waitGame && !background) { waitGame = false; SetState(L.T("Готово к записи")); }
                else if (recorder != null) { SetState(L.T(recorder.Config.Whole ? "Сохраняем полную запись…" : "Останавливаем запись…"), TrayState.Saving); await StopRecorder(); SetState(L.T("Запись остановлена")); }
                else
                {
                    var config = settings.For(GamePath); IntPtr window = config.WindowOnly && game != null ? GameWindows.Find(game.Pid) : IntPtr.Zero;
                    if (!Path.IsPathRooted(folder.Text)) throw new ArgumentException(L.T("Укажи абсолютный путь папки повторов."));
                    var selectedMonitor = display.SelectedIndex >= 0 && display.SelectedIndex < monitors.Count ? monitors[display.SelectedIndex] : null;
                    if (selectedMonitor == null || !selectedMonitor.CanEncode(settings.Encoder)) throw new InvalidOperationException(L.T("Выберите монитор на видеокарте NVIDIA, AMD или Intel либо кодировщик «Процессор · x264»."));
                    ReadCaptureOptions(); settings.Save(); config = settings.For(GamePath);
                    if (config.WindowOnly && window == IntPtr.Zero) { waitGame = true; busy = false; SetState(L.T("Ждём игру")); return; }
                    waitGame = false; appliedKey = RecordingKey(); Inputs(false); SetState(L.T("Запускаем запись…"), TrayState.Saving);
                    bufferReady = false; recorder = new Recorder(config) { Game = currentGame, Window = window }; await recorder.StartAsync(); lastCpu = Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds + recorder.CpuSeconds; lastTime = clock.Elapsed.TotalSeconds; RefreshBufferMetrics(); SetState(bufferReady ? L.T("Идёт фоновая запись") : L.T("Накапливаем первые кадры…"), TrayState.Recording); UpdateOptionsSummary();
                }
            }
            catch (Exception e) { error = e; }
            if (error is OperationCanceledException && recorder != null && !closing)
            { if (Native.SessionEnding) recoveryPending = true; else ScheduleRecovery(); error = null; }
            if (error != null && Native.SessionEnding) { recoveryPending = recorder != null; error = null; }
            if (error != null)
            {
                if (recorder != null && CaptureRecovery.ShouldRetry(error))
                { ScheduleRecovery(); error = null; }
            }
            if (error != null)
            {
                waitGame = false; try { if (recorder != null) await StopRecorder(); }
                catch (Exception cleanupError) { error = new InvalidOperationException(error.Message + "\n" + cleanupError.Message, error); }
                SetState(L.T("Не удалось начать запись"), TrayState.Error); stateDetail.Text = error.Message;
            }
            busy = false; SyncActions();
            if (error != null && !background) ShowError(error.Message);
        }
        internal async Task StartInBackgroundAsync(bool startCapture = true)
        {
            if (Native.SessionEnding) return;
            var handle = Handle; RegisterConfiguredHotkey();
            if (!startCapture) StartGameWatcher();
            if (startCapture)
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    if (attempt > 0)
                    {
                        try { await Task.Delay(3000, updateCancel.Token); } catch (OperationCanceledException) { return; }
                    }
                    if (closing || released || Native.SessionEnding || startupCanceled || recorder != null || busy) return;
                    monitorRefresh = true;
                    try { RefreshMonitors(); UpdateOptionsSummary(); }
                    finally { monitorRefresh = false; }
                    await Toggle(true);
                    if (waitGame || (recorder != null && recorder.Running)) break;
                }
                if (!closing && !released && recorder == null && !waitGame && !testing)
                { lastBalloonWasUpdate = false; tray.ShowBalloonTip(5000, L.T("Не удалось включить буфер ReplayLite"), L.T("Откройте ReplayLite из трея и проверьте экран, звук и папку записи."), ToolTipIcon.Warning); }
            }
            StartGameWatcher();
            if (!testing && !closing && !released && settings.CheckUpdatesOnStartup) await CheckForUpdates();
        }
        async Task StopRecorder()
        {
            var current = recorder; if (current == null) return; save.Enabled = traySave.Enabled = false;
            recoveryPending = false; recoveryFailures = 0; recoveryHealthySince = DateTime.MinValue;
            try { await current.StopAsync(); }
            finally
            {
                FinishWhole(current); current.Dispose(); recorder = null; appliedKey = null; windowLostShown = false; Inputs(true); lastAudioSummary = null;
                series.Clear(); gameStarted = false; bufferReady = false; progress.Value = 0; bufferValue.Text = "0:00 / " + ClockTime(SelectedSeconds); diskValue.Text = L.T("0 МБ"); cpuValue.Text = ramValue.Text = "—"; UpdateOptionsSummary();
            }
        }
        async Task SaveReplay(bool automatic = false)
        {
            if (Native.SessionEnding) return;
            if (recorder == null || busy || saving || closing) return;
            if (recoveryPending || !recorder.CanSave) return;
            if (recorder.NeedsRecovery) { ScheduleRecovery(); return; }
            if (recorder.BufferedSeconds <= 0) { UpdateSaveAvailability(0); SetState(L.T("Накапливаем первые кадры…"), TrayState.Recording); return; }
            saving = true; string game = recorder.Game; SetState(L.T("Сохраняю повтор…"), TrayState.Saving);
            try { var current = recorder; var output = await current.SaveAsync(); lastReplay = output; if (!testing) RegisterClip(output, game, current.SavedKills); PublishClip(output, game, current.SavedKills, false); RefreshBufferMetrics(); progress.FinishAnimation(); SetState(L.T("Сохранено: ") + Path.GetFileName(output)); if (!testing) { if (settings.SaveNotification) { lastBalloonWasUpdate = false; tray.ShowBalloonTip(3000, L.T("Повтор сохранён"), output, ToolTipIcon.Info); } if (settings.SaveSound) { var feedback = SaveFeedback.PlayAsync(settings.FeedbackTone, settings.FeedbackVolume); } } }
            catch (Exception e) { if (!automatic) ShowError(e.Message); SetState(L.T("Ошибка сохранения"), TrayState.Error); }
            finally { saving = false; series.Clear(); SyncActions(); }
        }
        async Task RefreshState()
        {
            if (Native.SessionEnding) return;
            RefreshUpdateIndicator(true);
            if (DateTime.UtcNow >= gameStopAt) await FinishGame();
            if (!testing && UpdateCheckDue(DateTime.UtcNow)) { var pending = CheckForUpdates(); }
            if (await FollowGameWindow()) return;
            if (recorder == null || busy || closing) return;
            if (recoveryPending)
            { if (!saving && DateTime.UtcNow >= nextRecovery) await TryRecoverCapture(); return; }
            if (recorder.Failure != null || recorder.NeedsRecovery || !recorder.Running)
            {
                busy = true; string message = recorder.Failure ?? (L.T("Запись остановлена.\n") + recorder.ErrorLog);
                if (recorder.NeedsRecovery || CaptureRecovery.IsTransient(message + recorder.ErrorLog))
                { busy = false; ScheduleRecovery(); if (!saving && DateTime.UtcNow >= nextRecovery) await TryRecoverCapture(); return; }
                try { await StopRecorder(); }
                catch (Exception error) { message += "\n" + error.Message; }
                finally { busy = false; SetState(L.T("Захват остановлен"), TrayState.Error); SyncActions(); }
                ShowError(message); return;
            }
            if (DateTime.UtcNow >= series.SaveAt && !saving) { series.Clear(); await SaveReplay(true); if (recorder == null || closing || released) return; }
            // Health monitoring stays active in the tray; hidden UI skips metrics and all painting.
            try { await recorder.CheckImageHealthAsync(updateCancel.Token); }
            catch (OperationCanceledException) { return; }
            if (recorder == null || closing || released) return;
            if (!Visible || WindowState == FormWindowState.Minimized || windowMoving) return;
            try
            {
                var process = Process.GetCurrentProcess(); process.Refresh(); double total = process.TotalProcessorTime.TotalSeconds + recorder.CpuSeconds, now = clock.Elapsed.TotalSeconds;
                double cpu = Math.Max(0, (total - lastCpu) / Math.Max(.01, now - lastTime) / Environment.ProcessorCount * 100); lastCpu = total; lastTime = now;
                cpuValue.Text = cpu.ToString("0.0") + "%"; ramValue.Text = ((process.WorkingSet64 + recorder.Memory) / 1048576.0).ToString("0") + L.T(" МБ");
                RefreshBufferMetrics();
            }
            catch (Exception e) { SetState(L.T("Ошибка состояния"), TrayState.Error); stateDetail.Text = e.Message; }
        }
        void ScheduleRecovery()
        {
            if (recorder == null || closing || released || Native.SessionEnding || recoveryPending) return;
            var now = DateTime.UtcNow; bool unstable = recoveryHealthySince != DateTime.MinValue && now - recoveryHealthySince < TimeSpan.FromSeconds(30);
            if (unstable) recoveryFailures = Math.Min(30, recoveryFailures + 1); else recoveryFailures = 0;
            recoveryPending = true; nextRecovery = now.AddSeconds(unstable ? CaptureRecovery.RetrySeconds(recoveryFailures) : 0);
            SetState(L.T("Ожидаем доступ к экрану…"), TrayState.Saving);
            stateDetail.Text = L.T("Перезапускаем захват; при необходимости используем резервный способ.\nЗапись можно остановить обычной кнопкой.");
            UpdateSaveAvailability(0); SyncActions();
        }
        async Task TryRecoverCapture()
        {
            if (recorder == null || busy || saving || closing || Native.SessionEnding || !recoveryPending) return;
            busy = true; SyncActions(); Exception fatal = null;
            try
            {
                await recorder.RecoverAsync(updateCancel.Token);
                if (!closing && !released)
                {
                    recoveryPending = false; recoveryHealthySince = DateTime.UtcNow;
                    monitorRefresh = true;
                    try { RefreshMonitors(); UpdateOptionsSummary(); } finally { monitorRefresh = false; }
                    lastCpu = Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds + recorder.CpuSeconds; lastTime = clock.Elapsed.TotalSeconds;
                    SetState(L.T("Запись восстановлена"), TrayState.Recording); RefreshBufferMetrics();
                    if (recorder.CaptureNote != null) stateDetail.Text = recorder.CaptureNote;
                    if (recorder.BufferResetOnRecovery) stateDetail.Text = L.T("Видеобуфер начат заново после восстановления захвата.\nНовые кадры уже записываются.");
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (CaptureRecovery.ShouldRetry(error))
                {
                    recoveryFailures++; nextRecovery = DateTime.UtcNow.AddSeconds(CaptureRecovery.RetrySeconds(recoveryFailures));
                    if (!closing && !released) { SetState(L.T("Ожидаем доступ к экрану…"), TrayState.Saving); stateDetail.Text = L.T("Повторим запуск автоматически.\nПока экран недоступен, новые кадры не записываются."); }
                }
                else fatal = error;
            }
            if (fatal != null)
            {
                try { await StopRecorder(); } catch (Exception) { }
                SetState(L.T("Не удалось восстановить запись"), TrayState.Error);
            }
            busy = false; SyncActions();
            if (fatal != null && !closing && !released) ShowError(fatal.Message);
        }
        void RefreshBufferMetrics()
        {
            if (recorder == null) return;
            string currentAudio = recorder.AudioSummary; bool degraded = recorder.AudioDegraded;
            if (currentAudio != lastAudioSummary || degraded != lastAudioDegraded)
            { lastAudioSummary = currentAudio; lastAudioDegraded = degraded; UpdateOptionsSummary(); if (trayState == TrayState.Recording && !saving) SetState(state.Text, TrayState.Recording); }
            double seconds = recorder.BufferedSeconds;
            bufferValue.Text = ClockTime(seconds) + " / " + ClockTime(recorder.Config.Seconds); diskValue.Text = (recorder.DiskBytes / 1048576.0).ToString("0") + L.T(" МБ"); progress.Value = (float)(seconds / recorder.Config.Seconds); UpdateSaveAvailability(seconds); RefreshMarkCount();
            if (bufferReady && state.Text == L.T("Накапливаем первые кадры…")) SetState(L.T("Идёт фоновая запись"), TrayState.Recording);
        }
        void PowerChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        { if (e.Mode == Microsoft.Win32.PowerModes.Resume && !IsDisposed && IsHandleCreated) BeginInvoke(new Action(delegate { if (recorder != null) ScheduleRecovery(); })); }
        void SessionChanged(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
        { if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock && IsHandleCreated && !released) BeginInvoke(new Action(delegate { ScheduleRecovery(); if (recoveryPending) nextRecovery = DateTime.UtcNow; })); }
        void ShowError(string message) { if (closing || released || Native.SessionEnding) return; if (testing) throw new InvalidOperationException(message); Restore(); MessageBox.Show(this, message, "ReplayLite", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        void EndWindowsSession()
        {
            if (released) return;
            Native.SetSessionEnding(true); closing = quitting = startupCanceled = true;
            recoveryPending = false; updateCancel.Cancel(); timer.Stop(); StopAnimations();
            // No asynchronous close or new process: Windows may terminate us after WM_ENDSESSION returns.
            Native.StopChildrenForShutdown();
            ReleaseUi();
        }
        async Task Quit()
        {
            if (closing) return; closing = true; updateCancel.Cancel(); timer.Stop(); StopAnimations(); SyncActions();
            CancelImport(); await importing; while (busy) await Task.Delay(100);
            if (recorder != null) await StopRecorder();
            Native.UnregisterHotKey(Handle, 1); Native.UnregisterHotKey(Handle, 2); quitting = true; ReleaseUi(); Close();
        }
        async Task ApplyUpdate(string stage)
        {
            if (busy || saving || closing) throw new InvalidOperationException(L.T("Дождись завершения текущей операции и повтори обновление."));
            updating = true; busy = true; SyncActions();
            try
            {
                string helperFolder = Path.Combine(Path.GetTempPath(), "ReplayLite-helper-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(helperFolder);
                string helper = Path.Combine(helperFolder, "UpdateHelper.exe"); File.Copy(Path.Combine(stage, "UpdateHelper.exe"), helper);
                if (recorder != null) await StopRecorder(); settings.Save();
                Process.Start(new ProcessStartInfo(helper, Process.GetCurrentProcess().Id + " " + Recorder.Quote(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')) + " " + Recorder.Quote(stage)) { UseShellExecute = false, CreateNoWindow = true });
            }
            catch { updating = false; throw; }
            finally { busy = false; if (!released) SyncActions(); }
        }
        async Task RefreshDisplayAsync()
        {
            if (Native.SessionEnding) return;
            if (monitorRefresh) return; monitorRefresh = true;
            try { while (busy && !closing && !released && !Native.SessionEnding) await Task.Delay(100); if (released || closing || Native.SessionEnding) return; RefreshMonitors(); UpdateOptionsSummary(); if (recorder != null) ScheduleRecovery(); }
            finally { monitorRefresh = false; }
        }
        void ReleaseUi()
        {
            if (released) return; released = true; if (games != null) { games.Dispose(); games = null; } if (highlightSource != null) { highlightSource.Dispose(); highlightSource = null; } if (remote != null) { remote.Dispose(); remote = null; } if (extraMenu != null) { extraMenu.Dispose(); extraMenu = null; } DisposeLibrary(); L.Changed -= LanguageChanged; updateCancel.Cancel(); updateCancel.Dispose(); timer.Stop(); timer.Dispose(); StopAnimations();
            Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch -= SessionChanged;
            if (IsHandleCreated) { Native.UnregisterHotKey(Handle, 1); Native.UnregisterHotKey(Handle, 2); }
            foreach (var input in new Control[] { duration, fps, sound, display, rate, hotkey, markHotkey, folder, startup, startupInfo, hotkeyInfo, markInfo }) if (input.Parent == null) input.Dispose();
            tray.Visible = false; var menu = tray.ContextMenuStrip; tray.Dispose(); if (menu != null) menu.Dispose(); tips.Dispose();
            Icon = null; if (taskbarIcon != null) taskbarIcon.Dispose(); foreach (var icon in icons) icon.Dispose(); brand.Dispose();
        }
        protected override void Dispose(bool disposing) { if (disposing) ReleaseUi(); base.Dispose(disposing); }
        protected override async void OnShown(EventArgs e)
        { base.OnShown(e); RegisterConfiguredHotkey(); StartGameWatcher(); if (!testing && !startInTray && settings.CheckUpdatesOnStartup) await CheckForUpdates(); }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0011)
            { Native.SetSessionEnding(true); message.Result = new IntPtr(1); return; }
            if (message.Msg == 0x0016)
            {
                if (message.WParam != IntPtr.Zero) EndWindowsSession();
                else { Native.SetSessionEnding(false); if (recorder != null) ScheduleRecovery(); }
                message.Result = IntPtr.Zero; return;
            }
            if (message.Msg == 0x0312 && message.WParam.ToInt32() == 1) { if (!hotkey.IsCapturing && !markHotkey.IsCapturing) { var pending = SaveReplay(); } return; }
            if (message.Msg == 0x0312 && message.WParam.ToInt32() == 2) { if (!hotkey.IsCapturing && !markHotkey.IsCapturing) MarkMoment(); return; }
            if (message.Msg == 0x007e && IsHandleCreated && !released) BeginInvoke(new Action(async delegate { await RefreshDisplayAsync(); }));
            if (HandleWindowMotion(ref message)) return;
            base.WndProc(ref message);
        }
        internal void VerifyControls()
        { if (duration.SelectedIndex < 0 || fps.SelectedIndex < 0 || sound.SelectedIndex < 0) throw new InvalidOperationException("A default selection was lost."); }
        internal void PreviewForDocs() { testing = true; folder.Text = Settings.Portable ? @"Replays\" : @"%USERPROFILE%\Videos\ReplayLite"; }
        internal void PreviewSettingsForDocs() { PreviewForDocs(); ShowSettings(true); }
        async Task WaitForAnimationsAsync()
        {
            var timeout = Stopwatch.StartNew(); long settledSince = -1;
            while (timeout.ElapsedMilliseconds < 3000)
            {
                if (ActiveAnimations == 0)
                {
                    if (settledSince < 0) settledSince = timeout.ElapsedMilliseconds;
                    if (timeout.ElapsedMilliseconds - settledSince >= 100) return;
                }
                else settledSince = -1;
                await Task.Delay(25);
            }
            throw new TimeoutException("UI animations did not settle within 3 seconds.");
        }
        internal async Task VerifyUiAsync(string target)
        {
            testing = true; VerifyControls(); var report = new System.Text.StringBuilder();
            if (advancedOptions != null) throw new Exception("Settings controls allocated before opening.");
            if (settingsPage.Visible || !recordingPage.Visible || appName.VersionText != "v" + appVersion || !Text.EndsWith(appVersion)) throw new Exception("Default page or application version missing.");
            Size originalSize = ClientSize;
            ShowSettings(true);
            if (!settingsPage.Visible || recordingPage.Visible) throw new Exception("Settings navigation failed.");
            if (ClientSize != originalSize || recordingPage.Bounds != settingsPage.Bounds) throw new Exception("Changing tabs resized the window.");
            VerifyControlBoundsForTest(settingsPage); ShowSettings(false); VerifyControlBoundsForTest(recordingPage);
            if (!cpuValue.Visible || !ramValue.Visible || !bufferValue.Visible || !diskValue.Visible) throw new Exception("Recording metrics were hidden.");
            ShowSettings(true);
            report.AppendLine("VERSION_AND_SETTINGS_NAVIGATION: PASS");
            report.AppendLine("COMPACT_FIXED_SIZE_NAVIGATION_AND_FOUR_METRICS: PASS");
            foreach (var select in new[] { duration, fps, display })
            {
                SelectSettingsTab(select == fps ? 2 : 0);
                int initial = select.SelectedIndex;
                select.TogglePopup(); await Task.Delay(25); if (!select.PopupForTest.Visible) throw new Exception("First dropdown click did not open.");
                select.TogglePopup(); await Task.Delay(25); if (select.PopupForTest.Visible || select.SelectedIndex != initial) throw new Exception("Second dropdown click did not close without changing selection.");
                for (int i = 0; i < 5; i++) { select.Open(); await Task.Delay(25); VerifyMenuForTest(select.PopupForTest, false); select.PickForTest((initial + 1) % select.Items.Count); await Task.Delay(25); if (select.SelectedIndex != (initial + 1) % select.Items.Count) throw new Exception("Dropdown selection failed."); }
                select.SelectedIndex = initial;
            }
            report.AppendLine("DROPDOWN_REOPEN_AND_PICK_15_TIMES: PASS");
            report.AppendLine("DROPDOWN_FULL_WIDTH_HIGHLIGHT_AND_ROUND_CORNERS: PASS");
            report.AppendLine("DROPDOWN_SECOND_CLICK_CLOSES: PASS");
            VerifyStartupForTest(); report.AppendLine("STARTUP_REGISTRY_QUOTING_ENABLE_DISABLE_OWNERSHIP: PASS");
            using (var launch = new MainForm(true, true))
            {
                int shown = 0; launch.VisibleChanged += delegate { if (launch.Visible) shown++; };
                await launch.StartInBackgroundAsync(false);
                if (shown != 0 || launch.Visible || !launch.IsHandleCreated || !launch.tray.Visible) throw new Exception("Background initialization showed a window.");
                launch.folder.Text = ""; await launch.StartInBackgroundAsync();
                if (shown != 0 || launch.Visible || launch.busy || launch.recorder != null || launch.trayState != TrayState.Error) throw new Exception("Failed automatic startup: shown=" + shown + ", visible=" + launch.Visible + ", busy=" + launch.busy + ", recorder=" + (launch.recorder != null) + ", state=" + launch.trayState + ", canceled=" + launch.startupCanceled + ", sessionEnding=" + Native.SessionEnding);
                launch.recorder = new Recorder(new Settings()); launch.ScheduleRecovery();
                if (!launch.start.Enabled || launch.save.Enabled || !launch.recoveryPending || launch.start.Text != L.T("Остановить запись")) throw new Exception("Recovery stop command unavailable.");
                await launch.Toggle(); if (launch.recorder != null || launch.recoveryPending || launch.busy) throw new Exception("Manual stop did not cancel pending recovery.");
                launch.recorder = new Recorder(new Settings()); launch.recorder.Failure = "[Parsed_ddagrab_0] Desktop duplication access denied";
                launch.saving = true; await launch.RefreshState(); launch.saving = false;
                if (!launch.recoveryPending || launch.busy || launch.recorder == null || launch.Visible) throw new Exception("Text-only duplication denial was not queued for quiet recovery.");
                await launch.Toggle();
                launch.Restore(); if (!launch.Visible) throw new Exception("Background window cannot be restored.");
            }
            report.AppendLine("STARTUP_INITIALIZATION_NO_VISIBLE_TRANSITIONS_AND_RESTORE: PASS");
            report.AppendLine("STARTUP_FAILURE_RETRIES_STAY_HIDDEN: PASS");
            report.AppendLine("RECOVERY_PENDING_CAN_BE_STOPPED: PASS");
            report.AppendLine("TEXT_ONLY_ACCESS_DENIED_QUEUES_RECOVERY_WITHOUT_MODAL: PASS");
            using (var policy = new MainForm(true, true))
            {
                policy.recorder = new Recorder(new Settings()); policy.ScheduleRecovery(); var deadline = policy.nextRecovery;
                policy.ScheduleRecovery(); if (policy.nextRecovery != deadline) throw new Exception("Display event storm bypasses recovery backoff.");
                policy.recoveryPending = false; policy.recoveryHealthySince = DateTime.UtcNow; policy.ScheduleRecovery();
                if (policy.nextRecovery < DateTime.UtcNow.AddSeconds(1) || policy.recoveryFailures != 1) throw new Exception("Short-lived capture success reset failure backoff.");
                policy.recoveryPending = false; policy.recoveryHealthySince = DateTime.UtcNow.AddSeconds(-31); policy.ScheduleRecovery();
                if (policy.recoveryFailures != 0 || policy.nextRecovery > DateTime.UtcNow.AddSeconds(1)) throw new Exception("Stable capture did not reset backoff.");
                policy.recoveryPending = false;
                var policyHandle = policy.Handle;
                policy.SessionChanged(null, new Microsoft.Win32.SessionSwitchEventArgs(Microsoft.Win32.SessionSwitchReason.SessionUnlock));
                await Task.Delay(50);
                if (!policy.recoveryPending || policy.nextRecovery > DateTime.UtcNow) throw new Exception("Unlock did not restart a live capture session.");
            }
            report.AppendLine("FLAPPING_AND_DISPLAY_EVENT_STORMS_KEEP_BOUNDED_BACKOFF: PASS");
            report.AppendLine("SESSION_UNLOCK_RESTARTS_CAPTURE_WITHOUT_PROCESS_EXIT: PASS");
            using (var shutdown = new MainForm(true, true))
            {
                try
                {
                    var handle = shutdown.Handle; shutdown.recorder = new Recorder(new Settings()); shutdown.ScheduleRecovery();
                    var query = Message.Create(handle, 0x0011, IntPtr.Zero, IntPtr.Zero); shutdown.WndProc(ref query);
                    await shutdown.RefreshState(); await shutdown.RefreshDisplayAsync(); await shutdown.Toggle(); await shutdown.SaveReplay();
                    shutdown.ShowError("Must stay quiet at shutdown");
                    if (query.Result != new IntPtr(1) || !Native.SessionEnding || shutdown.recorder == null || shutdown.busy || shutdown.closing || shutdown.Visible) throw new Exception("Shutdown query started capture, showed UI or exited prematurely.");
                    var canceled = Message.Create(handle, 0x0016, IntPtr.Zero, IntPtr.Zero); shutdown.WndProc(ref canceled);
                    if (Native.SessionEnding || !shutdown.recoveryPending || shutdown.closing) throw new Exception("Canceled shutdown did not permit recovery.");
                    using (var child = Recorder.Launch(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "ffmpeg.exe"), new[] { "-v", "error", "-re", "-f", "lavfi", "-i", "color=s=64x64:r=1", "-t", "30", "-f", "null", "-" }, AppDomain.CurrentDomain.BaseDirectory, null))
                    {
                        var ended = Message.Create(handle, 0x0016, new IntPtr(1), IntPtr.Zero); shutdown.WndProc(ref ended);
                        if (!child.WaitForExit(2000) || !shutdown.released || !shutdown.closing || shutdown.recoveryPending || shutdown.timer.Enabled || shutdown.tray.Visible) throw new Exception("Confirmed shutdown kept media process or UI alive.");
                    }
                }
                finally { Native.SetSessionEnding(false); }
            }
            report.AppendLine("SHUTDOWN_QUERY_BLOCKS_CAPTURE_AND_ERRORS_CANCEL_RESUMES: PASS");
            report.AppendLine("CONFIRMED_SHUTDOWN_STOPS_CHILDREN_AND_TRAY_SYNCHRONOUSLY: PASS");
            var newer = new ReleaseInfo { Version = new Version(99, 1, 2, 0) };
            if (!SetAvailableRelease(newer) || !trayUpdate.Available || !update.Text.Contains("99.1.2") || !update.AttentionDot || tray.Icon != icons[(int)TrayState.Update] || appLogo.Image != brand || update.Parent != sidebar || update.Top <= settingsGear.Bottom || update.Bottom > sidebar.Height || SetAvailableRelease(newer)) throw new Exception("Separate update button or deduplicated notice missing.");
            var updateMenu = (RoundedMenu)tray.ContextMenuStrip; updateMenu.Show(this, new Point(30, 100)); await Task.Delay(25); VerifyMenuForTest(updateMenu, true, 6); updateMenu.Close();
            if (SetAvailableRelease(new ReleaseInfo { Version = typeof(MainForm).Assembly.GetName().Version }) || trayUpdate.Available || availableRelease != null || update.AttentionDot) throw new Exception("Current version offered as an update.");
            report.AppendLine("UPDATE_NOTICE_NEW_VERSION_ONLY_NO_DUPLICATE: PASS");
            var trayMenu = (RoundedMenu)tray.ContextMenuStrip;
            trayMenu.Show(this, new Point(30, 100)); await Task.Delay(25);
            VerifyMenuForTest(trayMenu, true); trayMenu.Close();
            report.AppendLine("TRAY_MENU_DARK_MARGIN_AND_ACTION_ICONS: PASS");
            if (monitors.Count > 0 && !(display.Items[0] is MonitorChoice)) throw new Exception("Monitor choices are not mapped to native outputs.");
            report.AppendLine("MONITOR_CHOICES_NATIVE_MAPPING: PASS");
            VerifyHotkeyForTest(); report.AppendLine("HOTKEY_PERSIST_CANCEL_COLLISION: PASS");
            VerifyCaptureOptionsForTest(); report.AppendLine("CAPTURE_OPTIONS_AUTOSAVE_AND_SUMMARY: PASS");
            await VerifyAdvancedSettingsForTest(report); await VerifyUiRefreshForTest(report);
            hotkey.BeginCapture(); ShowSettings(false);
            if (hotkey.IsCapturing || hotkey.CaptureHookActive) throw new Exception("Page navigation kept keyboard capture active.");
            await VerifyReplayActionsForTest(); report.AppendLine("SYNTHETIC_UI_EMPTY_BUFFER_TRAY_SAVE_AND_REFILL: PASS");
            report.AppendLine("CAPTURE_FAILURE_RELEASES_BUSY_AND_START_CONTROLS: PASS");
            start.PreviewHover(true); progress.Value = .65f; SetState(L.T("Буфер включён"), TrayState.Recording);
            await WaitForAnimationsAsync();
            if (ActiveAnimations != 0 || trayState != TrayState.Recording) throw new Exception("Animation did not settle or recording tray state was lost.");
            report.AppendLine("TRANSITIONS_SETTLE: PASS");
            SetState(L.T("Сохраняю повтор…"), TrayState.Saving); await WaitForAnimationsAsync();
            if (trayState != TrayState.Saving || ActiveAnimations != 0) throw new Exception("Save status failed.");
            report.AppendLine("SAVING_TRAY_STATE: PASS");
            SetState(L.T("Ошибка сохранения"), TrayState.Error); await WaitForAnimationsAsync();
            if (trayState != TrayState.Error) throw new Exception("Error tray state failed.");
            start.PreviewHover(false); progress.Value = .9f; ShowSettings(true); hotkey.BeginCapture(); Close();
            if (Visible || IsDisposed || !tray.Visible) throw new Exception("Closing the window did not keep the application in the tray.");
            report.AppendLine("CLOSE_BUTTON_HIDES_TO_TRAY: PASS");
            if (ActiveAnimations != 0) throw new Exception("Hidden animations still running.");
            if (hotkey.IsCapturing || hotkey.CaptureHookActive) throw new Exception("Hidden window kept keyboard capture active.");
            report.AppendLine("HIDDEN_CAPTURE_HOOK_REMOVED: PASS");
            report.AppendLine("HIDDEN_ANIMATION_TIMERS_ZERO: PASS");
            var process = Process.GetCurrentProcess(); var cpuStart = process.TotalProcessorTime.TotalSeconds; var idle = Stopwatch.StartNew(); await Task.Delay(2000); process.Refresh();
            report.AppendLine("HIDDEN_IDLE_CPU_SECONDS: " + (process.TotalProcessorTime.TotalSeconds - cpuStart).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
            Restore(); ShowSettings(false); start.PreviewHover(false); progress.Value = 0; SetState(L.T("Готово к записи")); await WaitForAnimationsAsync();
            if (trayState != TrayState.Idle || ActiveAnimations != 0) throw new Exception("Idle state failed.");
            report.AppendLine("IDLE_TRAY_STATE: PASS");
            File.WriteAllText(target, report.ToString(), new System.Text.UTF8Encoding(false));
        }
        static void VerifyControlBoundsForTest(Control parent, int rounding = 0)
        {
            foreach (Control control in parent.Controls)
            {
                if (!control.Visible) continue;
                var scrollable = parent as ScrollableControl;
                Rectangle bounds = parent is SettingsScrollPanel || (scrollable != null && scrollable.AutoScroll) ? parent.DisplayRectangle : parent.ClientRectangle;
                bounds.Inflate(rounding, rounding); if (!bounds.Contains(control.Bounds)) throw new Exception("Control extends beyond its container: " + control.GetType().Name + " " + control.Text + " " + control.Bounds + " / " + parent.GetType().Name + " " + bounds);
                VerifyControlBoundsForTest(control, rounding);
            }
        }
        static void VerifyStartupForTest()
        {
            string registryPath = @"Software\ReplayLite\StartupTests\" + Guid.NewGuid().ToString("N");
            string executable = Path.Combine(Path.GetTempPath(), "ReplayLite test space", "ReplayLite.exe");
            try
            {
                if (StartupRegistration.Enabled(executable, registryPath)) throw new Exception("Startup enabled by default.");
                StartupRegistration.SetEnabled(executable, true, registryPath);
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(registryPath)) if ((string)key.GetValue("ReplayLite") != "\"" + executable + "\" --startup") throw new Exception("Startup path is not quoted.");
                if (!StartupRegistration.Enabled(executable, registryPath)) throw new Exception("Startup registration not persisted.");
                StartupRegistration.SetEnabled(executable + ".other", false, registryPath);
                if (!StartupRegistration.Enabled(executable, registryPath)) throw new Exception("Another copy removed startup.");
                StartupRegistration.SetEnabled(executable, false, registryPath);
                if (StartupRegistration.Enabled(executable, registryPath)) throw new Exception("Startup registration not removed.");
            }
            finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(registryPath, false); }
        }
        void VerifyCaptureOptionsForTest()
        {
            string file = Path.Combine(Settings.Home, "settings.txt"); bool existed = File.Exists(file); byte[] previous = existed ? File.ReadAllBytes(file) : null;
            int oldDuration = duration.SelectedIndex, oldFps = fps.SelectedIndex, oldAudio = sound.SelectedIndex, oldRate = rate.Value;
            try
            {
                testing = false; duration.SelectedIndex = (oldDuration + 1) % duration.Items.Count; fps.SelectedIndex = 1 - oldFps; sound.SelectedIndex = (oldAudio + 1) % sound.Items.Count; rate.Value = oldRate == 8 ? 10 : 8;
                var loaded = Settings.Load();
                if (loaded.Seconds != SelectedSeconds || loaded.Fps != (fps.SelectedIndex == 1 ? 60 : 30) || loaded.Mbps != rate.Value || loaded.Audio != new[] { "both", "system", "none", "microphone" }[sound.SelectedIndex]) throw new Exception("Capture options were not saved automatically.");
                if (!videoSummary.Text.Contains(duration.Text) || !save.Detail.Contains(duration.Text) || !videoSummary.Text.Contains(sound.Text)) throw new Exception("Capture options did not update the recording summary.");
            }
            finally
            {
                testing = true; duration.SelectedIndex = oldDuration; fps.SelectedIndex = oldFps; sound.SelectedIndex = oldAudio; rate.Value = oldRate; ReadCaptureOptions();
                if (existed) File.WriteAllBytes(file, previous); else if (File.Exists(file)) File.Delete(file);
            }
        }
        async Task VerifyReplayActionsForTest()
        {
            string root = Path.Combine(Path.GetTempPath(), "ReplayLite-ui-buffer-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
            var config = new Settings { Seconds = settings.Seconds, Audio = "none", Folder = root }; Exception failure = null;
            try
            {
                var ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "ffmpeg.exe");
                var process = Recorder.Launch(ffmpeg, new[] { "-v", "error", "-re", "-f", "lavfi", "-i", "testsrc2=size=64x64:rate=5", "-c:v", "libx264", "-preset", "ultrafast", "-g", "10", "-bf", "0", "-f", "segment", "-segment_format", "mpegts", "-segment_time", "2", "-segment_list", "segments.csv", "-segment_list_type", "csv", "-reset_timestamps", "1", "s%09d.ts" }, root, null);
                recorder = new Recorder(config); var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(Recorder).GetField("session", flags).SetValue(recorder, root); typeof(Recorder).GetField("process", flags).SetValue(recorder, process);
                Inputs(false); UpdateSaveAvailability(0); SetState(L.T("Идёт фоновая запись"), TrayState.Recording);
                await SaveReplay(); if (lastReplay != null || save.Enabled || traySave.Enabled) throw new Exception("Empty replay was offered for saving.");
                var timeout = Stopwatch.StartNew(); while (recorder.BufferedSeconds <= 0 && timeout.ElapsedMilliseconds < 6000) await Task.Delay(100);
                if (recorder.BufferedSeconds <= 0) throw new Exception("Synthetic UI buffer did not fill.");
                Hide(); UpdateSaveAvailability(0); tray.ContextMenuStrip.Show(new Point(40, 40));
                if (!traySave.Enabled) throw new Exception("Hidden window left the tray save command disabled.");
                tray.ContextMenuStrip.Close(); Restore(); await SaveReplay();
                if (lastReplay == null || !File.Exists(lastReplay) || !recorder.Running) throw new Exception("Saving did not expose the replay or continue capture.");
                if (save.Enabled != (recorder.BufferedSeconds > 0)) throw new Exception("Save availability did not follow buffer reset.");
                timeout.Restart(); while (recorder.BufferedSeconds <= 0 && timeout.ElapsedMilliseconds < 6000) await Task.Delay(100);
                RefreshBufferMetrics(); if (!save.Enabled || !traySave.Enabled) throw new Exception("Saving did not become available after refill.");
                lastReplay = null; series.SaveAt = DateTime.UtcNow; await RefreshState(); if (lastReplay == null || !File.Exists(lastReplay) || series.SaveAt != DateTime.MaxValue) throw new Exception("Kill streak was not saved.");
                timeout.Restart(); while (recorder.BufferedSeconds <= 0 && timeout.ElapsedMilliseconds < 6000) await Task.Delay(100);
                string blocked = Path.Combine(root, "blocked"); File.WriteAllText(blocked, "x"); config.Folder = blocked; lastReplay = null; series.SaveAt = DateTime.UtcNow; await RefreshState(); if (lastReplay != null || saving || !recorder.Running) throw new Exception("Failed streak saving stopped the buffer."); config.Folder = root;
                try { await process.StandardInput.WriteLineAsync("q"); } catch (IOException) { }
                if (!await Task.Run(() => process.WaitForExit(5000))) throw new Exception("Fixture process did not stop."); process.WaitForExit();
                saving = true; await RefreshState(); saving = false;
                if (!recoveryPending || recorder == null || busy) throw new Exception("Unknown capture exit showed an error or discarded recorder.");
                recoveryPending = false; recorder.Failure = "Synthetic capture failure"; bool reported = false;
                try { await RefreshState(); } catch (InvalidOperationException error) { reported = error.Message.Contains("Synthetic capture failure"); }
                if (!reported || busy || recorder != null || start.Enabled != SelectedMonitorSupported || !duration.Enabled || !browse.Enabled) throw new Exception("Capture failure left the start controls locked.");
            }
            catch (Exception error) { failure = error; }
            busy = true; await StopRecorder(); busy = false; lastReplay = null; SetState(L.T("Готово к записи")); Deployment.Cleanup(root);
            if (failure != null) throw failure;
        }
        static void VerifyMenuForTest(RoundedMenu menu, bool withIcons, int expectedCommands = 5)
        {
            if (!menu.Visible) throw new Exception("Test popup closed before inspection; check foreground focus or concurrent input.");
            if (menu.Region == null || menu.Region.IsVisible(0, 0) || !menu.Region.IsVisible(menu.Width / 2, 1)) throw new Exception("Menu corners are not rounded.");
            ToolStripItem first = null, last = null; int count = 0;
            foreach (ToolStripItem item in menu.Items)
            {
                if (!(item is ToolStripMenuItem) || !item.Available) continue;
                if (item.Bounds.Right < menu.ClientSize.Width - 2) throw new Exception("Menu row does not span the popup: " + item.Bounds + " / " + menu.ClientSize);
                if (withIcons && item.Image == null) throw new Exception("Tray command has no icon.");
                if (first == null) first = item; last = item; count++;
            }
            if (first == null || last == null || (withIcons && count != expectedCommands)) throw new Exception("Menu commands missing.");
            first.Select(); menu.Refresh();
            using (var image = new Bitmap(menu.Width, menu.Height))
            {
                menu.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                if (image.GetPixel(menu.ClientSize.Width - 9, first.Bounds.Top + first.Height / 2).ToArgb() != DarkMenuRenderer.Selection.ToArgb()) throw new Exception("Menu highlight stops before the right edge.");
                if (withIcons && image.GetPixel(4, last.Bounds.Top + last.Height / 2).ToArgb() != Theme.Input.ToArgb()) throw new Exception("Tray image margin is not dark.");
            }
        }
        void VerifyHotkeyForTest()
        {
            string file = Path.Combine(Settings.Home, "settings.txt"); bool existed = File.Exists(file); byte[] originalFile = existed ? File.ReadAllBytes(file) : null;
            var original = settings.Hotkey; bool reserved = false;
            try
            {
                hotkey.BeginCapture();
                if (!hotkey.CaptureHookActive) throw new Exception("Editing hook was not installed.");
                if (hotkey.Propose(new KeyBinding(0, Keys.F12))) throw new Exception("Reserved F12 accepted.");
                reserved = Native.RegisterHotKey(Handle, 91, 0x4000 | 6, (uint)Keys.F11);
                if (hotkey.Propose(new KeyBinding(6, Keys.F11))) throw new Exception("Occupied hotkey accepted.");
                if (settings.Hotkey.Key != original.Key || settings.Hotkey.Modifiers != original.Modifiers) throw new Exception("Failed binding overwrote settings.");
                if (reserved) { Native.UnregisterHotKey(Handle, 91); reserved = false; }
                hotkey.CancelCapture();
                if (hotkey.Binding.Key != original.Key) throw new Exception("Cancel did not restore binding.");
                hotkey.BeginCapture();
                if (!hotkey.Propose(new KeyBinding(6, Keys.F10))) throw new Exception("Test hotkey could not be registered.");
                var stored = Settings.Load();
                if (stored.Hotkey.Key != Keys.F10 || stored.Hotkey.Modifiers != 6 || !save.Detail.Contains(stored.Hotkey.ToString()) || !traySave.Text.Contains(stored.Hotkey.ToString())) throw new Exception("Binding did not persist or update labels.");
                foreach (var binding in new[] { new KeyBinding(0, Keys.F10), new KeyBinding(1, Keys.F10), new KeyBinding(4, Keys.F10), new KeyBinding(8, Keys.F10), new KeyBinding(2, Keys.Insert), new KeyBinding(0, Keys.NumPad8), new KeyBinding(0, Keys.Tab), new KeyBinding(0, Keys.Escape) })
                {
                    if (!binding.Valid) throw new Exception("Supported binding rejected: " + binding);
                    hotkey.BeginCapture(); var previous = settings.Hotkey; bool accepted = hotkey.Propose(binding);
                    if (accepted) { var loaded = Settings.Load(); if (loaded.Hotkey.Modifiers != binding.Modifiers || loaded.Hotkey.Key != binding.Key || !save.Detail.Contains(binding.ToString()) || hotkey.CaptureHookActive) throw new Exception("Expanded binding did not persist: " + binding); }
                    else { if (settings.Hotkey.Key != previous.Key || settings.Hotkey.Modifiers != previous.Modifiers) throw new Exception("Occupied expanded binding lost the previous setting."); hotkey.CancelCapture(); }
                }
                if (new KeyBinding(16, Keys.A).Valid || new KeyBinding(0, Keys.LButton).Valid || new KeyBinding(0, Keys.ControlKey).Valid) throw new Exception("Invalid primary key accepted.");
                var captureState = new KeyCaptureState(); KeyBinding? complete;
                captureState.Feed((int)Keys.RWin, true, out complete); captureState.Feed((int)Keys.LShiftKey, true, out complete); captureState.Feed((int)Keys.Tab, true, out complete);
                captureState.Feed((int)Keys.Tab, true, out complete); if (complete.HasValue) throw new Exception("Key repeat committed capture.");
                captureState.Feed((int)Keys.LShiftKey, false, out complete); captureState.Feed((int)Keys.Tab, false, out complete); if (complete.HasValue) throw new Exception("Capture committed before modifiers were released.");
                captureState.Feed((int)Keys.RWin, false, out complete); if (!complete.HasValue || complete.Value.Modifiers != 12 || complete.Value.Key != Keys.Tab) throw new Exception("Win/Shift capture lost the original modifiers.");
                captureState = new KeyCaptureState(); captureState.Seed((int)Keys.LControlKey); captureState.Feed((int)Keys.Return, true, out complete); captureState.Feed((int)Keys.Return, false, out complete);
                if (captureState.Feed((int)Keys.LControlKey, false, out complete) || !complete.HasValue || complete.Value.Modifiers != 2) throw new Exception("Previously held modifier release was swallowed.");
                hotkey.BeginCapture(); hotkey.CancelCapture(); if (hotkey.CaptureHookActive) throw new Exception("Cancelled capture left a hook running.");
            }
            finally
            {
                if (reserved) Native.UnregisterHotKey(Handle, 91);
                hotkey.CancelCapture(); settings.Hotkey = original; RegisterConfiguredHotkey();
                if (existed) File.WriteAllBytes(file, originalFile); else if (File.Exists(file)) File.Delete(file);
            }
        }
        internal async Task VerifyBackgroundStartupAsync(string root, bool checkRecovery = false)
        {
            Directory.CreateDirectory(root); testing = true;
            string settingsFile = Path.Combine(Settings.Home, "settings.txt");
            bool existed = File.Exists(settingsFile); byte[] original = existed ? File.ReadAllBytes(settingsFile) : null;
            int shown = 0; VisibleChanged += delegate { if (Visible) shown++; };
            Exception failure = null; var report = new System.Text.StringBuilder();
            try
            {
                folder.Text = Path.Combine(root, "replays");
                await StartInBackgroundAsync();
                if (shown != 0 || Visible || !tray.Visible) throw new Exception("Startup made the window visible.");
                report.AppendLine("STARTUP_NEVER_SHOWS_WINDOW: PASS");
                if (recorder == null || !recorder.Running || recorder.BufferedSeconds <= 0) throw new Exception("Automatic capture did not start: " + stateDetail.Text);
                report.AppendLine("STARTUP_REAL_NVENC_BUFFER_AUTO_START: PASS");
                report.AppendLine("STARTUP_AUDIO_MODE: " + recorder.AudioSummary);
                var audioFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var activePipes = (List<AudioPipe>)typeof(Recorder).GetField("audio", audioFlags).GetValue(recorder);
                int audioHooks = 0; foreach (var audioPipe in activePipes) if (typeof(AudioPipe).GetField("changes", audioFlags).GetValue(audioPipe) != null) audioHooks++;
                report.AppendLine("STARTUP_AUDIO_NOTIFICATION_HOOKS: " + audioHooks);
                int pid = recorder.ProcessId;
                tray.ContextMenuStrip.Show(new Point(40, 40));
                if (!traySave.Enabled || !trayToggle.Enabled) throw new Exception("Startup tray commands unavailable.");
                tray.ContextMenuStrip.Close();
                if (shown != 0) throw new Exception("Tray menu showed the main window.");
                report.AppendLine("STARTUP_TRAY_SAVE_READY: PASS");
                if (checkRecovery)
                {
                    busy = true;
                    var capture = (Process)typeof(Recorder).GetField("process", audioFlags).GetValue(recorder);
                    try { await capture.StandardInput.WriteLineAsync("q"); } catch (IOException) { }
                    bool exited = await Task.Run(() => capture.WaitForExit(5000));
                    if (!exited) throw new Exception("Live capture did not stop for recovery test.");
                    capture.WaitForExit();
                    typeof(Recorder).GetMethod("Log", audioFlags).Invoke(recorder, new object[] { "[Parsed_ddagrab_0] DDA ReleaseFrame failed!" });
                    busy = false; await RefreshState();
                    if (recorder == null || !recorder.Running || !recorder.UsingGraphicsCapture || recoveryPending || recorder.ProcessId == pid || recorder.BufferResetOnRecovery || shown != 0) throw new Exception("Live hardware WGC recovery failed or showed a window.");
                    pid = recorder.ProcessId; report.AppendLine("LIVE_DXGI_RECOVERY_NEW_PROCESS_OLD_BUFFER_HIDDEN_WINDOW: PASS");
                    busy = true; string clip = await recorder.SaveAsync(); await CaptureRecoveryTests.Decode(clip); busy = false;
                    report.AppendLine("LIVE_WGC_WITH_SYSTEM_AND_MIC_AUDIO_EXPORT_DECODE: " + clip);
                }
                Restore();
                if (!Visible || shown != 1 || recorder.ProcessId != pid || !recorder.Running) throw new Exception("Restoring the window interrupted automatic capture.");
                report.AppendLine("STARTUP_RESTORE_PRESERVES_CAPTURE: PASS");
            }
            catch (Exception error) { failure = error; if (recorder != null) report.AppendLine(recorder.ErrorLog); }
            busy = true; if (recorder != null) await StopRecorder(); busy = false;
            if (existed) File.WriteAllBytes(settingsFile, original); else if (File.Exists(settingsFile)) File.Delete(settingsFile);
            if (failure != null) throw new Exception(report.ToString(), failure);
            File.WriteAllText(Path.Combine(root, "startup-test.txt"), report.ToString(), new System.Text.UTF8Encoding(false));
        }
        internal async Task VerifyLiveUiAsync(string root, bool advanced = false)
        {
            testing = true; Directory.CreateDirectory(root); timer.Stop();
            string settingsFile = Path.Combine(Settings.Home, "settings.txt");
            bool settingsExisted = File.Exists(settingsFile); byte[] priorSettings = settingsExisted ? File.ReadAllBytes(settingsFile) : null;
            Exception failure = null; var report = new System.Text.StringBuilder();
            try
            {
                folder.Text = root; sound.SelectedIndex = 2; duration.SelectedIndex = 0;
                if (advanced)
                {
                    ShowSettings(true); ShowAdvanced(true); ScrollAdvancedGroup(3); RefreshAudioChoices();
                    sound.SelectedIndex = 0; systemVolume.EditForTest(50); microphoneVolume.EditForTest(50);
                    if (microphoneDevice.Items.Count > 1) microphoneDevice.SelectedIndex = 1;
                    settings.BufferFolder = Path.Combine(root, L.T("Буфер с пробелами")); RefreshBufferFolder();
                    cursorCapture.Checked = false; saveNotice.Checked = false; saveSound.Checked = false;
                    filenameTemplate.Text = "Клип-{date}-{time}"; SaveTemplate();
                }
                await Toggle();
                if (recorder == null || !recorder.Running || trayState != TrayState.Recording || duration.Enabled) throw new Exception("Start controls or recording icon failed.");
                report.AppendLine("LIVE_START_ACTIONS_AND_TRAY: PASS");
                if (advanced)
                {
                    string session = (string)typeof(Recorder).GetField("session", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(recorder);
                    if (Path.GetDirectoryName(session) != settings.BufferFolder || !Directory.Exists(session) || advancedGroups[1].Enabled || recorder.Config.CaptureCursor || recorder.Config.SystemVolume != 50 || recorder.Config.SystemDevice != "") throw new Exception("Advanced live parameters were not applied.");
                    int pid = recorder.ProcessId; ScrollAdvancedGroup(5); Hide();
                    await Task.Delay(500); Restore(); if (recorder.ProcessId != pid || ActiveAnimations != 0) throw new Exception("Advanced navigation restarted capture or left animations.");
                    languageChoice.SelectedIndex = 1;
                    foreach (int palette in new[] { 1, 2, 3, 0 }) themeChoice.SelectedIndex = palette;
                    await Task.Delay(250);
                    if (recorder.ProcessId != pid || !recorder.Running || L.Language != "en" || filenameTemplate.Text != "Клип-{date}-{time}" || bufferFolder.Text != settings.BufferHome) throw new Exception("Live language/theme change interrupted recording or changed user data.");
                    report.AppendLine("LIVE_RU_EN_FOUR_PALETTES_NO_CAPTURE_RESTART_DEFAULT_SYSTEM_DEVICE: PASS");
                    report.AppendLine("LIVE_ADVANCED_CUSTOM_BUFFER_EXPLICIT_AUDIO_VOLUME_CURSOR_AND_TRAY: PASS");
                }
                for (int i = 0; i < 6; i++) { await Task.Delay(1000); await RefreshState(); }
                await SaveReplay();
                if (lastReplay == null || !File.Exists(lastReplay) || traySave.Enabled != (recorder.BufferedSeconds > 0) || trayState != TrayState.Recording) throw new Exception("Save action or tray state failed.");
                report.AppendLine("LIVE_SAVE_ACTIONS_AND_TRAY: PASS");
                if (advanced && !Path.GetFileName(lastReplay).StartsWith("Клип-", StringComparison.Ordinal)) throw new Exception("English export changed the user filename.");
                if (recorder.BufferedSeconds > 2.1 || progress.Value > 2.1f / settings.Seconds || progress.Animating) throw new Exception("Saved buffer was not reset in the UI.");
                report.AppendLine("LIVE_BUFFER_COUNTER_AND_PROGRESS_RESET: PASS");
                if (advanced)
                {
                    int capturePid = recorder.ProcessId; ShowLibrary(); await libraryLoading;
                    if (!clips.Exists(item => item.Path == lastReplay) || recordingPage.Visible) throw new Exception("Saved clip did not appear in the embedded library.");
                    using (var image = new Bitmap(Width, Height)) { DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(root, "library.png")); }
                    await OpenClip(clips.Find(item => item.Path == lastReplay)); if (player == null) throw new Exception("Saved clip did not open inside ReplayLite."); player.SetVolume(0);
                    await Until(() => player.Frames >= 3 && player.HasRenderedFrame, 10000, "Saved NVENC clip did not play inside the app.");
                    if (!recorder.Running || recorder.ProcessId != capturePid) throw new Exception("Library playback restarted the recorder.");
                    using (var image = new Bitmap(Width, Height)) { DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(root, "player.png")); }
                    player.Pause(); await player.Completion; NavigateBack(); await libraryLoading; ShowSettings(false);
                    report.AppendLine("LIVE_LIBRARY_SAVED_CLIP_PREVIEW_EMBEDDED_PLAYBACK_CAPTURE_PID_UNCHANGED: PASS");
                }
                await Toggle();
                if (recorder != null || trayState != TrayState.Idle || traySave.Enabled || !duration.Enabled || !browse.Enabled) throw new Exception("Stop controls or idle icon failed.");
                if (advanced) languageChoice.SelectedIndex = 0;
                report.AppendLine("LIVE_STOP_ACTIONS_AND_TRAY: PASS");
            }
            catch (Exception error) { failure = error; }
            if (recorder != null) await StopRecorder();
            if (settingsExisted) File.WriteAllBytes(settingsFile, priorSettings); else if (File.Exists(settingsFile)) File.Delete(settingsFile);
            if (failure != null) throw failure;
            File.WriteAllText(Path.Combine(root, "ui-live-test.txt"), report.ToString(), new System.Text.UTF8Encoding(false));
        }
    }
}
