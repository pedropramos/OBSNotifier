using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace OBSNotifier.Lite
{
    public partial class NvidiaNotificationWindow : Window
    {
        const double default_window_width = 380;
        const double default_window_height = 120;
        const double max_thumb_width = 112;
        const double max_thumb_height = 88;
        const uint default_duration = 3000;
        const uint video_duration = 5500;
        const int preview_fps = 10;
        const int preview_seconds = 20;
        const int preview_speed = 4;

        NvidiaCustomAnimationConfig currentParams;

        DeferredAction close_delay;
        BeginStoryboard anim_nv;

        bool animationCompleted = false;
        bool storyboardPaused = false;

        CancellationTokenSource previewCts = null;
        BitmapSource[] previewFrames = null;
        DispatcherTimer previewTimer = null;
        DispatcherTimer holdTimer = null;
        int previewFrameIndex = 0;

        public NvidiaNotificationWindow()
        {
            InitializeComponent();

            anim_nv = (Resources["nvidia_anim"] as BeginStoryboard);
            currentParams = new NvidiaCustomAnimationConfig();

            close_delay = new DeferredAction(() => Close(), 200, this);

            ApplyStaticLayout();
        }

        void UpdateThumbnailFrame(BitmapSource image)
        {
            double width = max_thumb_width;
            double height = max_thumb_height;
            if (image != null && image.PixelWidth > 0 && image.PixelHeight > 0)
            {
                double aspect = (double)image.PixelWidth / image.PixelHeight;
                if (aspect > max_thumb_width / max_thumb_height)
                {
                    width = max_thumb_width;
                    height = max_thumb_width / aspect;
                }
                else
                {
                    height = max_thumb_height;
                    width = max_thumb_height * aspect;
                }
            }
            b_thumb.Width = width;
            b_thumb.Height = height;
        }

        void ApplyStaticLayout()
        {
            g_back.Background = currentParams.BackgroundColor;
            g_front.Background = currentParams.ForegroundColor;
            l_title.Foreground = currentParams.TextColor;

            Width = default_window_width;
            Height = default_window_height;
            g_front.Width = default_window_width - currentParams.LineWidth;

            var workArea = SystemParameters.WorkArea;
            double offsetY = (workArea.Height - Height) * 0.1;
            Left = workArea.Right - Width;
            Top = workArea.Top + offsetY;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            var hwnd = this.GetHandle();
            UtilsWinApi.SetWindowIgnoreFocus(hwnd, true);
            UtilsWinApi.SetWindowTopmost(hwnd, true);
            UtilsWinApi.SetWindowIgnoreMouse(hwnd, false);
        }

        protected override void OnClosed(EventArgs e)
        {
            CancelPreview();
            StopAnimNV();
            close_delay.Dispose();
            close_delay = null;

            base.OnClosed(e);
        }

        void CancelPreview()
        {
            if (previewCts != null)
            {
                try { previewCts.Cancel(); } catch { }
                previewCts = null;
            }
            StopPreviewTimer();
            StopHoldTimer();
            previewFrames = null;
        }

        void StopPreviewTimer()
        {
            if (previewTimer != null)
            {
                previewTimer.Stop();
                previewTimer.Tick -= PreviewTimer_Tick;
                previewTimer = null;
            }
        }

        void StopHoldTimer()
        {
            if (holdTimer != null)
            {
                holdTimer.Stop();
                holdTimer.Tick -= HoldTimer_Tick;
                holdTimer = null;
            }
        }

        void StartHoldTimer()
        {
            StopHoldTimer();
            storyboardPaused = false;
            holdTimer = new DispatcherTimer(DispatcherPriority.Render);
            holdTimer.Interval = TimeSpan.FromMilliseconds(currentParams.SlideOffset + currentParams.SlideDuration);
            holdTimer.Tick += HoldTimer_Tick;
            holdTimer.Start();
        }

        void HoldTimer_Tick(object sender, EventArgs e)
        {
            StopHoldTimer();
            if (animationCompleted)
                return;

            try
            {
                anim_nv.Storyboard.Pause(this);
                storyboardPaused = true;
            }
            catch
            {
            }
        }

        void StartPreview(string path)
        {
            var cts = new CancellationTokenSource();
            previewCts = cts;
            var token = cts.Token;

            Task.Run(() =>
            {
                var frames = ThumbnailLoader.LoadVideoPreview(path, 256, preview_fps, preview_seconds, preview_speed, token);
                if (token.IsCancellationRequested)
                    return;

                try
                {
                    if (!token.IsCancellationRequested)
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (cts != previewCts || token.IsCancellationRequested || Dispatcher.HasShutdownStarted)
                                return;

                            if (frames != null && frames.Length > 0)
                            {
                                previewFrames = frames;
                                previewFrameIndex = 0;
                                i_icon.Source = previewFrames[0];
                                UpdateThumbnailFrame(previewFrames[0]);
                                StartPreviewPlayback();
                            }
                            else
                            {
                                StopHoldTimer();
                                if (storyboardPaused)
                                    FinishPreview();
                            }
                        }));
                    }
                }
                catch
                {
                }
            });
        }

        void StartPreviewPlayback()
        {
            previewTimer = new DispatcherTimer(DispatcherPriority.Render);
            previewTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / preview_fps);
            previewTimer.Tick += PreviewTimer_Tick;
            previewTimer.Start();
        }

        void ShowNotificationNow(uint duration)
        {
            currentParams.Duration = duration;
            UpdateAnimationParameters();

            StopAnimNV();
            PlayAnimNV();

            ShowWithLocationFix();
        }

        void PreviewTimer_Tick(object sender, EventArgs e)
        {
            if (previewFrames == null)
            {
                StopPreviewTimer();
                return;
            }

            previewFrameIndex++;
            if (previewFrameIndex >= previewFrames.Length)
            {
                StopPreviewTimer();
                previewFrames = null;
                FinishPreview();
                return;
            }

            i_icon.Source = previewFrames[previewFrameIndex];
        }

        void FinishPreview()
        {
            StopHoldTimer();
            if (animationCompleted)
                return;

            try
            {
                var slideOutStart = TimeSpan.FromMilliseconds(currentParams.SlideDuration + currentParams.Duration);
                anim_nv.Storyboard.Seek(this, slideOutStart, TimeSeekOrigin.BeginTime);
                anim_nv.Storyboard.Resume(this);
                storyboardPaused = false;
            }
            catch
            {
                close_delay.Cancel();
                close_delay.CallDeferred();
            }
        }

        void PlayAnimNV()
        {
            anim_nv.Storyboard.Begin(this, true);
        }

        void StopAnimNV()
        {
            anim_nv.Storyboard.Stop(this);
        }

        void UpdateAnimationParameters()
        {
            var timeline = (anim_nv.Storyboard.Children[0] as ParallelTimeline);
            var anim_front = (timeline.Children[0] as ThicknessAnimationUsingKeyFrames);
            var anim_back = (timeline.Children[1] as ThicknessAnimationUsingKeyFrames);
            var keys_front = anim_front.KeyFrames;
            var keys_back = anim_back.KeyFrames;

            var dur = TimeSpan.FromMilliseconds(currentParams.Duration);
            var end_time = TimeSpan.FromMilliseconds(100);
            var slide = TimeSpan.FromMilliseconds(currentParams.SlideDuration);
            var offset = TimeSpan.FromMilliseconds(currentParams.SlideOffset);

            var visible = new Thickness(0, 0, 0, 0);
            var visible_front = new Thickness(currentParams.IsOnRightSide ? currentParams.LineWidth : 0, 0, currentParams.IsOnRightSide ? 0 : currentParams.LineWidth, 0);
            var hidden = new Thickness(currentParams.IsOnRightSide ? g_back.Width : -g_back.Width, 0, currentParams.IsOnRightSide ? -g_back.Width : g_back.Width, 0);

            // Colored Background
            anim_back.Duration = slide + dur + offset + slide + end_time;
            keys_back[0].Value = hidden;
            keys_back[1].Value = visible;
            keys_back[2].Value = visible;
            keys_back[3].Value = hidden;
            keys_back[4].Value = hidden;
            keys_back[5].Value = hidden;
            keys_back[1].KeyTime = slide;
            keys_back[2].KeyTime = slide + dur + offset;
            keys_back[3].KeyTime = slide + dur + offset + slide;
            keys_back[4].KeyTime = anim_back.Duration.TimeSpan - TimeSpan.FromMilliseconds(2);
            keys_back[5].KeyTime = anim_back.Duration.TimeSpan - TimeSpan.FromMilliseconds(1);

            // Main Panel
            anim_front.Duration = anim_back.Duration;
            keys_front[0].Value = hidden;
            keys_front[1].Value = hidden;
            keys_front[2].Value = visible_front;
            keys_front[3].Value = visible_front;
            keys_front[4].Value = hidden;
            keys_front[5].Value = hidden;
            keys_front[6].Value = hidden;
            keys_front[1].KeyTime = offset;
            keys_front[2].KeyTime = offset + slide;
            keys_front[3].KeyTime = slide + dur;
            keys_front[4].KeyTime = slide + dur + slide;
            keys_front[5].KeyTime = anim_back.Duration.TimeSpan - TimeSpan.FromMilliseconds(2);
            keys_front[6].KeyTime = anim_back.Duration.TimeSpan - TimeSpan.FromMilliseconds(1);

            // Finalize
            timeline.Duration = anim_back.Duration;
        }

        void ShowWithLocationFix()
        {
            close_delay.Cancel();
            Show();
        }

        static BitmapSource LoadPackImage(string uri)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(uri);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        public void ShowNotification(NotificationPayload payload)
        {
            if (Dispatcher.HasShutdownStarted)
                return;

            CancelPreview();
            StopAnimNV();
            close_delay.Cancel();
            animationCompleted = false;
            storyboardPaused = false;
            if (IsVisible)
                Hide();

            bool isImage = ThumbnailLoader.IsImagePath(payload.FilePath);
            l_title.Text = payload.Title;

            if (isImage)
            {
                var thumbnail = ThumbnailLoader.LoadThumbnail(payload.FilePath, 256);
                if (thumbnail != null)
                    i_icon.Source = thumbnail;
                else
                    i_icon.Source = LoadPackImage("pack://application:,,,/OBSNotifier.Lite;component/obs.png");
                UpdateThumbnailFrame(i_icon.Source as BitmapSource);
                ShowNotificationNow(default_duration);
                return;
            }

            i_icon.Source = LoadPackImage("pack://application:,,,/OBSNotifier.Lite;component/nvidia.png");
            UpdateThumbnailFrame(i_icon.Source as BitmapSource);
            ShowNotificationNow(video_duration);
            StartHoldTimer();
            StartPreview(payload.FilePath);
        }

        private void AnimationNV_Finished(object sender, EventArgs e)
        {
            animationCompleted = true;
            storyboardPaused = false;
            StopHoldTimer();
            StopPreviewTimer();
            close_delay.CallDeferred();
        }

        private void Window_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            CancelPreview();
            if (animationCompleted)
                return;

            try { anim_nv.Storyboard.Resume(this); } catch { }
            anim_nv.Storyboard.Seek(this, TimeSpan.Zero, TimeSeekOrigin.Duration);
            storyboardPaused = false;
        }
    }
}
