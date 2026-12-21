using System;
using System.Windows.Media;

namespace OBSNotifier.Lite
{
    internal class NvidiaCustomAnimationConfig
    {
        public uint Duration { get; set; }
        public bool IsOnRightSide { get; set; }

        public SolidColorBrush BackgroundColor { get; set; }
        public SolidColorBrush ForegroundColor { get; set; }
        public SolidColorBrush TextColor { get; set; }

        public uint SlideDuration { get; set; }
        public uint SlideOffset { get; set; }

        public double LineWidth { get; set; }

        public NvidiaCustomAnimationConfig()
        {
            Duration = 3000;
            IsOnRightSide = true;

            BackgroundColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#76B900"));
            ForegroundColor = new SolidColorBrush(Colors.Black);
            TextColor = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E4E4E4"));

            SlideDuration = 400;
            SlideOffset = 180;

            LineWidth = 6;
        }
    }
}
