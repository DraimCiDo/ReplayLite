using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayLite
{
    public sealed partial class MainForm
    {
        ActionButton bufferBrowse, advancedReset;
        readonly List<ActionButton> settingsTabs = new List<ActionButton>();
        SettingsScrollPanel advancedScroll; Panel[] advancedGroups;
        SelectBox microphoneDevice, containerChoice, codecChoice, resolutionChoice, controlChoice, themeChoice, toneChoice, languageChoice;
        RangeBox systemVolume, microphoneVolume, freeSpace, feedbackVolume;
        ToggleSwitch cursorCapture, stopLowSpace, saveNotice, saveSound, systemEnabled, microphoneEnabled, checkUpdates, closeTray, minimized;
        PathDisplay bufferFolder, outputFolder; TextField filenameTemplate; Label filenamePreview, advancedNote;
        CardPanel advancedOptions; bool advancedSync; int advancedPreviewGroup, settingsTab;
        bool IAnimationPreference.AnimationsEnabled { get { return false; } }
        readonly string[] settingsTitles = { L.T("Экран и буфер"), L.T("Сохранение клипов"), L.T("Видео"), L.T("Звук"), L.T("Клавиши и отклик"), L.T("Приложение и Windows"), L.T("Игры") };
        static readonly string[] SettingsIcons = { "monitor", "folder", "video", "headphones", "keyboard", "panels-top-left", "gamepad-2" }; static readonly int[] SettingsOrder = { 0, 1, 2, 3, 5, 6, 4 };
        void InitializePreferenceInputs()
        {
            settings.SystemDevice = ""; // System audio follows Windows; retain legacy file parsing for compatibility.
            RefreshMonitors();
            duration.Items.AddRange(new object[] { L.T("30 секунд"), L.T("2 минуты"), L.T("5 минут"), L.T("10 минут") }); duration.SelectedIndex = settings.Seconds == 30 ? 0 : settings.Seconds == 300 ? 2 : settings.Seconds == 600 ? 3 : 1;
            sound.Items.AddRange(new object[] { L.T("Компьютер и микрофон"), L.T("Только звук компьютера"), L.T("Без звука"), L.T("Только микрофон") }); sound.SelectedIndex = settings.Audio == "none" ? 2 : settings.Audio == "system" ? 1 : settings.Audio == "microphone" ? 3 : 0;
            fps.Items.AddRange(new object[] { L.T("30 кадров/с · экономнее"), L.T("60 кадров/с · плавнее") }); fps.SelectedIndex = settings.Fps == 60 ? 1 : 0;
            rate.Minimum = 2; rate.Maximum = 30; rate.Value = settings.Mbps; folder.Text = settings.Folder;
            foreach (var input in new Control[] { duration, fps, sound, display, rate, hotkey, startup }) { input.BackColor = Theme.Card; input.ForeColor = Theme.Text; }
            badge.BackColor = Theme.Card; progress.BackColor = Theme.Card;
            hotkey.Binding = settings.Hotkey; hotkeyInfo.Font = startupInfo.Font = new Font("Segoe UI", 8); hotkeyInfo.ForeColor = startupInfo.ForeColor = Theme.Muted; hotkeyInfo.BackColor = startupInfo.BackColor = Theme.Card;
            hotkey.CaptureStarted += delegate { if (hotkeyRegistered) Native.UnregisterHotKey(Handle, 1); hotkeyRegistered = false; hotkeyInfo.Text = L.T("Нажмите сочетание и отпустите клавиши.\nДля отмены щёлкните вне поля."); };
            hotkey.CaptureCancelled += delegate { if (!released) RegisterConfiguredHotkey(); };
            hotkey.CaptureFailed += delegate { hotkeyInfo.ForeColor = Theme.Red; hotkeyInfo.Text = L.T("Не удалось включить ввод; прежняя клавиша сохранена."); };
            hotkey.BindingProposed += delegate(object sender, BindingEventArgs e) { e.Accepted = TryChangeHotkey(e.Binding); };
            browse.Click += delegate { using (var dialog = new FolderBrowserDialog { SelectedPath = folder.Text, Description = L.T("Папка для сохранённых клипов") }) if (dialog.ShowDialog(this) == DialogResult.OK) { folder.Text = dialog.SelectedPath; CaptureOptionsChanged(this, EventArgs.Empty); } };
            if (!testing) try { startup.Checked = StartupRegistration.Enabled(Application.ExecutablePath); } catch (Exception error) { startup.Enabled = false; startupInfo.Text = L.T("Не удалось прочитать автозапуск"); Tip(startupInfo, error.Message); }
            startup.CheckedChanged += delegate
            {
                if (testing || startupChanging) return;
                try { StartupRegistration.SetEnabled(Application.ExecutablePath, startup.Checked); startupInfo.Text = ""; }
                catch (Exception error) { startupChanging = true; startup.Checked = !startup.Checked; startupChanging = false; startupInfo.Text = L.T("Не удалось изменить автозапуск"); Tip(startupInfo, error.Message); }
            };
            InitializeMarkHotkey();
            foreach (var select in new[] { duration, fps, sound, display }) select.SelectedIndexChanged += CaptureOptionsChanged;
            rate.ValueChanged += CaptureOptionsChanged;
            Tip(settingsGear, L.T("Настройки")); Tip(settingsBack, L.T("Вернуться на главную")); Tip(update, L.T("Проверить обновления"));
        }
        void BuildAdvancedSettings()
        {
            advancedSync = true;
            advancedOptions = Card(settingsPage, 188, 0, 720, 484);
            advancedScroll = new SettingsScrollPanel { ContentHeight = 416 }; advancedScroll.SetBounds(20, 18, 688, 416); advancedOptions.Controls.Add(advancedScroll);
            advancedGroups = new Panel[7];
            for (int i = 0; i < 7; i++)
            {
                advancedGroups[i] = new Panel { BackColor = Theme.Card }; advancedGroups[i].SetBounds(0, 0, 658, 416); advancedScroll.Content.Controls.Add(advancedGroups[i]);
                int tab = i; var button = new ActionButton(); StyleButton(button, settingsTitles[i], settingsPage, 0, 42 * SettingsOrder[i], 180, 38, false);
                button.IconName = SettingsIcons[i]; button.Menu = true; button.Font = new Font("Segoe UI", 9); button.AccessibleName = settingsTitles[i]; button.Click += delegate { SelectSettingsTab(tab); }; settingsTabs.Add(button);
            }
            var capture = advancedGroups[0];
            AdvancedField(capture, L.T("Монитор"), display, 0, 0, L.T("Выберите экран для записи. Монитор должен быть подключён к видеокарте NVIDIA."));
            var refresh = new ActionButton(); StyleButton(refresh, L.T("Обновить мониторы"), capture, 344, 20, 314, 32, false); refresh.Font = new Font("Segoe UI", 9); refresh.Click += delegate { RefreshMonitors(); };
            AdvancedField(capture, L.T("Длительность буфера"), duration, 0, 62, L.T("Сколько последних секунд хранить до сохранения клипа. Если запись началась недавно, сохранится доступный фрагмент."));
            cursorCapture = new ToggleSwitch(); AdvancedToggle(capture, cursorCapture, L.T("Записывать курсор"), 344, 82, L.T("Добавляет указатель мыши в записанное видео."));
            bufferFolder = new PathDisplay(); bufferBrowse = new ActionButton();
            HelpLabel(capture, L.T("Папка временного буфера"), 0, 126, L.T("Здесь хранится временная запись до сохранения клипа. Выбирайте быстрый локальный диск со свободным местом."));
            bufferFolder.SetBounds(0, 146, 536, 34); capture.Controls.Add(bufferFolder); StyleButton(bufferBrowse, L.T("Выбрать"), capture, 548, 146, 110, 34, false);
            bufferBrowse.Click += delegate { using (var dialog = new FolderBrowserDialog { SelectedPath = settings.BufferHome, Description = L.T("Папка временного буфера") }) if (dialog.ShowDialog(this) == DialogResult.OK) { settings.BufferFolder = dialog.SelectedPath; RefreshBufferFolder(); AdvancedChanged(bufferBrowse, EventArgs.Empty); } };
            freeSpace = new RangeBox { Minimum = 128, Maximum = 10240 }; stopLowSpace = new ToggleSwitch();
            AdvancedField(capture, L.T("Резерв диска · МБ"), freeSpace, 0, 196, L.T("Сколько места оставить свободным на диске буфера. Аварийный запас 128 МБ действует всегда."));
            AdvancedToggle(capture, stopLowSpace, L.T("Контролировать резерв"), 344, 216, L.T("Останавливает запись, когда на диске остаётся меньше места, чем указано в резерве."));

            windowOnly = new ToggleSwitch(); AdvancedToggle(capture, windowOnly, L.T("Только окно игры"), 0, 270, L.T("В записи будет только окно игры: рабочий стол, чаты и другие окна в неё не попадут. Без игры запись ждёт её запуска. Если картинка чёрная, включите в игре режим «без рамки»."));

            var output = advancedGroups[1]; outputFolder = new PathDisplay();
            HelpLabel(output, L.T("Папка клипов"), 0, 0, L.T("Сюда сохраняются готовые клипы по кнопке или горячей клавише. Временный буфер хранится отдельно.")); outputFolder.SetBounds(0, 20, 536, 34); output.Controls.Add(outputFolder);
            StyleButton(browse, L.T("Выбрать"), output, 548, 20, 110, 34, false); folder.TextChanged += delegate { outputFolder.Text = folder.Text; Tip(outputFolder, folder.Text); }; outputFolder.Text = folder.Text; Tip(outputFolder, folder.Text);
            containerChoice = Choice(new[] { "MP4", "MKV" }, settings.Container == "mkv" ? 1 : 0); AdvancedField(output, L.T("Формат файла"), containerChoice, 0, 70, L.T("MP4 открывается в большинстве плееров и сервисов. MKV — альтернативный контейнер. Формат не меняет качество видео."));
            var presets = Choice(new[] { L.T("Дата и время"), L.T("Монитор, дата и время"), L.T("Игра, дата и время"), L.T("Своё имя") }, 3); AdvancedField(output, L.T("Шаблон"), presets, 344, 70, L.T("Выберите готовый вариант имени или задайте свой в поле ниже."));
            filenameTemplate = new TextField { Text = settings.FilenameTemplate, BackColor = Theme.Card, ForeColor = Theme.Text, Font = new Font("Segoe UI", 10), MaxLength = 100 };
            HelpLabel(output, L.T("Имя клипа"), 0, 136, L.T("Вставьте {date} для даты, {time} для времени, {monitor} для номера экрана, {game} для названия игры. Также доступен {YYYY-MM-DD_HH-MM-SS}. Расширение добавится само; одинаковые имена получат номер.")); AddInput(output, filenameTemplate, 0, 158, 658, L.T("Шаблон имени клипа")); filenameTemplate.Height = 34;
            filenamePreview = LabelAt(output, "", 0, 198, 658, 28, 9, false, Theme.Muted);
            presets.SelectedIndexChanged += delegate { if (presets.SelectedIndex < 3) { filenameTemplate.Text = new[] { "Replay-{date}_{time}", "Replay-{monitor}-{date}_{time}", "{game}-{date}_{time}" }[presets.SelectedIndex]; SaveTemplate(); } };
            filenameTemplate.TextChanged += delegate { PreviewFilename(); }; filenameTemplate.Leave += delegate { SaveTemplate(); }; filenameTemplate.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { SaveTemplate(); e.SuppressKeyPress = true; } };

            limitStorage = new ToggleSwitch(); storageLimit = new RangeBox { Minimum = 1, Maximum = 2000 };
            AdvancedToggle(output, limitStorage, L.T("Ограничить место"), 0, 256, L.T("После сохранения безвозвратно удаляет самые старые повторы, пока их общий размер больше лимита. Затрагивает только файлы, сохранённые ReplayLite начиная с версии 0.5.0. Избранные и последний повтор не удаляются."));
            AdvancedField(output, L.T("Лимит повторов · ГБ"), storageLimit, 344, 236, L.T("Общий размер повторов, после которого удаляются самые старые."));

            var video = advancedGroups[2];
            AdvancedField(video, L.T("Частота кадров"), fps, 0, 0, L.T("30 кадров/с снижает нагрузку. 60 кадров/с делает движение плавнее, но требует больше ресурсов."));
            resolutionChoice = Choice(ResolutionTitles, settings.Resolution == "720" ? 2 : settings.Resolution == "1080" ? 1 : 0);
            AdvancedField(video, L.T("Разрешение"), resolutionChoice, 344, 0, L.T("Исходное разрешение сохраняет размер экрана и обработку на GPU. Уменьшение до 1080p или 720p сохраняет пропорции и тоже выполняется видеокартой. Файлы можно сделать меньше, снизив битрейт."));
            codecChoice = Choice(new[] { "H.264 · NVENC", "HEVC · NVENC", "AV1 · NVENC" }, settings.Codec == "av1" ? 2 : settings.Codec == "hevc" ? 1 : 0); AdvancedField(video, L.T("Кодек"), codecChoice, 0, 66, L.T("Видео сжимается на видеокарте через NVENC. H.264 совместим с большинством устройств. Для HEVC и AV1 нужна поддержка видеокарты и плеера."));
            AdvancedField(video, L.T("Битрейт · Мбит/с"), rate, 344, 66, L.T("Больше битрейт — меньше потерь в деталях, но крупнее клипы и временный буфер."));
            controlChoice = Choice(new[] { L.T("CBR · постоянный"), L.T("VBR · переменный") }, settings.RateControl == "vbr" ? 1 : 0); AdvancedField(video, L.T("Управление битрейтом"), controlChoice, 0, 132, L.T("CBR держит примерно постоянный поток данных. VBR уменьшает его на простых сценах; выбранный битрейт задаёт верхний предел."));

            var audio = advancedGroups[3]; systemEnabled = new ToggleSwitch(); microphoneEnabled = new ToggleSwitch();
            AdvancedToggle(audio, systemEnabled, L.T("Звук компьютера"), 0, 0, L.T("Записывает звук игр и приложений с устройства Windows по умолчанию.")); AdvancedToggle(audio, microphoneEnabled, L.T("Микрофон"), 344, 0, L.T("Добавляет голос с выбранного микрофона. Работает и без звука компьютера."));
            microphoneDevice = new SelectBox(); systemVolume = new RangeBox(); microphoneVolume = new RangeBox();
            AdvancedField(audio, L.T("Громкость компьютера · %"), systemVolume, 0, 52, L.T("Меняет громкость звука компьютера только в клипе. На громкость Windows не влияет.")); AdvancedField(audio, L.T("Громкость микрофона · %"), microphoneVolume, 344, 52, L.T("Меняет громкость голоса только в клипе. При 0% голос не слышен."));
            AdvancedField(audio, L.T("Устройство микрофона"), microphoneDevice, 344, 122, L.T("Выберите микрофон для записи голоса. Если он отключится, видео продолжится без него до подключения."));

            separateTracks = new ToggleSwitch(); AdvancedToggle(audio, separateTracks, L.T("Отдельные дорожки"), 0, 142, L.T("Добавляет в клип отдельные дорожки компьютера и микрофона для монтажа. Первой остаётся общая. Немного увеличивает нагрузку на процессор и размер файла."));

            var feedback = advancedGroups[4]; AdvancedField(feedback, L.T("Сохранить повтор"), hotkey, 0, 0, L.T("Нажмите поле и введите клавишу или сочетание. Оно сохранит клип даже во время игры. Занятое сочетание не заменит прежнее."));
            hotkeyInfo.SetBounds(0, 60, 318, 48); feedback.Controls.Add(hotkeyInfo);
            AdvancedField(feedback, L.T("Поставить метку"), markHotkey, 0, 236, L.T("Отмечает важный момент во время записи. Метки видны на таймлайне повтора и сохраняются в файле как главы.")); markInfo.SetBounds(0, 296, 318, 48); feedback.Controls.Add(markInfo);
            toneChoice = Choice(new[] { L.T("Короткий сигнал"), L.T("Две ноты"), L.T("Мягкий сигнал") }, settings.FeedbackTone); AdvancedField(feedback, L.T("Звук сохранения"), toneChoice, 344, 0, L.T("Выберите сигнал, который прозвучит после сохранения готового клипа. Его можно проверить кнопкой ниже."));
            feedbackVolume = new RangeBox(); AdvancedField(feedback, L.T("Громкость сигнала · %"), feedbackVolume, 344, 68, L.T("Меняет громкость сигнала сохранения. При 0% сигнала не слышно; громкость Windows не меняется."));
            saveNotice = new ToggleSwitch(); saveSound = new ToggleSwitch(); AdvancedToggle(feedback, saveNotice, L.T("Уведомление о сохранении"), 0, 128, L.T("Показывает уведомление Windows, когда клип успешно сохранён.")); AdvancedToggle(feedback, saveSound, L.T("Звук после сохранения"), 344, 128, L.T("Воспроизводит выбранный сигнал, когда клип успешно сохранён."));
            var listen = new ActionButton(); StyleButton(listen, L.T("Прослушать"), feedback, 344, 174, 150, 32, false); listen.Font = new Font("Segoe UI", 9); listen.Click += async delegate { listen.Enabled = false; try { await SaveFeedback.PlayAsync(toneChoice.SelectedIndex, feedbackVolume.Value); } finally { if (!listen.IsDisposed) listen.Enabled = true; } };

            var play = advancedGroups[6];
            gameList = new TextField { Text = settings.GameExecutables, MaxLength = 2000, BackColor = Theme.Card, ForeColor = Theme.Text, Font = new Font("Segoe UI", 10) };
            HelpLabel(play, L.T("Дополнительные игры"), 0, 0, L.T("Игры из Steam, Epic, Riot, GOG, Xbox, EA, Ubisoft и Rockstar распознаются по папке установки. Для остальных добавьте EXE; несколько имён разделяются точкой с запятой.")); AddInput(play, gameList, 0, 20, 536, L.T("Дополнительные игры")); gameList.Height = 34;
            var addGame = new ActionButton(); StyleButton(addGame, L.T("Добавить"), play, 548, 20, 110, 34, false); addGame.Click += delegate { PickGame(); };
            gameList.Leave += delegate { SaveGameList(); }; gameList.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { SaveGameList(); e.SuppressKeyPress = true; } };
            profileChoice = Choice(new[] { "Игра появится после запуска" }, 0); profileOwn = new ToggleSwitch(); profileWindow = new ToggleSwitch(); profileRate = new RangeBox { Minimum = 2, Maximum = 30 };
            profileDuration = Choice(DurationTitles, 1); profileSound = Choice(sound.Items.Select(item => item.ToString()).ToArray(), 0); profileFps = Choice(fps.Items.Select(item => item.ToString()).ToArray(), 0); profileResolution = Choice(ResolutionTitles, 0);
            AdvancedField(play, L.T("Игра"), profileChoice, 0, 78, L.T("Игра появляется в списке после первого запуска. Свою можно добавить выше.")); AdvancedToggle(play, profileOwn, L.T("Свои настройки"), 344, 100, L.T("Пока выключено, игра пишется с общими настройками. Когда включено, действуют значения ниже. Буфер переключится сам, когда откроется игра; прежние кадры при этом удаляются."));
            AdvancedField(play, L.T("Длительность буфера"), profileDuration, 0, 152, L.T("Сколько последних секунд хранить в этой игре.")); AdvancedField(play, L.T("Звук"), profileSound, 344, 152, L.T("Что записывать в этой игре. Громкость и микрофон берутся из раздела «Звук»."));
            AdvancedField(play, L.T("Частота кадров"), profileFps, 0, 218, L.T("30 кадров/с снижает нагрузку. 60 кадров/с делает движение плавнее, но требует больше ресурсов.")); AdvancedField(play, L.T("Разрешение"), profileResolution, 344, 218, L.T("Уменьшение до 1080p или 720p выполняет видеокарта, пропорции сохраняются."));
            AdvancedField(play, L.T("Битрейт · Мбит/с"), profileRate, 0, 284, L.T("Больше битрейт — меньше потерь в деталях, но крупнее клипы и временный буфер.")); AdvancedToggle(play, profileWindow, L.T("Только окно игры"), 344, 306, L.T("В записи будет только окно этой игры."));

            var system = advancedGroups[5]; checkUpdates = new ToggleSwitch(); closeTray = new ToggleSwitch(); minimized = new ToggleSwitch();
            AdvancedToggle(system, startup, L.T("Запускать с Windows"), 0, 0, L.T("Запускает ReplayLite вместе с Windows и сразу включает запись в фоне."));
            AdvancedToggle(system, checkUpdates, L.T("Проверять обновления автоматически"), 344, 0, L.T("Проверяет GitHub при запуске и раз в 5 минут. Кнопка подсветится, когда найдётся новая версия. Установка — по нажатию."));
            AdvancedToggle(system, closeTray, L.T("Закрывать в трей"), 0, 48, L.T("Крестик скрывает окно, а запись продолжается. Если выключить, крестик завершит приложение. Для полного выхода также есть пункт в трее.")); AdvancedToggle(system, minimized, L.T("Запускать свёрнутым"), 344, 48, L.T("При обычном запуске окно останется в трее. Запись сама не включится; автозапуск с Windows настраивается отдельно."));
            themeChoice = Choice(new[] { L.T("Мята · тёмная"), L.T("Океан · тёмная"), L.T("Лаванда · тёмная"), L.T("Светлая") }, Array.IndexOf(new[] { "mint", "ocean", "violet", "light" }, settings.Palette)); AdvancedField(system, L.T("Тема приложения"), themeChoice, 0, 96, L.T("Меняет фон, карточки, поля, кнопки и значки. Применяется сразу и сохраняется для следующего запуска."));
            languageChoice = Choice(new[] { L.T("Русский"), "English" }, settings.Language == "en" ? 1 : 0); AdvancedField(system, L.T("Язык приложения"), languageChoice, 344, 96, L.T("Меняет язык меню, подсказок и уведомлений. Текущая запись продолжится без перезапуска."));
            startupInfo.SetBounds(0, 166, 658, 46); system.Controls.Add(startupInfo);

            advancedNote = settingsNote; advancedNote.BackColor = Theme.Card; advancedNote.ForeColor = Theme.Muted; advancedNote.Font = new Font("Segoe UI", 8); advancedNote.SetBounds(20, 444, 510, 28); advancedOptions.Controls.Add(advancedNote);
            advancedReset = new ActionButton(); StyleButton(advancedReset, L.T("Сброс"), advancedOptions, 572, 440, 132, 32, false); advancedReset.Font = new Font("Segoe UI", 9); advancedReset.Click += delegate { ResetAdvancedSettings(); };
            Tip(advancedReset, L.T("Сбросить запись, звук, отклик, поведение окна и тему. Монитор, папка клипов, горячая клавиша и регистрация автозапуска сохраняются."));
            systemVolume.Value = settings.SystemVolume; microphoneVolume.Value = settings.MicrophoneVolume; freeSpace.Value = settings.FreeSpaceMb; storageLimit.Value = settings.StorageLimitGb; limitStorage.Checked = settings.LimitStorage; separateTracks.Checked = settings.SeparateTracks; feedbackVolume.Value = settings.FeedbackVolume;
            cursorCapture.Checked = settings.CaptureCursor; stopLowSpace.Checked = settings.StopWhenLowSpace; saveNotice.Checked = settings.SaveNotification; saveSound.Checked = settings.SaveSound;
            systemEnabled.Checked = settings.Audio == "both" || settings.Audio == "system"; microphoneEnabled.Checked = settings.Audio == "both" || settings.Audio == "microphone";
            checkUpdates.Checked = settings.CheckUpdatesOnStartup; closeTray.Checked = settings.CloseToTray; minimized.Checked = settings.StartMinimized;
            RefreshAudioChoices(); RefreshBufferFolder(); PreviewFilename(); windowOnly.Checked = settings.WindowOnly; RefreshProfiles();
            foreach (var select in new[] { microphoneDevice, containerChoice, codecChoice, resolutionChoice, controlChoice, themeChoice, toneChoice, languageChoice }) select.SelectedIndexChanged += AdvancedChanged;
            foreach (var range in new[] { systemVolume, microphoneVolume, freeSpace, feedbackVolume, storageLimit }) range.ValueCommitted += AdvancedChanged;
            foreach (var toggle in new[] { cursorCapture, stopLowSpace, saveNotice, saveSound, systemEnabled, microphoneEnabled, checkUpdates, closeTray, minimized, separateTracks, windowOnly }) toggle.CheckedChanged += AdvancedChanged;
            profileChoice.SelectedIndexChanged += delegate { if (!advancedSync) ShowProfile(); }; foreach (var select in new[] { profileDuration, profileSound, profileFps, profileResolution }) select.SelectedIndexChanged += ProfileChanged; profileOwn.CheckedChanged += ProfileChanged; profileWindow.CheckedChanged += ProfileChanged; profileRate.ValueCommitted += ProfileChanged;
            limitStorage.CheckedChanged += LimitStorageChanged;
            advancedScroll.AttachWheelHandlers(); advancedSync = false; if (uiScale != 1) { advancedOptions.Scale(new SizeF(uiScale, uiScale)); foreach (var tab in settingsTabs) tab.Scale(new SizeF(uiScale, uiScale)); } SelectSettingsTab(0); AdvancedInputs(recorder == null && !busy);
        }
        SelectBox Choice(string[] items, int index) { var choice = new SelectBox(); choice.Items.AddRange(items); choice.SelectedIndex = Math.Max(0, index); return choice; }
        void HelpLabel(Control parent, string text, int x, int y, string help)
        {
            var label = (ThemeLabel)LabelAt(parent, text, x, y, 314, 18, 9, false, Theme.Muted); label.HelpIcon = true; label.AccessibleName = text; label.Cursor = Cursors.Help; Tip(label, help);
        }
        void AdvancedField(Control parent, string text, Control input, int x, int y, string help)
        { HelpLabel(parent, text, x, y, help); AddInput(parent, input, x, y + 22, 314, text); input.Height = input is RangeBox ? 36 : 32; }
        void AdvancedToggle(Control parent, ToggleSwitch input, string text, int x, int y, string help)
        { input.Text = input.AccessibleName = text; input.HelpIcon = true; input.Font = new Font("Segoe UI", 9); input.BackColor = Theme.Card; input.ForeColor = Theme.Text; input.SetBounds(x, y, 314, 32); parent.Controls.Add(input); Tip(input, help); }
        void RefreshBufferFolder() { bufferFolder.Text = settings.BufferHome; Tip(bufferFolder, settings.BufferHome); }
        void PreviewFilename()
        {
            bool valid = Settings.ValidTemplate(filenameTemplate.Text); filenamePreview.ForeColor = valid ? Theme.Muted : Theme.Red;
            if (!valid) { filenamePreview.Text = L.T("Недопустимое имя или неизвестный токен — изменения не применены"); return; }
            var preview = new Settings { FilenameTemplate = filenameTemplate.Text, Display = settings.Display }; filenamePreview.Text = preview.ClipStem(DateTime.Now) + (containerChoice.SelectedIndex == 1 ? ".mkv" : ".mp4");
        }
        void SaveTemplate() { if (!Settings.ValidTemplate(filenameTemplate.Text)) { PreviewFilename(); return; } settings.FilenameTemplate = filenameTemplate.Text; AdvancedChanged(filenameTemplate, EventArgs.Empty); }
        static readonly string[] ResolutionTitles = { L.T("Исходное"), L.T("До 1920 × 1080"), L.T("До 1280 × 720") };
        void RefreshAudioChoices()
        { bool previous = advancedSync; advancedSync = true; try { FillAudioChoices(microphoneDevice, false, settings.MicrophoneDevice); } finally { advancedSync = previous; } }
        static void FillAudioChoices(SelectBox select, bool system, string id)
        { select.ClosePopup(); select.Items.Clear(); foreach (var choice in AudioChoice.Enumerate(system, id)) select.Items.Add(choice); select.SelectedIndex = select.Items.FindIndex(item => ((AudioChoice)item).Id == id); if (select.SelectedIndex < 0) select.SelectedIndex = 0; }
        void SelectSettingsTab(int tab)
        {
            CancelHotkeyCapture(); CloseSettingsPopups(); settingsTab = Math.Max(0, Math.Min(6, tab));
            for (int i = 0; i < 7; i++) { advancedGroups[i].Visible = i == settingsTab; settingsTabs[i].Fill = i == settingsTab ? Theme.Input : Theme.Background; settingsTabs[i].ForeColor = i == settingsTab ? Theme.Text : Theme.Muted; settingsTabs[i].Invalidate(); }
            advancedScroll.ContentHeight = (int)Math.Round(416 * uiScale); advancedScroll.ScrollTo(0);
            if (settingsTab == 6) RefreshProfiles();
            if (settingsTab == 3) RefreshAudioChoices(); if (settingsOpen) UpdateNavigation();
        }
        void ShowAdvanced(bool show) { if (advancedOptions == null) BuildAdvancedSettings(); advancedOptions.Visible = true; SelectSettingsTab(show ? 3 : settingsTab); UpdateNavigation(); }
        void CloseSettingsPopups()
        {
            foreach (var select in new[] { duration, fps, sound, display, microphoneDevice, containerChoice, codecChoice, resolutionChoice, controlChoice, themeChoice, toneChoice, languageChoice, libraryGame, librarySort, profileChoice, profileDuration, profileSound, profileFps, profileResolution }) if (select != null) select.ClosePopup();
        }
        void ScrollAdvancedGroup(int index) { SelectSettingsTab(index); }
        internal void PreviewAdvancedForDocs(int group) { testing = true; advancedPreviewGroup = Math.Max(0, Math.Min(6, group)); ShowSettings(true); SelectSettingsTab(advancedPreviewGroup); }
        internal void PositionAdvancedPreview() { SelectSettingsTab(advancedPreviewGroup); }
        void AdvancedInputs(bool enabled)
        {
            if (advancedOptions == null) return;
            for (int i = 0; i < 4; i++) advancedGroups[i].Enabled = enabled; advancedGroups[6].Enabled = enabled;
            advancedReset.Enabled = enabled; freeSpace.Enabled = enabled && stopLowSpace.Checked;
            systemVolume.Enabled = enabled && systemEnabled.Checked; microphoneDevice.Enabled = microphoneVolume.Enabled = enabled && microphoneEnabled.Checked;
            storageLimit.Enabled = enabled && limitStorage.Checked; separateTracks.Enabled = enabled && systemEnabled.Checked && microphoneEnabled.Checked;
            advancedNote.Text = enabled ? "" : L.T("Для изменения записи остановите буфер"); advancedNote.ForeColor = Theme.Muted;
        }
        void AdvancedChanged(object sender, EventArgs e)
        {
            if (advancedSync || released || closing) return;
            bool capture = sender != saveNotice && sender != saveSound && sender != toneChoice && sender != feedbackVolume && sender != themeChoice && sender != languageChoice && sender != checkUpdates && sender != closeTray && sender != minimized;
            if (capture && (recorder != null || busy)) return;
            if (capture)
            {
                settings.SystemDevice = ""; settings.MicrophoneDevice = ((AudioChoice)microphoneDevice.Items[microphoneDevice.SelectedIndex]).Id;
                settings.SystemVolume = systemVolume.Value; settings.MicrophoneVolume = microphoneVolume.Value; settings.FreeSpaceMb = freeSpace.Value; settings.StopWhenLowSpace = stopLowSpace.Checked; settings.CaptureCursor = cursorCapture.Checked; settings.SeparateTracks = separateTracks.Checked; settings.LimitStorage = limitStorage.Checked; settings.WindowOnly = windowOnly.Checked; settings.StorageLimitGb = storageLimit.Value;
                settings.Container = containerChoice.SelectedIndex == 1 ? "mkv" : "mp4"; settings.Codec = new[] { "h264", "hevc", "av1" }[codecChoice.SelectedIndex]; settings.Resolution = new[] { "native", "1080", "720" }[resolutionChoice.SelectedIndex]; settings.RateControl = controlChoice.SelectedIndex == 1 ? "vbr" : "cbr";
                advancedSync = true;
                try { sound.SelectedIndex = systemEnabled.Checked ? (microphoneEnabled.Checked ? 0 : 1) : (microphoneEnabled.Checked ? 3 : 2); }
                finally { advancedSync = false; }
                PreviewFilename();
            }
            settings.SaveNotification = saveNotice.Checked; settings.SaveSound = saveSound.Checked; settings.FeedbackVolume = feedbackVolume.Value; settings.FeedbackTone = toneChoice.SelectedIndex;
            if (settings.CheckUpdatesOnStartup != checkUpdates.Checked) nextUpdateCheck = checkUpdates.Checked ? DateTime.MinValue : DateTime.MaxValue;
            settings.CheckUpdatesOnStartup = checkUpdates.Checked; settings.CloseToTray = closeTray.Checked; settings.StartMinimized = minimized.Checked; settings.Language = languageChoice.SelectedIndex == 1 ? "en" : "ru"; L.SetLanguage(settings.Language);
            string palette = new[] { "mint", "ocean", "violet", "light" }[themeChoice.SelectedIndex]; if (settings.Palette != palette) { settings.Palette = palette; ApplyPalette(palette); }
            StopAnimations(); AdvancedInputs(recorder == null && !busy); if (testing) { if (recorder == null && !busy) ReadCaptureOptions(); return; }
            try { if (recorder == null && !busy) ReadCaptureOptions(); settings.Save(); advancedNote.ForeColor = Theme.Muted; advancedNote.Text = ""; }
            catch (Exception error) { advancedNote.ForeColor = Theme.Red; advancedNote.Text = L.T("Не удалось сохранить настройки"); Tip(advancedNote, error.Message); }
            if (capture) { UpdateOptionsSummary(); if (settingsTab == 6) ShowProfile(); }
        }
        void ResetAdvancedSettings()
        {
            if (recorder != null || busy) return;
            // One reset for all application preferences; folder, monitor, hotkey and Windows registration are retained to avoid changing external state.
            advancedSync = true;
            try
            {
                duration.SelectedIndex = 1; fps.SelectedIndex = 0; rate.Value = 8; systemEnabled.Checked = microphoneEnabled.Checked = true;
                microphoneDevice.SelectedIndex = 0; systemVolume.Value = microphoneVolume.Value = 100; cursorCapture.Checked = stopLowSpace.Checked = true;
                settings.BufferFolder = ""; RefreshBufferFolder(); freeSpace.Value = 128; containerChoice.SelectedIndex = codecChoice.SelectedIndex = resolutionChoice.SelectedIndex = controlChoice.SelectedIndex = themeChoice.SelectedIndex = toneChoice.SelectedIndex = 0;
                settings.FilenameTemplate = "Replay-{date}_{time}"; filenameTemplate.Text = settings.FilenameTemplate; feedbackVolume.Value = 60;
                saveNotice.Checked = checkUpdates.Checked = closeTray.Checked = true; saveSound.Checked = minimized.Checked = separateTracks.Checked = limitStorage.Checked = windowOnly.Checked = false; storageLimit.Value = 50; ResetHighlights(); foreach (var profile in settings.Profiles) profile.Enabled = false;
            }
            finally { advancedSync = false; }
            AdvancedChanged(advancedReset, EventArgs.Empty); RefreshProfiles(); UpdateOptionsSummary();
        }
        void ApplyPalette(string palette)
        {
            StopAnimations(); var before = new[] { Theme.Background, Theme.Card, Theme.Input, Theme.Border, Theme.Text, Theme.Muted, Theme.Accent, Theme.Red, Theme.Blue, Theme.AccentText };
            Theme.SetPalette(palette); var after = new[] { Theme.Background, Theme.Card, Theme.Input, Theme.Border, Theme.Text, Theme.Muted, Theme.Accent, Theme.Red, Theme.Blue, Theme.AccentText };
            Recolor(this, before, after); RebuildBranding(); WindowTheme.Apply(this);
            save.Fill = Theme.Accent; save.ForeColor = Theme.AccentText;
            badge.Set(badge.Text, trayState == TrayState.Recording ? Theme.Accent : trayState == TrayState.Saving ? Theme.Blue : trayState == TrayState.Error ? Theme.Red : Theme.Muted); badge.FinishAnimation();
            SyncActions(); if (advancedOptions != null) SelectSettingsTab(settingsTab); UpdateNavigation(); foreach (var card in clipCards.Concat(recentCards)) card.Repaint(); Invalidate(true);
        }
        static Color MapColor(Color value, Color[] before, Color[] after) { for (int i = 0; i < before.Length; i++) if (value.ToArgb() == before[i].ToArgb()) return after[i]; return value; }
        static void Recolor(Control root, Color[] before, Color[] after)
        {
            root.BackColor = MapColor(root.BackColor, before, after); root.ForeColor = MapColor(root.ForeColor, before, after);
            var button = root as ActionButton; if (button != null) { button.Fill = MapColor(button.Fill, before, after); button.FinishAnimation(); }
            foreach (Control child in root.Controls) Recolor(child, before, after);
        }
        IEnumerable<ActionButton> AllActionButtons(Control parent) { foreach (Control child in parent.Controls) { var button = child as ActionButton; if (button != null) yield return button; foreach (var nested in AllActionButtons(child)) yield return nested; } }
        async Task VerifyAdvancedSettingsForTest(StringBuilder report)
        {
            ShowSettings(true);
            for (int repeat = 0; repeat < 3; repeat++)
            {
                for (int tab = 0; tab < 7; tab++) { settingsTabs[tab].PerformClick(); if (!advancedGroups[tab].Visible || pageHeading.Text != settingsTitles[tab] || settingsBack.Visible) throw new Exception("Settings tab navigation failed."); VerifyControlBoundsForTest(settingsPage); }
                recordButton.PerformClick(); if (settingsPage.Visible || !recordingPage.Visible || pageHeading.Text != "Запись") throw new Exception("Sidebar navigation failed."); settingsGear.PerformClick();
            }
            Inputs(false); for (int i = 0; i < 4; i++) if (advancedGroups[i].Enabled) throw new Exception("Recording settings not locked."); if (!advancedGroups[4].Enabled || !advancedGroups[5].Enabled || advancedGroups[6].Enabled || advancedReset.Enabled) throw new Exception("Live preferences/reset policy failed."); Inputs(true);
            SelectSettingsTab(0); advancedScroll.ContentHeight = advancedScroll.Height + 44; advancedScroll.ScrollTo(int.MaxValue); if (advancedScroll.ScrollOffset <= 0) throw new Exception("Capture scroll unavailable."); advancedScroll.ScrollTo(0);
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            int previousReserve = freeSpace.Value;
            var wheel = new HandledMouseEventArgs(MouseButtons.None, 0, 5, 5, -120); typeof(Control).GetMethod("OnMouseWheel", flags).Invoke(freeSpace, new object[] { wheel });
            if (!wheel.Handled || advancedScroll.ScrollOffset != 44 || freeSpace.Value != previousReserve) throw new Exception("Wheel changed reserve or did not scroll.");
            var thumb = (Control)typeof(SettingsScrollPanel).GetField("thumb", flags).GetValue(advancedScroll);
            typeof(SettingsScrollThumb).GetField("dragOffset", flags).SetValue(thumb, 0); typeof(SettingsScrollThumb).GetMethod("DragTo", flags).Invoke(thumb, new object[] { thumb.Height });
            if (advancedScroll.ScrollOffset != 44) throw new Exception("Scrollbar drag failed."); advancedScroll.ScrollTo(0); advancedScroll.ContentHeight = 416;
            start.PreviewHover(true); if (ActiveAnimations != 0) throw new Exception("Hover starts a timer.");
            foreach (string palette in new[] { "ocean", "violet", "light", "mint" }) { ApplyPalette(palette); if (BackColor != Theme.Background) throw new Exception("Theme application failed."); }
            string oldName = settings.FilenameTemplate; filenameTemplate.Text = "../bad"; SaveTemplate(); if (settings.FilenameTemplate != oldName) throw new Exception("Invalid template applied."); filenameTemplate.Text = oldName;
            systemEnabled.Checked = false; microphoneEnabled.Checked = true; if (settings.Audio != "microphone") throw new Exception("Microphone-only failed."); systemEnabled.Checked = true;
            string file = Path.Combine(Settings.Home, "settings.txt"); bool existed = File.Exists(file); byte[] original = existed ? File.ReadAllBytes(file) : null;
            try
            {
                testing = false; containerChoice.SelectedIndex = 1; codecChoice.SelectedIndex = 1; resolutionChoice.SelectedIndex = 2; controlChoice.SelectedIndex = 1;
                filenameTemplate.Text = "Clip-{monitor}-{date}"; SaveTemplate(); systemVolume.EditForTest(63); microphoneVolume.EditForTest(27); systemEnabled.Checked = false;
                var loaded = Settings.Load(); if (loaded.Container != "mkv" || loaded.Codec != "hevc" || loaded.Resolution != "720" || loaded.RateControl != "vbr" || loaded.FilenameTemplate != filenameTemplate.Text || loaded.SystemVolume != 63 || loaded.MicrophoneVolume != 27 || loaded.Audio != "microphone") throw new Exception("Settings UI did not persist capture preferences.");
                recorder = new Recorder(settings); Inputs(false); checkUpdates.Checked = false; closeTray.Checked = false; minimized.Checked = true; feedbackVolume.EditForTest(17); toneChoice.SelectedIndex = 2; saveSound.Checked = true; themeChoice.SelectedIndex = 1;
                loaded = Settings.Load(); if (loaded.CheckUpdatesOnStartup || loaded.CloseToTray || !loaded.StartMinimized || loaded.FeedbackVolume != 17 || loaded.FeedbackTone != 2 || !loaded.SaveSound || loaded.Palette != "ocean" || loaded.Codec != "hevc") throw new Exception("Live preferences did not persist independently.");
                recorder.Dispose(); recorder = null; Inputs(true); ResetAdvancedSettings(); loaded = Settings.Load();
                if (loaded.Container != "mp4" || loaded.Codec != "h264" || loaded.Resolution != "native" || loaded.Palette != "mint" || !loaded.CloseToTray || loaded.StartMinimized || loaded.FeedbackVolume != 60 || loaded.SystemVolume != 100 || loaded.Audio != "both") throw new Exception("Single reset failed.");
            }
            finally { testing = true; if (recorder != null) { recorder.Dispose(); recorder = null; } Inputs(true); if (existed) File.WriteAllBytes(file, original); else if (File.Exists(file)) File.Delete(file); }
            using (var exitForm = new MainForm(false, true))
            {
                exitForm.settings.CloseToTray = false; exitForm.Show(); exitForm.Close(); await Task.Delay(50);
                if (!exitForm.released || !exitForm.quitting || exitForm.tray.Visible) throw new Exception("Close-to-exit preference failed.");
            }
            report.AppendLine("SEVEN_LABELED_TABS_BACK_HELP_THEMES_RECORDING_LOCK_AND_MIC_ONLY: PASS");
            report.AppendLine("SETTINGS_UI_AUTOSAVE_LIVE_PREFERENCES_SINGLE_RESET_CUSTOM_SCROLL_CLOSE_TO_EXIT: PASS");
            await VerifyFeaturesForTest(report); AdvancedSettingsTests.Run(report); await AdvancedSettingsTests.VerifyBehaviorAsync(report);
            SelectSettingsTab(0); ShowSettings(true);
        }
    }
}
