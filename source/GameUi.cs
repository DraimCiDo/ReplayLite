using System;
using System.Drawing;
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
        TextField gameList; ToggleSwitch limitStorage, separateTracks; RangeBox storageLimit;
        GameWatcher games; string currentGame = ""; bool gameStarted; int handledGame; DateTime gameStopAt = DateTime.MaxValue;
        void NavigationButton(ActionButton button, string icon, string text, int y)
        { StyleButton(button, text, sidebar, 12, y, 176, 38, false); button.IconName = icon; button.Menu = true; button.AccessibleName = text; button.Fill = Theme.Card; button.Font = new Font("Segoe UI", 10); }
        void InitializeGamePanels()
        {
            var game = Card(recordingPage, 20, 268, 352, 112);
            autoGame.Text = autoGame.AccessibleName = L.T("Включать запись с игрой"); autoGame.Checked = settings.AutoGame; autoGame.Font = new Font("Segoe UI", 10, FontStyle.Bold); autoGame.BackColor = Theme.Card; autoGame.ForeColor = Theme.Text; autoGame.HelpIcon = true; autoGame.SetBounds(18, 14, 316, 32); game.Controls.Add(autoGame);
            Tip(autoGame, L.T("Когда на экране появится игра, буфер включится сам. Через минуту после выхода из неё он выключится. Включённая вручную запись не останавливается."));
            gameStatus.SetBounds(18, 54, 316, 44); gameStatus.Font = new Font("Segoe UI", 9); gameStatus.ForeColor = Theme.Muted; gameStatus.BackColor = Theme.Card; game.Controls.Add(gameStatus);
            autoGame.CheckedChanged += delegate
            {
                bool previous = settings.AutoGame; settings.AutoGame = autoGame.Checked; if (previous == settings.AutoGame) return;
                if (!testing) try { settings.Save(); } catch (Exception error) { settings.AutoGame = previous; autoGame.Checked = previous; gameStatus.Text = L.T("Не удалось сохранить: ") + error.Message; return; }
                if (settings.AutoGame && games != null) { handledGame = 0; games.CheckNow(); }
            };
            var marks = Card(recordingPage, 388, 268, 352, 112);
            StyleButton(markButton, L.T("Поставить метку"), marks, 18, 14, 316, 36, false); markButton.IconName = "bookmark"; markButton.Menu = true; markButton.Enabled = false; markButton.Click += delegate { MarkMoment(); };
            markStatus.SetBounds(18, 60, 316, 40); markStatus.Font = new Font("Segoe UI", 9); markStatus.ForeColor = Theme.Muted; markStatus.BackColor = Theme.Card; marks.Controls.Add(markStatus);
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
            markStatus.Text = L.T("Сочетание: ") + settings.MarkHotkey + "\n" + L.T("Меток в буфере: ") + count;
        }
        void RefreshGamePanel()
        {
            gameStatus.Text = currentGame.Length == 0 ? L.T("Игра не обнаружена.") : L.T("Игра: ") + currentGame + (gameStarted ? "\n" + L.T("Запись включена автоматически.") : "");
            RefreshMarkCount();
        }
        void StartGameWatcher()
        {
            if (testing || games != null || released || closing || !IsHandleCreated) return;
            games = new GameWatcher(this, () => settings.GameExecutables, info => { var pending = GameStarted(info); }, GameExited); games.CheckNow();
        }
        bool ShouldStartForGame(GameInfo info) { return settings.AutoGame && recorder == null && !busy && !closing && !updating && !Native.SessionEnding && handledGame != info.Pid; }
        async Task GameStarted(GameInfo info)
        {
            currentGame = info.Name; gameStopAt = DateTime.MaxValue; if (recorder != null) recorder.Game = currentGame; RefreshGamePanel();
            if (!ShouldStartForGame(info)) return; handledGame = info.Pid;
            monitorRefresh = true; try { RefreshMonitors(); UpdateOptionsSummary(); } finally { monitorRefresh = false; }
            await Toggle(true); gameStarted = recorder != null; RefreshGamePanel();
        }
        void GameExited(int pid) { handledGame = 0; gameStopAt = DateTime.UtcNow.AddSeconds(60); }
        async Task FinishGame()
        {
            if (busy || saving || closing) return; gameStopAt = DateTime.MaxValue; currentGame = "";
            if (recorder != null) recorder.Game = "";
            if (gameStarted && recorder != null) await Toggle(true); gameStarted = false; RefreshGamePanel();
        }
        void SaveGameList()
        {
            if (advancedSync || released || closing || gameList.Text == settings.GameExecutables) return;
            if (!GameCatalog.ValidExtra(gameList.Text)) { advancedNote.ForeColor = Theme.Red; advancedNote.Text = L.T("Недопустимый список игр — изменения не применены"); return; }
            settings.GameExecutables = gameList.Text; AdvancedChanged(gameList, EventArgs.Empty); if (games != null) games.CheckNow();
        }
        void PickGame()
        {
            using (var dialog = new OpenFileDialog { Filter = "EXE|*.exe", Title = L.T("Выберите EXE игры") })
                if (dialog.ShowDialog(this) == DialogResult.OK) { string name = Path.GetFileName(dialog.FileName); if (Array.IndexOf(GameCatalog.Extra(gameList.Text), name) < 0) gameList.Text = gameList.Text.Trim().TrimEnd(';') + (gameList.Text.Trim().Length == 0 ? "" : "; ") + name; SaveGameList(); }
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
