using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ReplayLite
{
    public sealed partial class MainForm
    {
        SelectBox encoderChoice; ToggleSwitch hdrVideo, wholeRecording, noiseReduction, remoteControl, profileHdr, profileWhole; RangeBox transparency, profileSystemVolume, profileMicrophoneVolume; ActionButton extraAudio; SelectBox[] appSounds; RoundedMenu extraMenu;
        readonly ActionButton collapse = new ActionButton(); readonly Panel divider = new Panel(); bool sidebarCollapsed; RemoteServer remote; string remoteState;
        void BuildSidebarToggle()
        {
            NavigationButton(collapse, "chevron-left", L.T("Свернуть меню"), 558); collapse.ForeColor = Theme.Muted;
            collapse.Click += delegate { settings.SidebarCollapsed = !sidebarCollapsed; ApplySidebar(); if (!testing) try { settings.Save(); } catch (IOException) { } catch (UnauthorizedAccessException) { } };
        }
        void ApplySidebar()
        {
            if (sidebarCollapsed == settings.SidebarCollapsed) return; sidebarCollapsed = settings.SidebarCollapsed; CloseSettingsPopups();
            int shift = (int)Math.Round(140 * uiScale) * (sidebarCollapsed ? -1 : 1); var items = new[] { recordButton, libraryButton, highlightsButton, settingsGear, collapse, update };
            SuspendLayout();
            try
            {
                foreach (Control control in Controls) if (control != sidebar) control.Left += shift;
                sidebar.Width += shift; divider.Left += shift; foreach (var item in items) item.Width += shift;
                appName.Visible = !sidebarCollapsed; appLogo.Left = sidebarCollapsed ? (sidebar.Width - appLogo.Width) / 2 : (int)Math.Round(18 * uiScale); ClientSize = new Size(ClientSize.Width + shift, ClientSize.Height);
            }
            finally { ResumeLayout(); }
            collapse.IconName = sidebarCollapsed ? "chevron-right" : "chevron-left"; collapse.Text = collapse.AccessibleName = L.T(sidebarCollapsed ? "Развернуть меню" : "Свернуть меню"); SidebarTips(); UpdateNavigation(); sidebar.Invalidate(true);
        }
        void SidebarTips()
        {
            foreach (var item in new[] { recordButton, libraryButton, highlightsButton, settingsGear }) Tip(item, sidebarCollapsed ? item.AccessibleName : ""); Tip(collapse, sidebarCollapsed ? collapse.AccessibleName : "");
        }
        void BuildExtraSettings()
        {
            wholeRecording = new ToggleSwitch(); AdvancedToggle(advancedGroups[0], wholeRecording, L.T("Записывать целиком"), 344, 270, L.T("Кроме повторов сохраняет всю запись одним файлом, когда вы остановите её или выйдете из игры. Место на диске нужно вдвое больше размера файла. При выключении компьютера во время записи полный файл не сохранится."));
            var video = advancedGroups[2]; encoderChoice = Choice(new[] { L.T("Видеокарта монитора"), L.T("Процессор · x264") }, settings.Encoder == "x264" ? 1 : 0);
            AdvancedField(video, L.T("Кодировщик"), encoderChoice, 344, 132, L.T("Видеокарта выбирается по монитору: NVIDIA — NVENC, AMD — AMF, Intel — Quick Sync. Процессор работает на любом компьютере, но сильно нагружает его и пишет только H.264."));
            hdrVideo = new ToggleSwitch(); AdvancedToggle(video, hdrVideo, L.T("Записывать HDR"), 0, 204, L.T("Пробная функция. 10-битная запись, если в Windows включён HDR. Нужны HEVC или AV1, исходное разрешение, запись всего экрана и видеокарта NVIDIA или AMD. Иначе запись идёт как обычно."));
            var sounds = advancedGroups[3]; noiseReduction = new ToggleSwitch(); AdvancedToggle(sounds, noiseReduction, L.T("Подавлять шум микрофона"), 344, 192, L.T("Убирает ровный фоновый шум: вентиляторы, гул, шипение. Чужие голоса и щелчки клавиш остаются. Немного нагружает процессор."));
            HelpLabel(sounds, L.T("Дополнительные устройства"), 0, 196, L.T("Записывает ещё до четырёх микрофонов или выходов звука. С включёнными отдельными дорожками каждое устройство получает свою.")); extraAudio = new ActionButton(); StyleButton(extraAudio, "", sounds, 0, 218, 314, 32, false); extraAudio.Font = new Font("Segoe UI", 9); extraAudio.Click += delegate { ShowExtraDevices(); };
            appSounds = AppSound.All.Select((app, i) =>
            {
                var box = Choice(new[] { L.T("Вместе с компьютером"), L.T("Отдельной дорожкой"), L.T("Не записывать") }, 0);
                AdvancedField(sounds, L.T("Звук: ") + app.Title, box, i * 344, 266, L.T("«Отдельной дорожкой» — звук программы пишется своей дорожкой, а общая остаётся первой. «Не записывать» — в клип он не попадёт. Нужна Windows 10 2004 или новее. Дополнительные выходы записывают всё, что на них звучит.")); return box;
            }).ToArray(); ShowAppSounds(); foreach (var box in appSounds) box.SelectedIndexChanged += AdvancedChanged;
            var play = advancedGroups[6]; profileSystemVolume = new RangeBox(); profileMicrophoneVolume = new RangeBox(); profileHdr = new ToggleSwitch(); profileWhole = new ToggleSwitch();
            AdvancedField(play, L.T("Громкость компьютера · %"), profileSystemVolume, 0, 350, L.T("Громкость звука компьютера в записи этой игры.")); AdvancedField(play, L.T("Громкость микрофона · %"), profileMicrophoneVolume, 344, 350, L.T("Громкость голоса в записи этой игры."));
            AdvancedToggle(play, profileWhole, L.T("Записывать целиком"), 0, 420, L.T("Сохранять всю игру одним файлом после выхода.")); AdvancedToggle(play, profileHdr, L.T("Записывать HDR"), 344, 420, L.T("Условия те же, что в разделе «Видео»."));
            var system = advancedGroups[5]; transparency = new RangeBox { Minimum = 0, Maximum = 50 }; AdvancedField(system, L.T("Прозрачность окна · %"), transparency, 0, 162, L.T("Делает окно ReplayLite полупрозрачным. На запись и клипы не влияет."));
            remoteControl = new ToggleSwitch(); AdvancedToggle(system, remoteControl, L.T("Связь с CorpaIs"), 344, 182, L.T("CorpaIs на этом компьютере видит состояние записи и может сохранить повтор, поставить метку или остановить запись. Доступно только программам вашей учётной записи; по сети ничего не передаётся."));
            startupInfo.Top = 240; transparency.Value = settings.Transparency; remoteControl.Checked = settings.Remote; hdrVideo.Checked = settings.Hdr; wholeRecording.Checked = settings.Whole; noiseReduction.Checked = settings.NoiseReduction; RefreshExtraDevices();
            encoderChoice.SelectedIndexChanged += AdvancedChanged; foreach (var toggle in new[] { hdrVideo, wholeRecording, noiseReduction, remoteControl }) toggle.CheckedChanged += AdvancedChanged; transparency.ValueCommitted += AdvancedChanged;
            foreach (var toggle in new[] { profileHdr, profileWhole }) toggle.CheckedChanged += ProfileChanged; profileSystemVolume.ValueCommitted += ProfileChanged; profileMicrophoneVolume.ValueCommitted += ProfileChanged;
        }
        bool LiveSetting(object sender) { return sender != null && (sender == transparency || sender == remoteControl); }
        void ReadExtraSettings(bool capture)
        {
            if (encoderChoice == null) return;
            if (capture) { settings.Encoder = encoderChoice.SelectedIndex == 1 ? "x264" : "auto"; settings.Hdr = hdrVideo.Checked; settings.Whole = wholeRecording.Checked; settings.NoiseReduction = noiseReduction.Checked; if (AppSound.Supported) settings.AppAudio = AppSound.Format(app => AppSound.Modes[Math.Max(0, appSounds[Array.FindIndex(AppSound.All, item => item.Key == app)].SelectedIndex)]); SyncActions(); }
            settings.Transparency = transparency.Value; ApplyTransparency(); if (settings.Remote != remoteControl.Checked) { settings.Remote = remoteControl.Checked; StartRemote(); }
        }
        void ExtraInputs(bool enabled)
        { if (encoderChoice == null) return; codecChoice.Enabled = enabled && settings.Encoder != "x264"; hdrVideo.Enabled = enabled && settings.ActualCodec != "h264"; noiseReduction.Enabled = enabled && settings.Audio != "none"; extraAudio.Enabled = enabled && settings.Audio != "none"; foreach (var box in appSounds) box.Enabled = enabled && settings.Audio != "none" && AppSound.Supported; }
        void ShowAppSounds() { for (int i = 0; i < appSounds.Length; i++) appSounds[i].SelectedIndex = AppSound.Supported ? Array.IndexOf(AppSound.Modes, AppSound.Mode(settings.AppAudio, AppSound.All[i].Key)) : 0; }
        void ResetExtraSettings() { encoderChoice.SelectedIndex = 0; hdrVideo.Checked = wholeRecording.Checked = noiseReduction.Checked = false; remoteControl.Checked = true; transparency.Value = 0; settings.ExtraAudio = ""; RefreshExtraDevices(); foreach (var box in appSounds) box.SelectedIndex = 0; }
        void ApplyTransparency() { double value = 1 - settings.Transparency / 100.0; if (Math.Abs(Opacity - value) > .001) Opacity = value; }
        void RefreshExtraDevices()
        { if (extraAudio == null) return; int count = ExtraDevice.Parse(settings.ExtraAudio).Count; extraAudio.Text = count == 0 ? L.T("Не выбраны") : L.T("Выбрано: ") + count; extraAudio.Invalidate(); }
        void ShowExtraDevices()
        {
            if (extraMenu != null) extraMenu.Dispose(); extraMenu = new RoundedMenu { Font = new Font("Segoe UI", 9), ShowImageMargin = false, MinimumSize = new Size(extraAudio.Width, 0) }; var chosen = ExtraDevice.Parse(settings.ExtraAudio);
            foreach (bool system in new[] { false, true })
                foreach (var device in AudioChoice.Enumerate(system, "").Where(item => item.Id.Length > 0))
                {
                    var item = device; bool output = system; int index = chosen.FindIndex(extra => extra.Id == item.Id);
                    extraMenu.Items.Add((index >= 0 ? "✓  " : "     ") + (output ? L.T("Выход: ") : L.T("Микрофон: ")) + item.Name, null, delegate { ToggleExtraDevice(output, item.Id); }).Enabled = index >= 0 || chosen.Count < ExtraDevice.Limit;
                }
            foreach (var lost in chosen.Where(extra => !AudioChoice.Enumerate(extra.System, "").Exists(item => item.Id == extra.Id))) { var missing = lost; extraMenu.Items.Add("✓  " + L.T("Выбранное устройство недоступно"), null, delegate { ToggleExtraDevice(missing.System, missing.Id); }); }
            if (extraMenu.Items.Count == 0) extraMenu.Items.Add(L.T("Устройства не найдены")).Enabled = false; extraMenu.Show(extraAudio, new Point(0, extraAudio.Height + 4));
        }
        void ToggleExtraDevice(bool system, string id)
        { var chosen = ExtraDevice.Parse(settings.ExtraAudio); if (chosen.RemoveAll(device => device.Id == id) == 0) chosen.Add(new ExtraDevice { System = system, Id = id }); settings.ExtraAudio = ExtraDevice.Format(chosen); RefreshExtraDevices(); AdvancedChanged(extraAudio, EventArgs.Empty); }
        void StartRemote()
        {
            if (remote != null) { remote.Dispose(); remote = null; } if (!settings.Remote || released || closing || !IsHandleCreated) return;
            StartRemote(RemoteServer.PipeName);
        }
        void StartRemote(string name)
        {
            remoteState = null;
            remote = new RemoteServer(name, () => { try { return (string)Invoke(new Func<string>(() => RemoteState(true))); } catch (InvalidOperationException) { return "{}"; } }, line => { try { BeginInvoke(new Action(delegate { RemoteCommand(line); })); } catch (InvalidOperationException) { } });
        }
        string RemoteState(bool live)
        {
            bool active = recorder != null && !recoveryPending && recorder.Running; var values = new Dictionary<string, object> { { "event", "state" }, { "protocol", 1 }, { "version", appVersion }, { "recording", active }, { "waiting", waitGame }, { "busy", busy || saving }, { "canSave", save.Enabled }, { "game", currentGame }, { "marks", recorder == null ? 0 : recorder.MarkCount }, { "length", recorder != null ? recorder.Config.Seconds : settings.For(GamePath).Seconds }, { "whole", recorder != null && recorder.Config.Whole }, { "hotkey", settings.Hotkey.ToString() }, { "status", state.Text } };
            if (live) values.Add("buffered", Math.Round(recorder == null ? 0 : recorder.BufferedSeconds, 1)); return RemoteServer.Json(values);
        }
        void PublishState() { if (remote == null || released || remote.Count == 0) return; string current = RemoteState(false); if (current == remoteState) return; remoteState = current; remote.Publish(RemoteState(true)); }
        void PublishClip(string path, string game, int kills, bool whole) { if (remote != null) remote.Publish(RemoteServer.Json(new Dictionary<string, object> { { "event", "saved" }, { "path", path }, { "game", game }, { "kills", kills }, { "whole", whole } })); }
        void RemoteCommand(string line)
        {
            if (released || closing) return; string name = Regex.Match(line, "^\\s*\\{\\s*\"do\"\\s*:\\s*\"([a-z]+)\"\\s*\\}\\s*$").Groups[1].Value;
            if (name == "save") { var pending = SaveReplay(true); }
            else if (name == "mark") MarkMoment();
            else if (name == "start") { if (recorder == null && !waitGame) { var pending = Toggle(); } }
            else if (name == "stop") { if (recorder != null || waitGame) { var pending = Toggle(); } }
            else if (name == "open") Restore();
            else if (name == "library") { Restore(); ShowLibrary(); }
        }
        void FinishWhole(Recorder finished)
        {
            if (finished.WholeFiles == null) return; int kills = finished.WholeKills;
            foreach (string path in finished.WholeFiles) { if (!testing) RegisterClip(path, finished.WholeGame, kills); PublishClip(path, finished.WholeGame, kills, true); }
            if (finished.WholeFiles.Count > 0 && settings.SaveNotification && !testing) { lastBalloonWasUpdate = false; tray.ShowBalloonTip(3000, L.T("Полная запись сохранена"), finished.WholeFiles[0], ToolTipIcon.Info); }
        }
        async Task StepClip(int direction)
        {
            if (player == null || !libraryOpen || libraryOpeningPlayer) return; int index = clips.FindIndex(clip => clip.Name == player.Filename) + direction; if (index - direction < 0 || index < 0 || index >= clips.Count) return;
            var next = clips[index]; DropPlayer(); await OpenClip(next); if (player == null && libraryOpen) { foreach (Control control in libraryPage.Controls) control.Visible = true; ArrangeLibrary(); UpdateNavigation(); StartLibraryWatcher(); libraryLoading = ReloadLibrary(); }
        }
    }
}
