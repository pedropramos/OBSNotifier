using System;
using System.Windows;
using System.Windows.Media.Animation;

namespace OBSNotifier.Lite
{
    public partial class NvidiaNotificationWindow : Window
    {
        const double default_window_width = 300;
        const double default_window_height = 90;

        NvidiaCustomAnimationConfig currentParams;

        DeferredAction close_delay;
        BeginStoryboard anim_nv;
        BeginStoryboard anim_f;

        bool[] animation_finished = new bool[] { true, true };
        bool isReady = false;
        NotificationPayload pendingPayload = null;

        public NvidiaNotificationWindow()
        {
            InitializeComponent();

            anim_nv = (Resources["nvidia_anim"] as BeginStoryboard);
            anim_f = (Resources["fileOpen_anim"] as BeginStoryboard);
            currentParams = new NvidiaCustomAnimationConfig();

            close_delay = new DeferredAction(() => Close(), 200, this);
            i_icon.SizeChanged += I_icon_SizeChanged;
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
            l_desc.Foreground = currentParams.TextColor;

            fileOpenOverlay.HorizontalAlignment = HorizontalAlignment.Right;
            fileOpen_colored_line.Visibility = Visibility.Visible;

            fileOpen_viewbox.Width = Math.Ceiling(fileOpenOverlay.Width * currentParams.Scale);
            fileOpen_viewbox.Height = Math.Ceiling(fileOpenOverlay.Height * currentParams.Scale);
            fileOpen_sep.Height = Math.Ceiling(Math.Round(currentParams.QuickActionsOffset * currentParams.Scale));

            Width = Math.Ceiling(default_window_width * currentParams.Scale);
            Height = Math.Ceiling(default_window_height * currentParams.Scale) + Math.Ceiling(fileOpen_viewbox.Height + fileOpen_sep.Height);
            g_front.Width = Math.Max(1, default_window_width - currentParams.LineWidth);

            i_icon.Height = currentParams.IconHeight;
            i_icon.HorizontalAlignment = HorizontalAlignment.Left;
            i_icon.Margin = new Thickness(8, 0, 0, 0);
            i_icon.Visibility = Visibility.Visible;
            I_icon_SizeChanged(null, null);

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
            StopAnimFile();
            close_delay.Dispose();
            close_delay = null;

            base.OnClosed(e);
        }

        void I_icon_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            double iconWidth = i_icon.ActualWidth > 0 ? i_icon.ActualWidth : currentParams.IconHeight;
            sp_text.Margin = new Thickness(iconWidth + 14, 0, 6, 0);
        }

        void PlayAnimNV()
        {
            anim_nv.Storyboard.Begin(this, true);
            animation_finished[0] = false;
        }

        void PlayAnimFile()
        {
            anim_f.Storyboard.Begin(this, true);
            animation_finished[1] = false;
        }

        void StopAnimNV()
        {
            anim_nv.Storyboard.Stop(this);
            animation_finished[0] = true;
        }

        void StopAnimFile()
        {
            anim_f.Storyboard.Stop(this);
            animation_finished[1] = true;
        }

        bool UpdateAnimationParameters()
        {
            var timeline = (anim_nv.Storyboard.Children[0] as ParallelTimeline);
            var anim_front = (timeline.Children[0] as ThicknessAnimationUsingKeyFrames);
            var anim_back = (timeline.Children[1] as ThicknessAnimationUsingKeyFrames);
            var keys_front = anim_front.KeyFrames;
            var keys_back = anim_back.KeyFrames;

            var timeline_file = (anim_f.Storyboard.Children[0] as ParallelTimeline);
            var anim_file = (timeline_file.Children[0] as ThicknessAnimationUsingKeyFrames);
            var keys_file = anim_file.KeyFrames;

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
            keys_back[1].KeyTime = slide;
            keys_back[2].KeyTime = slide + dur + offset;
            keys_back[3].KeyTime = slide + dur + offset + slide;
            keys_back[4].KeyTime = anim_back.Duration.TimeSpan - TimeSpan.FromMilliseconds(2);
            keys_back[5].KeyTime = anim_back.Duration.TimeSpan - TimeSpan.FromMilliseconds(1);
            keys_back[5].Value = hidden;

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

            // Open File Panel
            anim_file.Duration = slide + dur + offset + slide + end_time;
            keys_file[0].Value = hidden;
            keys_file[1].Value = visible;
            keys_file[2].Value = visible;
            keys_file[3].Value = hidden;
            keys_file[4].Value = hidden;
            keys_file[5].Value = hidden;
            keys_file[1].KeyTime = slide;
            keys_file[2].KeyTime = slide + dur + offset;
            keys_file[3].KeyTime = slide + dur + offset + slide;
            keys_file[4].KeyTime = anim_file.Duration.TimeSpan - TimeSpan.FromMilliseconds(2);
            keys_file[5].KeyTime = anim_file.Duration.TimeSpan - TimeSpan.FromMilliseconds(1);

            // Finalize
            timeline.Duration = anim_back.Duration;
            timeline_file.Duration = anim_file.Duration;

            return true;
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
            l_desc.Text = Utils.GetShortPath(payload.FilePath, currentParams.MaxPathChars);
            l_desc.Visibility = string.IsNullOrWhiteSpace(l_desc.Text) ? Visibility.Collapsed : Visibility.Visible;

            g_fileOpen.Visibility = Visibility.Visible;
            fileOpenOverlay.FilePath = payload.FilePath;

            StopAnimNV();
            StopAnimFile();

            PlayAnimNV();
            PlayAnimFile();

            ShowWithLocationFix();
        }

        private void AnimationNV_Finished(object sender, EventArgs e)
        {
            animation_finished[0] = true;
            CheckForAllAnimationsToFinish();
        }

        private void AnimationFile_Finished(object sender, EventArgs e)
        {
            animation_finished[1] = true;
            CheckForAllAnimationsToFinish();
        }

        private void CheckForAllAnimationsToFinish()
        {
            if (animation_finished[0] && animation_finished[1])
            {
                close_delay.CallDeferred();
            }
        }

        private void Window_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            anim_nv.Storyboard.Seek(this, TimeSpan.Zero, TimeSeekOrigin.Duration);
            anim_f.Storyboard.Seek(this, TimeSpan.Zero, TimeSeekOrigin.Duration);
        }
    }
}
