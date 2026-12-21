using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace OBSNotifier.Lite.UserControls
{
    public partial class OpenFileOverlayActions : UserControl
    {
        string filePath = null;
        public string FilePath
        {
            get => filePath;
            set
            {
                filePath = value;
                if (string.IsNullOrEmpty(value))
                {
                    Visibility = Visibility.Collapsed;
                }
                else
                {
                    Visibility = Visibility.Visible;
                }
            }
        }

        public OpenFileOverlayActions()
        {
            InitializeComponent();
        }

        private void btn_open_folder_Click(object sender, RoutedEventArgs e)
        {
            if (FilePath != null)
            {
                try
                {
                    Process.Start(Path.GetFullPath(Path.GetDirectoryName(FilePath)));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }
            }
        }

        private void btn_open_file_Click(object sender, RoutedEventArgs e)
        {
            if (FilePath != null)
            {
                try
                {
                    Process.Start(Path.GetFullPath(FilePath));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }
            }
        }
    }
}
