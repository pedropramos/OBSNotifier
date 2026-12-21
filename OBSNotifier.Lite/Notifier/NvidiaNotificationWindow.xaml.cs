using System;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace OBSNotifier.Lite
{
    public partial class NvidiaNotificationWindow : Window
    {
        const double default_window_width = 380;
        const double default_window_height = 120;

        NvidiaCustomAnimationConfig currentParams;

        DeferredAction close_delay;
        BeginStoryboard anim_nv;

        bool isReady = false;
        NotificationPayload pendingPayload = null;

        public NvidiaNotificationWindow()
        {
            InitializeComponent();

            anim_nv = (Resources["nvidia_anim"] as BeginStoryboard);
            currentParams = new NvidiaCustomAnimationConfig();

            close_delay = new DeferredAction(() => Close(), 200, this);
            Loaded += NvidiaNotificationWindow_Loaded;

            ApplyStaticLayout();
        }

        void NvidiaNotificationWindow_Loaded(object sender, RoutedEventArgs e)
        {
            isReady = true;
            if (pendingPayload != null)
            {
                var payload = pendingPayload;
                pendingPayload = null;
                ShowNotification(payload);
            }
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
            UtilsWinApi.HideWindowFromCapture(hwnd, true);
        }

        protected override void OnClosed(EventArgs e)
        {
            StopAnimNV();
            close_delay.Dispose();
            close_delay = null;

            base.OnClosed(e);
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

        public void ShowNotification(NotificationPayload payload)
        {
            if (!isReady)
            {
                pendingPayload = payload;
                return;
            }

            UpdateAnimationParameters();

            l_title.Text = payload.Title;

            var thumbnail = ThumbnailLoader.LoadThumbnail(payload.FilePath, 256);
            if (thumbnail != null)
                i_icon.Source = thumbnail;
            else
                i_icon.Source = new BitmapImage(new Uri("pack://application:,,,/obs.png"));

            StopAnimNV();
            PlayAnimNV();

            ShowWithLocationFix();
        }

        private void AnimationNV_Finished(object sender, EventArgs e)
        {
            close_delay.CallDeferred();
        }

        private void Window_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            anim_nv.Storyboard.Seek(this, TimeSpan.Zero, TimeSeekOrigin.Duration);
        }
    }
}
