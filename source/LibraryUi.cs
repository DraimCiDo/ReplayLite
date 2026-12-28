using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayLite
{
    sealed class ClipCard : Control
    {
        internal const int BaseWidth = 218, BaseHeight = 190; const int Thumb = 122;
        readonly ClipEntry clip; readonly ActionButton star; Bitmap thumbnail; ClipPreview preview;
        internal event EventHandler Play, Locate, Copy, Delete, Rename, Star;
        public ClipCard(ClipEntry clip)
        {
            this.clip = clip; BackColor = Theme.Background; ForeColor = Theme.Text; Font = new Font("Segoe UI", 9); Size = new Size(BaseWidth, BaseHeight);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            star = AddButton("star", L.T("Избранное"), 6, () => Raise(Star));
            AddButton("pencil", L.T("Переименовать"), 48, () => Raise(Rename));
            AddButton("folder", L.T("Показать в папке"), 90, () => Raise(Locate));
            AddButton("copy", L.T("Копировать путь"), 132, () => Raise(Copy));
            AddButton("trash", L.T("В корзину"), 174, () => Raise(Delete));
            AccessibleName = clip.Name; RefreshStar();
        }
        void Raise(EventHandler handler) { if (handler != null) handler(this, EventArgs.Empty); }
        internal void RefreshStar() { star.ForeColor = clip.Favorite ? Theme.Accent : Theme.Muted; star.Fill = Theme.Card; star.Invalidate(); }
        internal void Repaint() { foreach (Control control in Controls) { var button = (ActionButton)control; button.Fill = button.BackColor = Theme.Card; button.ForeColor = Theme.Muted; } RefreshStar(); }
        ActionButton AddButton(string icon, string name, int x, Action action)
        { var button = new ActionButton { IconName = icon, AccessibleName = name, Fill = Theme.Card, ForeColor = Theme.Muted, BackColor = Theme.Card, Text = name }; button.SetBounds(x, 158, 38, 28); button.Click += delegate { action(); }; Controls.Add(button); return button; }
        internal void SetPreview(ClipPreview value)
        {
            preview = value; if (thumbnail != null) { thumbnail.Dispose(); thumbnail = null; }
            if (value != null && value.Image != null) using (var stream = new MemoryStream(value.Image)) using (var image = new Bitmap(stream)) thumbnail = new Bitmap(image);
            Invalidate();
        }
        int Px(int value) { return (int)Math.Round(value * Width / (float)BaseWidth); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Cursor = e.Y < Px(Thumb) ? Cursors.Hand : Cursors.Default; }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left && e.Y < Px(Thumb)) Raise(Play); }
        void Chip(Graphics graphics, string text, bool right, string icon = null)
        {
            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            int width = Math.Min(Px(136), TextRenderer.MeasureText(graphics, text, Font, Size, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + Px(icon == null ? 6 : 22)), height = Px(20); var bounds = new Rectangle(right ? Width - width - Px(7) : Px(7), icon != null ? Px(7) : Px(Thumb) - height - Px(6), width, height);
            using (var path = Theme.Round(bounds, 5)) using (var fill = new SolidBrush(Color.FromArgb(225, Theme.Background))) graphics.FillPath(fill, path);
            if (icon != null) { LucideAssets.Draw(graphics, icon, new Rectangle(bounds.X + Px(5), bounds.Y + Px(3), Px(14), Px(14)), Theme.Accent); bounds.X += Px(17); bounds.Width -= Px(17); }
            TextRenderer.DrawText(graphics, text, Font, bounds, Theme.Text, flags);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Background); e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; var area = new Rectangle(0, 0, Width, Px(Thumb));
            using (var path = Theme.Round(new RectangleF(.5f, .5f, Width - 1, Height - 1), 14)) using (var fill = new SolidBrush(Theme.Card)) using (var border = new Pen(Theme.Border))
            {
                e.Graphics.FillPath(fill, path); e.Graphics.SetClip(path); e.Graphics.SetClip(area, System.Drawing.Drawing2D.CombineMode.Intersect);
                if (thumbnail != null) { float scale = Math.Max(area.Width / (float)thumbnail.Width, area.Height / (float)thumbnail.Height), width = area.Width / scale, height = area.Height / scale; e.Graphics.DrawImage(thumbnail, area, (thumbnail.Width - width) / 2, (thumbnail.Height - height) / 2, width, height, GraphicsUnit.Pixel); }
                else using (var empty = new SolidBrush(Theme.Input)) e.Graphics.FillRectangle(empty, area);
                e.Graphics.ResetClip(); e.Graphics.DrawPath(border, path);
            }
            if (thumbnail == null) { LucideAssets.Draw(e.Graphics, "square-play", new Rectangle(Width / 2 - Px(14), Px(28), Px(28), Px(28)), Theme.Muted); TextRenderer.DrawText(e.Graphics, L.T(preview == null ? "Загружаем превью…" : "Превью недоступно"), Font, new Rectangle(Px(8), Px(60), Width - Px(16), Px(20)), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix); }
            if (!string.IsNullOrEmpty(clip.Game)) Chip(e.Graphics, clip.Game, false);
            if (clip.Kills > 0) Chip(e.Graphics, clip.Kills.ToString(), false, "mark-kill");
            if (preview != null && preview.Duration > 0) Chip(e.Graphics, ClipPlayer.Stamp(preview.Duration), true);
            TextRenderer.DrawText(e.Graphics, Path.GetFileNameWithoutExtension(clip.Name), Font, new Rectangle(Px(9), Px(125), Width - Px(18), Px(18)), Theme.Text, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(e.Graphics, clip.Modified.ToLocalTime().ToString("g") + " · " + (clip.Length / 1048576.0).ToString("0.0") + L.T(" МБ"), Font, new Rectangle(Px(9), Px(142), Width - Px(18), Px(17)), Theme.Muted, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
        protected override void Dispose(bool disposing) { if (disposing && thumbnail != null) thumbnail.Dispose(); base.Dispose(disposing); }
    }
    sealed class RenameForm : Form
    {
        readonly TextField field = new TextField();
        internal string Value { get { return field.Text; } }
        public RenameForm(string name)
        {
            Text = L.T("Переименовать повтор"); ClientSize = new Size(440, 128); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; Font = new Font("Segoe UI", 10); BackColor = Theme.Background; ForeColor = Theme.Text;
            field.MaxLength = 160; field.Text = name; field.Font = Font; field.BackColor = Theme.Background; field.SetBounds(20, 20, 400, 36); field.AccessibleName = L.T("Новое имя");
            var ok = new ActionButton { Text = L.T("Сохранить"), Fill = Theme.Accent, ForeColor = Theme.AccentText, BackColor = Theme.Background, DialogResult = DialogResult.OK }; ok.SetBounds(300, 74, 120, 36);
            var cancel = new ActionButton { Text = L.T("Отмена"), BackColor = Theme.Background, ForeColor = Theme.Text, DialogResult = DialogResult.Cancel }; cancel.SetBounds(170, 74, 120, 36);
            Controls.AddRange(new Control[] { field, cancel, ok }); AcceptButton = ok; CancelButton = cancel; HandleCreated += delegate { WindowTheme.Apply(this); };
        }
    }
    public sealed partial class MainForm
    {
        const int LibraryPageSize = 8;
        readonly ActionButton libraryButton = new ActionButton(); readonly Panel libraryPage = new Panel();
        readonly ClipPreviewCache clipCache = new ClipPreviewCache();
        ClipIndex clipIndex = new ClipIndex(Path.Combine(Settings.Home, "clips.tsv"));
        readonly List<ClipCard> clipCards = new List<ClipCard>();
        List<ClipEntry> allClips = new List<ClipEntry>(), clips = new List<ClipEntry>(); ThemeLabel libraryStatus, pageNumber; ActionButton libraryPrevious, libraryNext, libraryRefresh, libraryFavorites;
        TextField librarySearch; SelectBox libraryGame, librarySort; readonly List<string> libraryGames = new List<string>(); bool librarySync, favoritesOnly, highlightsView, libraryLimited; ThemeLabel libraryEmpty; float uiScale = 1;
        CancellationTokenSource libraryCancel; FileSystemWatcher libraryWatcher; System.Windows.Forms.Timer libraryDebounce, librarySearchDelay;
        Task libraryLoading = Task.FromResult(0); ClipPlayer player; int libraryGeneration, libraryIndex; bool libraryOpen, libraryBuilt, libraryOpeningPlayer;
        void BuildLibrary()
        {
            libraryBuilt = true; librarySearch = new TextField { BackColor = Theme.Background, ForeColor = Theme.Text, Font = new Font("Segoe UI", 10), AccessibleName = L.T("Поиск по имени или игре"), Placeholder = "Поиск по имени или игре" };
            librarySearch.SetBounds(0, 0, 270, 34); libraryPage.Controls.Add(librarySearch);
            libraryGame = Choice(new[] { L.T("Все игры") }, 0); libraryGame.AccessibleName = L.T("Игра"); libraryGame.BackColor = Theme.Background; libraryGame.SetBounds(282, 0, 180, 34); libraryPage.Controls.Add(libraryGame);
            librarySort = Choice(new[] { L.T("Сначала новые"), L.T("Сначала старые"), L.T("По размеру"), L.T("По имени") }, 0); librarySort.AccessibleName = L.T("Сортировка"); librarySort.BackColor = Theme.Background; librarySort.SetBounds(474, 0, 180, 34); libraryPage.Controls.Add(librarySort);
            highlights = new ToggleSwitch { Checked = settings.Highlights }; saveSeries = new ToggleSwitch { Checked = settings.SaveSeries, Enabled = settings.Highlights };
            AdvancedToggle(libraryPage, highlights, L.T("Отмечать убийства"), 0, 1, L.T("CS2, Dota 2 и League of Legends сами сообщают счёт, картинка и память игр не читаются. Для CS2 и Dota 2 в папку игры добавится небольшой файл; при выключении он удалится. Перезапустите игру после включения. Для Dota 2 добавьте в Steam параметр запуска -gamestateintegration."));
            AdvancedToggle(libraryPage, saveSeries, L.T("Сохранять серии"), 0, 1, L.T("Сохраняет повтор сам через 5 секунд после серии: три убийства за 15 секунд. После сохранения буфер начинается заново."));
            highlights.SetBounds(384, 1, 200, 32); saveSeries.SetBounds(606, 1, 196, 32); highlights.BackColor = saveSeries.BackColor = Theme.Background; highlights.CheckedChanged += HighlightToggled; saveSeries.CheckedChanged += HighlightToggled;
            libraryEmpty = new ThemeLabel { ForeColor = Theme.Muted, BackColor = Theme.Background, Font = new Font("Segoe UI", 11), TextAlign = ContentAlignment.MiddleCenter, Visible = false }; libraryEmpty.SetBounds(104, 196, 700, 60); libraryPage.Controls.Add(libraryEmpty);
            libraryFavorites = new ActionButton(); libraryRefresh = new ActionButton(); libraryPrevious = new ActionButton(); libraryNext = new ActionButton();
            IconButton(libraryFavorites, "star", L.T("Только избранное"), 782, 0); IconButton(openFolder, "folder", L.T("Открыть папку"), 826, 0); IconButton(libraryRefresh, "refresh-cw", L.T("Обновить"), 870, 0);
            IconButton(libraryPrevious, "chevron-left", L.T("Предыдущая страница"), 748, 450); IconButton(libraryNext, "chevron-right", L.T("Следующая страница"), 870, 450);
            libraryStatus = new ThemeLabel { ForeColor = Theme.Muted, Font = new Font("Segoe UI", 9), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft }; libraryStatus.SetBounds(0, 450, 730, 34); libraryPage.Controls.Add(libraryStatus);
            pageNumber = new ThemeLabel { ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 9) }; pageNumber.SetBounds(788, 450, 80, 34); libraryPage.Controls.Add(pageNumber);
            openFolder.Click += delegate { try { OpenFolder(); } catch (Exception error) { libraryStatus.Text = error.Message; } }; libraryRefresh.Click += delegate { libraryLoading = ReloadLibrary(); };
            libraryPrevious.Click += delegate { if (libraryIndex > 0) { libraryIndex--; libraryLoading = LoadLibraryPage(); } }; libraryNext.Click += delegate { if ((libraryIndex + 1) * LibraryPageSize < clips.Count) { libraryIndex++; libraryLoading = LoadLibraryPage(); } };
            libraryFavorites.Click += delegate { favoritesOnly = !favoritesOnly; libraryFavorites.ForeColor = favoritesOnly ? Theme.Accent : Theme.Text; libraryFavorites.Invalidate(); ApplyLibraryFilter(); };
            libraryGame.SelectedIndexChanged += delegate { ApplyLibraryFilter(); }; librarySort.SelectedIndexChanged += delegate { ApplyLibraryFilter(); };
            librarySearchDelay = new System.Windows.Forms.Timer { Interval = 250 }; librarySearchDelay.Tick += delegate { librarySearchDelay.Stop(); ApplyLibraryFilter(); }; librarySearch.TextChanged += delegate { librarySearchDelay.Stop(); librarySearchDelay.Start(); };
            libraryDebounce = new System.Windows.Forms.Timer { Interval = 350 }; libraryDebounce.Tick += delegate { libraryDebounce.Stop(); if (libraryOpen && Visible && player == null) libraryLoading = ReloadLibrary(); };
            float factor = libraryPage.Width / 908f; if (Math.Abs(factor - 1) > .01) foreach (Control control in libraryPage.Controls) control.Scale(new SizeF(factor, factor));
        }
        void IconButton(ActionButton button, string icon, string name, int x, int y)
        { StyleButton(button, "", libraryPage, x, y, 38, 34, false); button.IconName = icon; button.AccessibleName = name; Tip(button, name); }
        void ShowEmptyText() { libraryEmpty.Text = allClips.Count == 0 ? L.T("Повторов пока нет. Сохраните первый клип или перетащите сюда видео.") : highlightsView && !allClips.Exists(clip => clip.Kills > 0) ? L.T(settings.Highlights ? "Хайлайтов пока нет. Они появятся после матча в CS2, Dota 2 или League of Legends." : "Хайлайтов пока нет. Включите «Отмечать убийства» и сыграйте в CS2, Dota 2 или League of Legends.") : L.T("Ничего не найдено. Измените поиск или фильтр."); }
        void ArrangeLibrary()
        {
            librarySort.Visible = libraryFavorites.Visible = !highlightsView; highlights.Visible = saveSeries.Visible = highlightsView; libraryEmpty.Visible = clips.Count == 0;
            float factor = libraryPage.Width / 908f; librarySearch.Width = (int)Math.Round((highlightsView ? 200 : 270) * factor); libraryGame.Left = (int)Math.Round((highlightsView ? 212 : 282) * factor); libraryGame.Width = (int)Math.Round((highlightsView ? 148 : 180) * factor);
        }
        void ShowLibrary(bool highlightsOnly = false)
        {
            CancelHotkeyCapture(); CloseSettingsPopups(); CancelRecent(); if (libraryOpen && player != null) { DropPlayer(); foreach (Control control in libraryPage.Controls) control.Visible = true; } if (highlightsView != highlightsOnly) { highlightsView = highlightsOnly; libraryIndex = 0; } if (!libraryBuilt) BuildLibrary();
            settingsOpen = false; libraryOpen = true;
            settingsPage.Visible = recordingPage.Visible = false; libraryPage.Visible = true; UpdateNavigation(); ArrangeLibrary();
            StartLibraryWatcher(); libraryLoading = ReloadLibrary();
        }
        void ApplyLibraryFilter()
        {
            if (librarySync || !libraryOpen || player != null || released) return; libraryIndex = 0; FilterClips(); libraryLoading = LoadLibraryPage();
        }
        void FilterClips()
        { clips = ClipLibrary.Filter(allClips, librarySearch.Text, libraryGame.SelectedIndex <= 0 ? null : libraryGames[libraryGame.SelectedIndex - 1], favoritesOnly && !highlightsView, highlightsView ? 0 : librarySort.SelectedIndex, highlightsView); }
        void RefreshLibraryGames()
        {
            var found = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase); foreach (var clip in allClips) if (!string.IsNullOrEmpty(clip.Game)) found.Add(clip.Game);
            var next = new List<string>(found); bool same = next.Count == libraryGames.Count; for (int i = 0; same && i < next.Count; i++) same = next[i] == libraryGames[i]; if (same) return;
            string selected = libraryGame.SelectedIndex <= 0 ? null : libraryGames[libraryGame.SelectedIndex - 1]; librarySync = true;
            try { libraryGame.ClosePopup(); libraryGames.Clear(); libraryGames.AddRange(next); libraryGame.Items.Clear(); libraryGame.Items.Add(L.T("Все игры")); foreach (string game in next) libraryGame.Items.Add(game); libraryGame.SelectedIndex = selected == null ? 0 : next.IndexOf(selected) + 1; }
            finally { librarySync = false; }
        }
        void RegisterClip(string path, string game, int kills)
        {
            var index = clipIndex; long limit = settings.LimitStorage ? settings.StorageLimitGb * 1073741824L : 0;
            Task.Run(delegate { try { index.Register(path, game, kills); if (limit > 0) index.Enforce(limit, path); } catch (IOException) { } catch (UnauthorizedAccessException) { } QueueLibraryRefresh(); });
        }
        void ToggleFavorite(ClipCard card, ClipEntry entry) { ClipAction(entry, delegate { clipIndex.SetFavorite(entry, !entry.Favorite); card.RefreshStar(); }); }
        void RenameClip(ClipEntry entry, string name = null)
        {
            if (name == null) using (var dialog = new RenameForm(Path.GetFileNameWithoutExtension(entry.Name))) { if (dialog.ShowDialog(this) != DialogResult.OK) return; name = dialog.Value.Trim(); }
            CancelLibraryLoad(); ClipAction(entry, delegate { string target = clipIndex.Rename(entry, name); if (string.Equals(lastReplay, entry.Path, StringComparison.OrdinalIgnoreCase)) lastReplay = target; libraryLoading = ReloadClips(); });
        }
        void CancelLibraryLoad() { libraryGeneration++; if (libraryCancel != null) libraryCancel.Cancel(); }
        void StopLibraryWatcher() { if (libraryWatcher != null) { libraryWatcher.Dispose(); libraryWatcher = null; } if (libraryDebounce != null) libraryDebounce.Stop(); }
        void StartLibraryWatcher()
        {
            StopLibraryWatcher(); if (!libraryOpen || !Visible || !Directory.Exists(settings.Folder)) return;
            try
            {
                libraryWatcher = new FileSystemWatcher(settings.Folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite, IncludeSubdirectories = false };
                FileSystemEventHandler changed = delegate(object sender, FileSystemEventArgs e) { if (e.Name == null || e.Name.IndexOf(".partial.", StringComparison.OrdinalIgnoreCase) < 0) QueueLibraryRefresh(); };
                libraryWatcher.Created += changed; libraryWatcher.Deleted += changed; libraryWatcher.Changed += changed; libraryWatcher.Renamed += delegate { QueueLibraryRefresh(); }; libraryWatcher.Error += delegate { QueueLibraryRefresh(); }; libraryWatcher.EnableRaisingEvents = true;
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
        }
        int refreshPosted;
        void QueueLibraryRefresh()
        {
            if (released || closing || !IsHandleCreated || Interlocked.CompareExchange(ref refreshPosted, 1, 0) != 0) return;
            try { BeginInvoke(new Action(delegate { Interlocked.Exchange(ref refreshPosted, 0); if (libraryOpen && Visible && player == null) { libraryDebounce.Stop(); libraryDebounce.Start(); } else RefreshRecent(); })); }
            catch (InvalidOperationException) { Interlocked.Exchange(ref refreshPosted, 0); }
        }
        void ClearClipCards() { ClearCards(clipCards, libraryPage); }
        async Task ReloadLibrary()
        {
            if (!libraryOpen || player != null || released) return; StartLibraryWatcher(); CancelLibraryLoad(); var cancellation = new CancellationTokenSource(); libraryCancel = cancellation; int id = libraryGeneration; libraryStatus.Text = L.T("Читаем папку повторов…");
            try
            {
                var scan = await ClipLibrary.ScanAsync(settings.Folder, cancellation.Token);
                if (!libraryOpen || released || id != libraryGeneration) return;
                var index = clipIndex; await Task.Run(delegate { try { index.Apply(scan.Clips); } catch (IOException) { } catch (UnauthorizedAccessException) { } }); if (!libraryOpen || released || id != libraryGeneration) return;
                allClips = scan.Clips; libraryLimited = scan.Limited; RefreshLibraryGames(); FilterClips(); libraryIndex = Math.Min(libraryIndex, Math.Max(0, (clips.Count - 1) / LibraryPageSize));
                await LoadLibraryPage();
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (libraryOpen && !released && id == libraryGeneration) { ClearClipCards(); allClips.Clear(); clips.Clear(); libraryPrevious.Enabled = libraryNext.Enabled = false; pageNumber.Text = ""; libraryStatus.Text = L.T("Не удалось открыть папку: ") + error.Message; } }
            finally { if (libraryCancel == cancellation) libraryCancel = null; cancellation.Dispose(); }
        }
        async Task LoadLibraryPage()
        {
            CancelLibraryLoad(); var cancellation = new CancellationTokenSource(); libraryCancel = cancellation; int id = libraryGeneration; ClearClipCards();
            libraryPrevious.Enabled = libraryIndex > 0; libraryNext.Enabled = (libraryIndex + 1) * LibraryPageSize < clips.Count;
            pageNumber.Text = (libraryIndex + 1) + " / " + Math.Max(1, (clips.Count + LibraryPageSize - 1) / LibraryPageSize);
            ShowEmptyText(); libraryEmpty.Visible = clips.Count == 0; libraryStatus.Text = allClips.Count == 0 ? "" : clips.Count == 0 ? "" : string.Format(L.T("Клипы {0}–{1} из {2}"), libraryIndex * LibraryPageSize + 1, Math.Min(clips.Count, (libraryIndex + 1) * LibraryPageSize), clips.Count) + (libraryLimited ? L.T(" · показана часть папки") : "");
            try
            {
                var shown = clips.GetRange(libraryIndex * LibraryPageSize, Math.Max(0, Math.Min(LibraryPageSize, clips.Count - libraryIndex * LibraryPageSize)));
                for (int i = 0; i < shown.Count; i++) AddCard(shown[i], libraryPage, clipCards, i, 46);
                await LoadPreviews(clipCards, shown, cancellation.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (libraryOpen && !released && id == libraryGeneration) libraryStatus.Text = error.Message; }
            finally { if (libraryCancel == cancellation) libraryCancel = null; cancellation.Dispose(); }
        }
        void ClipAction(ClipEntry entry, Action action)
        { try { if (!ClipLibrary.SameFile(entry)) throw new IOException(L.T("Клип изменён или удалён. Обновите список.")); action(); } catch (Exception error) { if (libraryOpen) libraryStatus.Text = error.Message; else stateDetail.Text = error.Message; } }
        async Task OpenClip(ClipEntry entry)
        {
            if (!libraryOpen || player != null || libraryOpeningPlayer) return; libraryOpeningPlayer = true; CancelLibraryLoad(); libraryDebounce.Stop(); StopLibraryWatcher(); ClipPreview preview;
            var cancellation = new CancellationTokenSource(); libraryCancel = cancellation; int id = libraryGeneration;
            try
            {
                if (!clipCache.TryGet(entry, out preview)) preview = await ClipLibrary.Preview(entry, cancellation.Token);
                if (!libraryOpen || released || id != libraryGeneration) return;
                CloseSettingsPopups(); foreach (Control control in libraryPage.Controls) control.Visible = false;
                player = new ClipPlayer(entry, preview); player.SetBounds(0, 0, libraryPage.Width, libraryPage.Height); player.ScaleContent(libraryPage.Width / 908f); libraryPage.Controls.Add(player); player.Saved += (path, kills) => RegisterClip(path, entry.Game, kills); player.Step += direction => { var pending = StepClip(direction); }; foreach (var button in player.IconButtons) Tip(button, button.AccessibleName); UpdateNavigation(); Tip(pageHeading, entry.Name); player.FocusPlay(); await player.PlayAsync();
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (!released && libraryOpen) libraryStatus.Text = error.Message; }
            finally { libraryOpeningPlayer = false; if (libraryCancel == cancellation) libraryCancel = null; cancellation.Dispose(); if (libraryOpen && player == null) StartLibraryWatcher(); }
        }
        void ClosePlayer()
        { if (player == null) return; DropPlayer(); foreach (Control control in libraryPage.Controls) control.Visible = true; ArrangeLibrary(); UpdateNavigation(); StartLibraryWatcher(); libraryLoading = ReloadLibrary(); }
        void CloseLibrary()
        { libraryOpen = false; CancelLibraryLoad(); StopLibraryWatcher(); if (librarySearchDelay != null) librarySearchDelay.Stop(); if (player != null) { DropPlayer(); foreach (Control control in libraryPage.Controls) control.Visible = true; } libraryPage.Visible = false; }
        void DropPlayer()
        { player.Pause(); foreach (var button in player.IconButtons) { localizedTips.Remove(button); tips.SetToolTip(button, null); } libraryPage.Controls.Remove(player); player.Dispose(); player = null; localizedTips.Remove(pageHeading); tips.SetToolTip(pageHeading, null); }
        CancellationTokenSource importCancel; Task importing = Task.FromResult(0);
        static List<string> DroppedVideos(IDataObject data)
        { var found = new List<string>(); var files = data.GetDataPresent(DataFormats.FileDrop) ? data.GetData(DataFormats.FileDrop) as string[] : null; if (files != null) foreach (string file in files) if (ClipImport.Accepts(file)) found.Add(file); return found; }
        protected override void OnDragEnter(DragEventArgs e)
        { e.Effect = importCancel == null && !closing && !updating && !released && (e.AllowedEffect & DragDropEffects.Copy) != 0 && DroppedVideos(e.Data).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None; base.OnDragEnter(e); }
        protected override void OnDragDrop(DragEventArgs e)
        { base.OnDragDrop(e); var files = DroppedVideos(e.Data); if (importCancel != null || closing || updating || released || files.Count == 0) return; importing = ImportAsync(files); }
        void CancelImport() { if (importCancel != null) importCancel.Cancel(); }
        async Task ImportAsync(List<string> files)
        {
            var cancellation = importCancel = new CancellationTokenSource(); int added = 0, known = 0, failed = 0; string failure = null, target = settings.Folder; long reserve = Math.Max(128, settings.FreeSpaceMb) * 1048576L;
            try
            {
                ShowLibrary(); await libraryLoading;
                for (int i = 0; i < files.Count; i++)
                {
                    string file = files[i], name = Path.GetFileName(file), count = files.Count > 1 ? " (" + (i + 1) + "/" + files.Count + ")" : "";
                    var progress = new Progress<int>(percent => { if (importCancel == cancellation && !released && libraryOpen) libraryStatus.Text = string.Format(L.T("Добавляем {0}{1} · {2}%"), name, count, percent); });
                    try { if (await Task.Run(() => ClipImport.CopyAsync(file, target, reserve, progress, cancellation.Token))) added++; else known++; }
                    catch (OperationCanceledException) { return; }
                    catch (Exception error) { failed++; if (failure == null) failure = name + " — " + error.Message; }
                    if (released || closing) return;
                }
                if (libraryOpen && player == null) { libraryLoading = ReloadLibrary(); await libraryLoading; libraryDebounce.Stop(); }
                if (released) return; var parts = new List<string>(); if (added > 0) parts.Add(L.T("Добавлено видео: ") + added); if (known > 0) parts.Add(L.T("Уже в папке: ") + known); if (failed > 0) parts.Add(L.T("Не добавлено: ") + failed + " (" + failure + ")");
                (libraryOpen ? (Control)libraryStatus : stateDetail).Text = string.Join(" · ", parts);
            }
            finally { importCancel = null; cancellation.Dispose(); }
        }
        void LibraryVisibilityChanged()
        { if (!Visible || WindowState == FormWindowState.Minimized) { CancelRecent(); CancelLibraryLoad(); StopLibraryWatcher(); if (player != null) player.Pause(); } else if (libraryOpen) { StartLibraryWatcher(); if (player == null) libraryLoading = ReloadLibrary(); } else RefreshRecent(); }
        void DisposeLibrary()
        { CancelImport(); CloseLibrary(); CancelRecent(); ClearClipCards(); ClearCards(recentCards, recordingPage); clipCache.Clear(); if (libraryDebounce != null) libraryDebounce.Dispose(); if (librarySearchDelay != null) librarySearchDelay.Dispose(); }
    }
}
