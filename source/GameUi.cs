using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayLite
{
    public sealed partial class MainForm
    {
        readonly Panel sidebar = new Panel(); readonly ActionButton recordButton = new ActionButton(), markButton = new ActionButton();
        readonly ToggleSwitch autoGame = new ToggleSwitch(); readonly Label gameStatus = new ThemeLabel(), markStatus = new ThemeLabel(), markInfo = new ThemeLabel();
        readonly HotkeyBox markHotkey = new HotkeyBox(); bool markRegistered;
        TextField gameList; ToggleSwitch limitStorage, separateTracks, highlights, saveSeries, windowOnly, profileOwn, profileWindow; RangeBox storageLimit, profileRate;
        SelectBox profileChoice, profileDuration, profileSound, profileFps, profileResolution; readonly List<GameProfile> profileItems = new List<GameProfile>();
        GameWatcher games; string currentGame = ""; bool gameStarted; int handledGame; DateTime gameStopAt = DateTime.MaxValue;
        GameInfo highlightGame; HighlightSource highlightSource; int highlightPid; string highlightState = ""; readonly KillSeries series = new KillSeries();
        GameInfo game; bool waitGame, windowLostShown; string appliedKey;
        string GamePath { get { return game == null ? null : game.Path; } }
        string BufferText { get { var config = recorder != null ? recorder.Config : settings.For(GamePath); return config == settings ? duration.Text : L.T(DurationTitles[config.Seconds == 30 ? 0 : config.Seconds == 300 ? 2 : config.Seconds == 600 ? 3 : 1]); } }
        static readonly string[] DurationTitles = { "30 секунд", "2 минуты", "5 минут", "10 минут" }; static readonly int[] Durations = { 30, 120, 300, 600 };
        void NavigationButton(ActionButton button, string icon, string text, int y)
        { StyleButton(button, text, sidebar, 10, y, 180, 34, false); button.IconName = icon; button.Menu = true; button.AccessibleName = text; button.Fill = Theme.Background; button.Font = new Font("Segoe UI", 9); }
        string RecordingKey()
        { var config = settings.For(GamePath); return config.CaptureKey + (config.WindowOnly ? "|" + (game == null ? 0 : game.Pid) : ""); }
        async Task<bool> FollowGameWindow()
        {
            if (busy || saving || closing) return false;
            if (recorder == null)
            {
                if (!waitGame || highlightGame == null || GameWindows.Find(highlightGame.Pid) == IntPtr.Zero) return false;
                await Toggle(true); return true;
            }
            if (appliedKey != null && gameStopAt == DateTime.MaxValue && appliedKey != RecordingKey())
            { bool automatic = gameStarted; await Toggle(true); if (recorder == null) { await Toggle(true); gameStarted = automatic && recorder != null; } RefreshGamePanel(); return true; }
            if (recorder.Window == IntPtr.Zero) return false;
            if (recorder.WindowLost)
            {
                recoveryPending = false; if (DateTime.UtcNow >= series.SaveAt) { series.Clear(); await SaveReplay(true); if (recorder == null || closing || released) return true; }
                IntPtr next = highlightGame == null ? IntPtr.Zero : GameWindows.Find(highlightGame.Pid);
                if (next != IntPtr.Zero) { recorder.Window = next; windowLostShown = false; ScheduleRecovery(); return false; }
                if (!windowLostShown) { windowLostShown = true; SetState(L.T("Окно игры закрыто")); }
                if (Visible && WindowState != FormWindowState.Minimized) RefreshBufferMetrics(); return true;
            }
            if (!recoveryPending && recorder.WindowChanged()) ScheduleRecovery();
            if (recorder.WindowBlack && trayState == TrayState.Recording) stateDetail.Text = L.T("Игра не отдаёт картинку окна. Включите в игре режим «без рамки»\nили выключите «Только окно игры».");
            return false;
        }
        void InitializeMarkHotkey()
        {
            markHotkey.BackColor = Theme.Card; markHotkey.ForeColor = Theme.Text; markHotkey.Binding = settings.MarkHotkey; markInfo.Font = new Font("Segoe UI", 8); markInfo.ForeColor = Theme.Muted; markInfo.BackColor = Theme.Card;
            markHotkey.CaptureStarted += delegate { if (markRegistered) Native.UnregisterHotKey(Handle, 2); markRegistered = false; markInfo.ForeColor = Theme.Muted; markInfo.Text = L.T("Нажмите сочетание и отпустите клавиши.\nДля отмены щёлкните вне поля."); };
            markHotkey.CaptureCancelled += delegate { if (!released) RegisterMarkHotkey(); };
            markHotkey.CaptureFailed += delegate { markInfo.ForeColor = Theme.Red; markInfo.Text = L.T("Не удалось включить ввод; прежняя клавиша сохранена."); };
            markHotkey.BindingProposed += delegate(object sender, BindingEventArgs e) { e.Accepted = TryChangeMarkHotkey(e.Binding); };
        }
        void CancelHotkeyCapture() { hotkey.CancelCapture(); markHotkey.CancelCapture(); }
        void RegisterMarkHotkey()
        {
            if (released || !IsHandleCreated) return; if (markRegistered) Native.UnregisterHotKey(Handle, 2);
            markRegistered = !settings.MarkHotkey.Same(settings.Hotkey) && Native.RegisterHotKey(Handle, 2, 0x4000 | settings.MarkHotkey.Modifiers, (uint)settings.MarkHotkey.Key);
            markHotkey.Binding = settings.MarkHotkey; markHotkey.Error = !markRegistered; markHotkey.Invalidate();
            markInfo.ForeColor = markRegistered ? Theme.Muted : Theme.Red; markInfo.Text = markRegistered ? "" : L.T("Сочетание занято другой программой.\nВыберите другое или ставьте метки кнопкой."); RefreshMarkCount();
        }
        bool TryChangeMarkHotkey(KeyBinding binding)
        {
            string problem = !binding.Valid ? L.T("Выбери обычную клавишу или сочетание. F12 зарезервирована Windows; Ctrl/Alt/Shift/Win отдельно не назначаются.") : binding.Same(settings.Hotkey) ? L.T("Эта комбинация уже сохраняет повтор. Выбери другую.") : null;
            var previous = settings.MarkHotkey;
            if (problem == null)
            {
                if (markRegistered) Native.UnregisterHotKey(Handle, 2); markRegistered = Native.RegisterHotKey(Handle, 2, 0x4000 | binding.Modifiers, (uint)binding.Key);
                if (!markRegistered) problem = L.T("Эта комбинация занята. Выбери другую. Прежняя настройка сохранена.");
                else try { settings.MarkHotkey = binding; settings.Save(); } catch (Exception error) { settings.MarkHotkey = previous; problem = L.T("Не удалось сохранить: ") + error.Message; }
                if (problem != null) RegisterMarkHotkey();
            }
            if (problem != null) { markHotkey.Error = true; markHotkey.Invalidate(); markInfo.ForeColor = Theme.Red; markInfo.Text = problem; return false; }
            markInfo.ForeColor = Theme.Muted; markInfo.Text = ""; markHotkey.Binding = binding; RefreshMarkCount(); return true;
        }
        void MarkMoment()
        {
            if (recorder == null || busy || closing || recoveryPending) return;
            try { if (!recorder.AddMark()) return; } catch (IOException) { return; } catch (UnauthorizedAccessException) { return; }
            RefreshMarkCount(); if (settings.SaveSound && !testing) { var feedback = SaveFeedback.PlayAsync(2, settings.FeedbackVolume); }
        }
        void RefreshMarkCount()
        {
            int count = recorder == null ? 0 : recorder.MarkCount;
            markStatus.Text = L.T("Сочетание: ") + settings.MarkHotkey + "\n" + L.T("Меток в буфере: ") + count; PublishState();
        }
        void SyncHighlights()
        {
            string kind = settings.Highlights && highlightGame != null && !closing && !released ? HighlightConfig.Kind(highlightGame.Path) : null; bool active = kind != null && recorder != null;
            if (highlightSource != null && (!active || highlightPid != highlightGame.Pid)) { highlightSource.Dispose(); highlightSource = null; }
            if (!active) { highlightState = kind == null ? "" : L.T("Хайлайты начнутся вместе с записью."); return; }
            if (highlightSource != null) return; int pid = highlightPid = highlightGame.Pid; HighlightSource source = null;
            Action<string> found = events => { try { BeginInvoke(new Action(delegate { if (source != null && source == highlightSource) ReceiveHighlights(events); })); } catch (InvalidOperationException) { } };
            try
            {
                if (kind == "lol") source = HighlightSource.League(found);
                else
                {
                    string file = HighlightConfig.FileFor(highlightGame.Path); if (file == null) { highlightState = L.T("Папка настроек игры не найдена."); return; }
                    source = HighlightSource.Listen(HighlightConfig.Ensure(file, kind == "dota"), kind == "dota", found); bool restart = false;
                    try { using (var process = System.Diagnostics.Process.GetProcessById(pid)) restart = process.StartTime.ToUniversalTime() < File.GetLastWriteTimeUtc(file); } catch (InvalidOperationException) { } catch (ArgumentException) { } catch (System.ComponentModel.Win32Exception) { }
                    if (restart) { highlightSource = source; highlightState = L.T("Перезапустите игру для хайлайтов."); return; }
                }
                highlightSource = source; highlightState = L.T(kind == "dota" ? "Жду данные (-gamestateintegration)." : "Хайлайты: жду данные игры.");
            }
            catch (System.Net.Sockets.SocketException) { highlightState = L.T("Хайлайты: порт 27931 занят."); }
            catch (IOException error) { highlightState = error.Message; } catch (UnauthorizedAccessException error) { highlightState = error.Message; }
        }
        void ReceiveHighlights(string events)
        {
            highlightState = L.T("Хайлайты включены.");
            if (recorder != null && !busy && !closing && !recoveryPending) foreach (char kind in events)
                try { if (recorder.AddMark(kind) && kind == ClipMark.Kill && settings.SaveSeries) series.Add(DateTime.UtcNow); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (Visible) RefreshGamePanel();
        }
        void HighlightsChanged()
        {
            if (testing) return; bool enabled = settings.Highlights; int request = ++highlightRequest;
            highlightSetup = highlightSetup.ContinueWith(previous =>
            {
                if (request != highlightRequest) return; string message;
                try { var libraries = HighlightConfig.Libraries(); if (enabled) { int count = HighlightConfig.Install(libraries); message = count == 0 ? L.T("CS2 и Dota 2 не найдены. League of Legends работает без настройки.") : L.T("Настроено игр Steam: ") + count + L.T(". Перезапустите их, если они открыты."); } else { HighlightConfig.Remove(libraries); message = ""; } }
                catch (Exception error) { message = L.T("Не удалось настроить игру: ") + error.Message; }
                try { BeginInvoke(new Action(delegate { if (request == highlightRequest && !released && libraryBuilt && libraryOpen && highlightsView && message.Length > 0) libraryStatus.Text = message; })); } catch (InvalidOperationException) { }
            }, TaskScheduler.Default);
        }
        int highlightRequest; Task highlightSetup = Task.FromResult(0);
        void RefreshGamePanel()
        {
            SyncHighlights();
            gameTitle.Text = currentGame.Length == 0 ? L.T("Игра не запущена") : currentGame; gameBadge.Active = currentGame.Length > 0; autoBadge.Active = settings.AutoGame;
            gameStatus.Text = currentGame.Length == 0 ? L.T("Название появится, когда игра откроется.") : highlightState.Length > 0 ? highlightState : gameStarted ? L.T("Запись включена автоматически.") : L.T("Игра обнаружена.");
            RefreshMarkCount();
        }
        void StartGameWatcher()
        {
            if (testing || games != null || released || closing || !IsHandleCreated) return;
            games = new GameWatcher(this, () => settings.GameExecutables, info => { var pending = GameStarted(info); }, GameExited); games.CheckNow(); StartRemote();
        }
        bool ShouldStartForGame(GameInfo info) { return recorder == null && !busy && !closing && !updating && !Native.SessionEnding && (waitGame || (settings.AutoGame && handledGame != info.Pid)); }
        async Task GameStarted(GameInfo info)
        {
            currentGame = info.Name; highlightGame = game = info; gameStopAt = DateTime.MaxValue; if (recorder != null) recorder.Game = currentGame; UpdateOptionsSummary();
            if (settings.Remember(info.Path, info.Name)) { RefreshProfiles(); if (!testing) try { settings.Save(); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            if (recoveryPending) nextRecovery = DateTime.UtcNow;
            if (!ShouldStartForGame(info)) return; handledGame = info.Pid; bool armed = waitGame;
            monitorRefresh = true; try { RefreshMonitors(); UpdateOptionsSummary(); } finally { monitorRefresh = false; }
            await Toggle(true); gameStarted = recorder != null && !armed; RefreshGamePanel();
        }
        void GameExited(int pid) { handledGame = 0; highlightGame = null; gameStopAt = DateTime.UtcNow.AddSeconds(60); RefreshGamePanel(); }
        async Task FinishGame()
        {
            if (busy || saving || closing) return; gameStopAt = DateTime.MaxValue; currentGame = ""; highlightGame = game = null;
            if (recorder != null) recorder.Game = "";
            if (gameStarted && recorder != null) await Toggle(true); gameStarted = false; UpdateOptionsSummary();
        }
        void SaveGameList()
        {
            if (advancedSync || released || closing || gameList.Text == settings.GameExecutables) return;
            if (!GameCatalog.ValidExtra(gameList.Text)) { advancedNote.ForeColor = Theme.Red; advancedNote.Text = L.T("Недопустимый список игр — изменения не применены"); return; }
            settings.GameExecutables = gameList.Text; foreach (string item in GameCatalog.Extra(gameList.Text)) if (item.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) settings.Remember(item, Path.GetFileNameWithoutExtension(item)); RefreshProfiles(); AdvancedChanged(gameList, EventArgs.Empty); if (games != null) games.CheckNow();
        }
        void PickGame()
        {
            using (var dialog = new OpenFileDialog { Filter = "EXE|*.exe", Title = L.T("Выберите EXE игры") })
                if (dialog.ShowDialog(this) == DialogResult.OK) { string name = Path.GetFileName(dialog.FileName); if (Array.IndexOf(GameCatalog.Extra(gameList.Text), name) < 0) gameList.Text = gameList.Text.Trim().TrimEnd(';') + (gameList.Text.Trim().Length == 0 ? "" : "; ") + name; SaveGameList(); }
        }
        void HighlightToggled(object sender, EventArgs e)
        {
            if (librarySync || released) return; bool changed = settings.Highlights != highlights.Checked; settings.Highlights = highlights.Checked; settings.SaveSeries = saveSeries.Checked; saveSeries.Enabled = highlights.Checked;
            if (!testing) try { settings.Save(); } catch (Exception error) { libraryStatus.Text = L.T("Не удалось сохранить: ") + error.Message; }
            if (changed) { HighlightsChanged(); RefreshGamePanel(); if (libraryEmpty != null) ShowEmptyText(); }
        }
        void ResetHighlights()
        {
            bool changed = settings.Highlights; settings.Highlights = settings.SaveSeries = false; if (libraryBuilt) { librarySync = true; try { highlights.Checked = saveSeries.Checked = saveSeries.Enabled = false; } finally { librarySync = false; } }
            if (changed) HighlightsChanged();
        }
        GameProfile Selected { get { return profileChoice == null || profileItems.Count == 0 || profileChoice.SelectedIndex < 0 ? null : profileItems[profileChoice.SelectedIndex]; } }
        void RefreshProfiles()
        {
            if (profileChoice == null) return; var selected = Selected ?? settings.Profile(GamePath); bool previous = advancedSync; advancedSync = true;
            try
            {
                profileChoice.ClosePopup(); profileItems.Clear(); profileItems.AddRange(settings.Profiles.OrderBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)); profileChoice.Items.Clear();
                if (profileItems.Count == 0) profileChoice.Items.Add("Игра появится после запуска"); else foreach (var profile in profileItems) profileChoice.Items.Add(profile);
                profileChoice.SelectedIndex = Math.Max(0, profileItems.IndexOf(selected));
            }
            finally { advancedSync = previous; }
            ShowProfile();
        }
        void SelectProfile(GameProfile profile) { int index = profileItems.IndexOf(profile); if (index >= 0) profileChoice.SelectedIndex = index; }
        void ShowProfile()
        {
            var profile = Selected; bool previous = advancedSync; advancedSync = true;
            try
            {
                var shown = profile; if (shown == null || !shown.Enabled) { shown = new GameProfile(); settings.CopyTo(shown); }
                profileOwn.Checked = profile != null && profile.Enabled; profileDuration.SelectedIndex = Math.Max(0, Array.IndexOf(Durations, shown.Seconds)); profileSound.SelectedIndex = Array.IndexOf(AudioModes, shown.Audio); profileFps.SelectedIndex = shown.Fps == 60 ? 1 : 0;
                profileResolution.SelectedIndex = Array.IndexOf(Resolutions, shown.Resolution); profileRate.Value = shown.Mbps; profileWindow.Checked = shown.WindowOnly; profileSystemVolume.Value = shown.SystemVolume; profileMicrophoneVolume.Value = shown.MicrophoneVolume; profileHdr.Checked = shown.Hdr; profileWhole.Checked = shown.Whole;
            }
            finally { advancedSync = previous; }
            ProfileInputs();
        }
        void ProfileInputs()
        { bool own = Selected != null && Selected.Enabled; profileOwn.Enabled = Selected != null; foreach (var control in new Control[] { profileDuration, profileSound, profileFps, profileResolution, profileRate, profileWindow, profileSystemVolume, profileMicrophoneVolume, profileHdr, profileWhole }) control.Enabled = own; }
        void ProfileChanged(object sender, EventArgs e)
        {
            var profile = Selected; if (advancedSync || released || closing || recorder != null || busy || profile == null) return;
            if (sender == profileOwn) { profile.Enabled = profileOwn.Checked; if (profile.Enabled) settings.CopyTo(profile); ShowProfile(); }
            else { profile.Seconds = Durations[profileDuration.SelectedIndex]; profile.Audio = AudioModes[profileSound.SelectedIndex]; profile.Fps = profileFps.SelectedIndex == 1 ? 60 : 30; profile.Resolution = Resolutions[profileResolution.SelectedIndex]; profile.Mbps = profileRate.Value; profile.WindowOnly = profileWindow.Checked; profile.SystemVolume = profileSystemVolume.Value; profile.MicrophoneVolume = profileMicrophoneVolume.Value; profile.Hdr = profileHdr.Checked; profile.Whole = profileWhole.Checked; }
            UpdateOptionsSummary(); if (testing) return;
            try { settings.Save(); advancedNote.Text = ""; } catch (Exception error) { advancedNote.ForeColor = Theme.Red; advancedNote.Text = L.T("Не удалось сохранить настройки"); Tip(advancedNote, error.Message); }
        }
        void LimitStorageChanged(object sender, EventArgs e)
        {
            if (advancedSync) return;
            if (limitStorage.Checked && !testing && MessageBox.Show(this, L.T("Старые повторы сверх лимита будут удаляться безвозвратно, минуя корзину. Включить?"), "ReplayLite", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            { advancedSync = true; try { limitStorage.Checked = false; } finally { advancedSync = false; } return; }
            AdvancedChanged(limitStorage, EventArgs.Empty);
        }
    }
}
