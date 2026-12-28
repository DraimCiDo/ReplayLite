using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayLite
{
    public sealed partial class MainForm
    {
        static readonly string[] AudioModes = { "both", "system", "none", "microphone" }, Resolutions = { "native", "1080", "720" };
        const int RecentCount = 4;
        readonly CardPanel dock = new CardPanel(); readonly IconBadge gameBadge = new IconBadge("gamepad-2"), autoBadge = new IconBadge("video"); readonly ActionButton highlightsButton = new ActionButton(), gameSetup = new ActionButton(), allReplays = new ActionButton();
        readonly Label gameTitle = new ThemeLabel(), recentEmpty = new ThemeLabel(); readonly List<ClipCard> recentCards = new List<ClipCard>();
        CancellationTokenSource recentCancel; Task recentLoading = Task.FromResult(0); string recentKey = ""; bool previewRecent;
        void BuildHome()
        {
            var now = Card(recordingPage, 0, 0, 380, 190); gameBadge.BackColor = autoBadge.BackColor = Theme.Card; gameBadge.SetBounds(20, 18, 44, 44); now.Controls.Add(gameBadge);
            gameTitle.SetBounds(20, 76, 340, 28); gameTitle.Font = new Font("Segoe UI", 13, FontStyle.Bold); gameTitle.ForeColor = Theme.Text; gameTitle.BackColor = Theme.Card; gameTitle.AutoEllipsis = true; now.Controls.Add(gameTitle);
            gameStatus.SetBounds(20, 105, 340, 20); gameStatus.Font = new Font("Segoe UI", 9); gameStatus.ForeColor = Theme.Muted; gameStatus.BackColor = Theme.Card; gameStatus.AutoEllipsis = true; now.Controls.Add(gameStatus);
            videoSummary.SetBounds(20, 134, 340, 38); videoSummary.Font = new Font("Segoe UI", 9); videoSummary.ForeColor = Theme.Text; videoSummary.BackColor = Theme.Card; videoSummary.AutoEllipsis = true; now.Controls.Add(videoSummary);
            StyleButton(gameSetup, "", now, 324, 18, 38, 38, false); gameSetup.Radius = 19; gameSetup.IconName = "settings"; gameSetup.AccessibleName = L.T("Настроить игру"); Tip(gameSetup, L.T("Настроить игру")); gameSetup.Click += delegate { OpenGameSettings(); };
            var auto = Card(recordingPage, 392, 0, 284, 190); autoBadge.SetBounds(20, 18, 44, 44); auto.Controls.Add(autoBadge); LabelAt(auto, L.T("Буфер включится, когда откроется игра, и выключится через минуту после выхода."), 20, 118, 244, 54, 9, false, Theme.Muted);
            autoGame.Text = autoGame.AccessibleName = L.T("Включать запись с игрой"); autoGame.Checked = settings.AutoGame; autoGame.Font = new Font("Segoe UI", 9, FontStyle.Bold); autoGame.BackColor = Theme.Card; autoGame.ForeColor = Theme.Text; autoGame.HelpIcon = true; autoGame.SetBounds(20, 78, 246, 32); auto.Controls.Add(autoGame);
            Tip(autoGame, L.T("Когда на экране появится игра, буфер включится сам. Через минуту после выхода из неё он выключится. Включённая вручную запись не останавливается."));
            autoGame.CheckedChanged += delegate
            {
                bool previous = settings.AutoGame; settings.AutoGame = autoGame.Checked; if (previous == settings.AutoGame) return; autoBadge.Active = autoGame.Checked;
                if (!testing) try { settings.Save(); } catch (Exception error) { settings.AutoGame = previous; autoGame.Checked = autoBadge.Active = previous; gameStatus.Text = L.T("Не удалось сохранить: ") + error.Message; return; }
                if (settings.AutoGame && games != null) { handledGame = 0; games.CheckNow(); }
            };
            var load = Card(recordingPage, 688, 0, 220, 190); Metric(load, cpuValue, L.T("Процессор"), 16); Metric(load, ramValue, L.T("Память"), 50); Metric(load, diskValue, L.T("Буфер на диске"), 84); diskValue.Text = L.T("0 МБ");
            markStatus.SetBounds(18, 134, 188, 38); markStatus.Font = new Font("Segoe UI", 8.5f); markStatus.ForeColor = Theme.Muted; markStatus.BackColor = Theme.Card; load.Controls.Add(markStatus);
            var title = LabelAt(recordingPage, L.T("Последние повторы"), 0, 208, 500, 28, 11, true, Theme.Text); title.BackColor = Theme.Background; title.TextAlign = ContentAlignment.MiddleLeft;
            StyleButton(allReplays, L.T("Все повторы"), recordingPage, 778, 204, 130, 32, false); allReplays.Radius = 16; allReplays.Font = new Font("Segoe UI", 9); allReplays.Click += delegate { ShowLibrary(); };
            recentEmpty.SetBounds(0, 330, 908, 30); recentEmpty.TextAlign = ContentAlignment.MiddleCenter; recentEmpty.Font = new Font("Segoe UI", 10); recentEmpty.ForeColor = Theme.Muted; recentEmpty.BackColor = Theme.Background; recentEmpty.Text = L.T("Повторов пока нет. Сохраните первый клип."); recordingPage.Controls.Add(recentEmpty);
        }
        bool HomeVisible { get { return recordingPage.Visible && !libraryOpen && !settingsOpen && Visible && WindowState != FormWindowState.Minimized && !closing && !released; } }
        void CancelRecent() { if (recentCancel != null) recentCancel.Cancel(); }
        void RefreshRecent() { if (HomeVisible && (!testing || previewRecent)) recentLoading = LoadRecent(); }
        async Task LoadRecent()
        {
            CancelRecent(); var cancellation = new CancellationTokenSource(); recentCancel = cancellation;
            try
            {
                var scan = await ClipLibrary.ScanAsync(settings.Folder, cancellation.Token); var index = clipIndex; await Task.Run(delegate { try { index.Apply(scan.Clips); } catch (IOException) { } catch (UnauthorizedAccessException) { } });
                if (cancellation.IsCancellationRequested || !HomeVisible) return;
                var latest = scan.Clips.OrderByDescending(clip => clip.Modified).Take(RecentCount).ToList(); string key = L.Language + string.Join("|", latest.Select(clip => clip.Path + clip.Length + clip.Favorite + clip.Kills)); recentEmpty.Visible = latest.Count == 0;
                if (key != recentKey) { ClearCards(recentCards, recordingPage); recentKey = key; for (int i = 0; i < latest.Count; i++) AddCard(latest[i], recordingPage, recentCards, i, 248); }
                else return;
                try { await LoadPreviews(recentCards, latest, cancellation.Token); } catch (OperationCanceledException) { recentKey = ""; throw; }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { recentEmpty.Visible = recentCards.Count == 0; } catch (UnauthorizedAccessException) { recentEmpty.Visible = recentCards.Count == 0; }
            finally { if (recentCancel == cancellation) recentCancel = null; cancellation.Dispose(); }
        }
        ClipCard AddCard(ClipEntry entry, Panel page, List<ClipCard> cards, int slot, int top)
        {
            float factor = page.Width / 908f; var card = new ClipCard(entry); card.Scale(new SizeF(factor, factor));
            card.SetBounds((int)Math.Round(slot % 4 * 230 * factor), (int)Math.Round((top + slot / 4 * 202) * factor), (int)Math.Round(ClipCard.BaseWidth * factor), (int)Math.Round(ClipCard.BaseHeight * factor)); page.Controls.Add(card); card.BringToFront(); cards.Add(card);
            card.Play += async delegate { if (!libraryOpen) { ShowLibrary(); await libraryLoading; } await OpenClip(entry); };
            card.Locate += delegate { ClipAction(entry, () => System.Diagnostics.Process.Start("explorer.exe", "/select," + Recorder.Quote(entry.Path))); };
            card.Copy += delegate { ClipAction(entry, () => Clipboard.SetText(entry.Path)); };
            card.Delete += delegate { DeleteClip(entry); }; card.Rename += delegate { RenameClip(entry); }; card.Star += delegate { ToggleFavorite(card, entry); };
            foreach (Control button in card.Controls) Tip(button, button.AccessibleName); Tip(card, entry.Name); return card;
        }
        async Task LoadPreviews(List<ClipCard> cards, List<ClipEntry> entries, CancellationToken token)
        {
            var pending = cards.ToArray();
            for (int i = 0; i < pending.Length; i++)
            {
                ClipPreview preview;
                try { if (!clipCache.TryGet(entries[i], out preview)) { preview = await ClipLibrary.Preview(entries[i], token); clipCache.Add(entries[i], preview); } }
                catch (IOException error) { preview = new ClipPreview { Error = error.Message }; }
                token.ThrowIfCancellationRequested(); if (released || pending[i].IsDisposed) return; pending[i].SetPreview(preview);
            }
        }
        void ClearCards(List<ClipCard> cards, Panel page) { foreach (var card in cards) { foreach (Control button in card.Controls) { localizedTips.Remove(button); tips.SetToolTip(button, null); } localizedTips.Remove(card); tips.SetToolTip(card, null); page.Controls.Remove(card); card.Dispose(); } cards.Clear(); }
        Task ReloadClips() { if (libraryOpen) return ReloadLibrary(); RefreshRecent(); return recentLoading; }
        void OpenGameSettings()
        { ShowSettings(true); SelectSettingsTab(6); var profile = settings.Profile(GamePath); if (profile != null) SelectProfile(profile); }
    }
}
