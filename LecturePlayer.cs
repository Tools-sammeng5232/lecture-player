using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LecturePlayer
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try
            {
                string err;
                if (!Vlc.Start(out err))
                {
                    MessageBox.Show(err, "Lecture Player", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                PlayerWindow w = new PlayerWindow();
                if (args != null && args.Length >= 1) w.Pending = args;
                app.Run(w);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Lecture Player 启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    public class PlayerWindow : Window
    {
        const int WM_HOTKEY = 0x0312;
        const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        static readonly SolidColorBrush BG     = new SolidColorBrush(Color.FromRgb(0x0E, 0x10, 0x13));
        static readonly SolidColorBrush BAR    = new SolidColorBrush(Color.FromRgb(0x17, 0x1A, 0x1F));
        static readonly SolidColorBrush PILL   = new SolidColorBrush(Color.FromRgb(0x22, 0x27, 0x2E));
        static readonly SolidColorBrush LINE   = new SolidColorBrush(Color.FromRgb(0x2C, 0x32, 0x3B));
        static readonly SolidColorBrush FG     = new SolidColorBrush(Color.FromRgb(0xE6, 0xEA, 0xEF));
        static readonly SolidColorBrush DIM    = new SolidColorBrush(Color.FromRgb(0x8B, 0x93, 0x9D));
        static readonly SolidColorBrush ACCENT = new SolidColorBrush(Color.FromRgb(0x4C, 0x8D, 0xFF));

        class Pill
        {
            public Border Box;
            public TextBlock Text;
        }

        VlcPlayer screenV, speakerV;
        Border screenHost, speakerHost, pipBox;
        Grid stage, sideGrid, pipRoot, singleRoot;
        Canvas pipLayer;
        TextBlock idleText;
        Window secondWindow;

        Grid topBar;
        DockPanel transportBar;
        Border statusBar;
        TextBlock timeLabel, statusLabel, offsetLabel, speedLabel, titleLabel;
        Slider seekSlider;
        Pill playBtn, muteBtn;
        List<Pill> layoutBtns = new List<Pill>();
        DispatcherTimer syncTimer, uiTick, sayTimer;

        bool playing, seeking, isFullscreen, isMini;
        int layout = 0;
        double offsetSec, speed = 1.0;
        bool muted;
        Rect savedBounds;
        IntPtr hwnd;
        string screenPath, speakerPath;
        int pipW = 420, pipH = 236;
        Point pipDragStart;
        bool pipDragging;
        bool lengthKnown;
        bool closing;

        const string HINT = "拖入 screen / speaker 两个 mp4，或点「打开视频」。空格 播放/暂停 · ← → 快退快进 · 1/2/3 布局 · F 全屏 · B 书签 · S 截图 · [ ] 微调同步 · + - 倍速 · M 迷你置顶";

        public string[] Pending;
        bool debug;
        bool nofix;
        int silenceTries;
        bool speakerSilenced;
        DateTime lastFix;
        DateTime lastSeek;
        double driftAvg;

        public PlayerWindow()
        {
            Title = "Lecture Player";
            Width = 1440; Height = 880;
            MinWidth = 860; MinHeight = 520;
            Background = BG;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            AllowDrop = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            BuildMedia();
            BuildUI();

            PreviewKeyDown += OnKeyDown;
            Drop += OnDrop;
            DragOver += OnDragOver;
            SourceInitialized += OnSourceInit;
            Loaded += OnLoaded;
            Closed += OnClosed;
            SizeChanged += delegate { if (layout == 1) ClampPip(); };
        }

        void BuildMedia()
        {
            screenV = new VlcPlayer(1600, 900);
            speakerV = new VlcPlayer(512, 288, true);   // 讲者那一路完全不要音频

            screenHost = new Border();
            screenHost.Background = Brushes.Black;
            screenHost.Child = screenV.View;

            speakerHost = new Border();
            speakerHost.Background = Brushes.Black;
            speakerHost.Child = speakerV.View;

            pipBox = new Border();
            pipBox.Background = Brushes.Black;
            pipBox.BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x42, 0x4D));
            pipBox.BorderThickness = new Thickness(1);
            pipBox.Width = pipW; pipBox.Height = pipH;
            pipBox.Cursor = Cursors.SizeAll;
            pipBox.MouseLeftButtonDown += PipDown;
            pipBox.MouseMove += PipMove;
            pipBox.MouseLeftButtonUp += PipUp;
            pipBox.MouseWheel += PipWheel;
        }

        void BuildUI()
        {
            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            topBar = new Grid();
            topBar.Background = BAR;
            topBar.Height = 42;
            DockPanel topDock = new DockPanel();
            topDock.LastChildFill = true;
            topDock.Margin = new Thickness(8, 6, 8, 6);

            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.Children.Add(MakePill("打开视频", "选择 screen / speaker 两个文件 (O)", delegate { OpenDialog(); }, true).Box);
            layoutBtns.Add(MakePill("并排", "幻灯片 + 讲者左右并排 (1)", delegate { ApplyLayout(0); }, false));
            layoutBtns.Add(MakePill("小窗", "幻灯片全屏 + 讲者浮动小窗 (2)", delegate { ApplyLayout(1); }, false));
            layoutBtns.Add(MakePill("分窗", "讲者单独一个窗口 (3)", delegate { ApplyLayout(2); }, false));
            foreach (Pill lp in layoutBtns) left.Children.Add(lp.Box);
            left.Children.Add(MakePill("置顶", "窗口总在最前 (T)", delegate { ToggleTopmost(); }, false).Box);
            left.Children.Add(MakePill("迷你", "缩成置顶小窗 (M)", delegate { ToggleMini(); }, false).Box);
            left.Children.Add(MakePill("全屏", "全屏 (F)", delegate { SetFullscreen(true); }, false).Box);
            DockPanel.SetDock(left, Dock.Left);
            topDock.Children.Add(left);

            titleLabel = new TextBlock();
            titleLabel.Text = "未打开文件";
            titleLabel.Foreground = DIM;
            titleLabel.FontSize = 12;
            titleLabel.VerticalAlignment = VerticalAlignment.Center;
            titleLabel.HorizontalAlignment = HorizontalAlignment.Right;
            titleLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            titleLabel.Margin = new Thickness(12, 0, 0, 0);
            topDock.Children.Add(titleLabel);
            topBar.Children.Add(topDock);
            Grid.SetRow(topBar, 0);
            root.Children.Add(topBar);

            stage = new Grid();
            stage.Background = Brushes.Black;

            sideGrid = new Grid();
            sideGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            sideGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            pipRoot = new Grid();
            pipLayer = new Canvas();
            pipLayer.Background = Brushes.Transparent;
            pipRoot.Children.Add(pipLayer);

            singleRoot = new Grid();

            idleText = new TextBlock();
            idleText.Text = "把 screen 和 speaker 两个视频拖进来";
            idleText.Foreground = new SolidColorBrush(Color.FromRgb(0x5A, 0x62, 0x6D));
            idleText.FontSize = 18;
            idleText.HorizontalAlignment = HorizontalAlignment.Center;
            idleText.VerticalAlignment = VerticalAlignment.Center;
            idleText.IsHitTestVisible = false;

            stage.Children.Add(sideGrid);
            stage.Children.Add(pipRoot);
            stage.Children.Add(singleRoot);
            stage.Children.Add(idleText);
            Grid.SetRow(stage, 1);
            root.Children.Add(stage);

            transportBar = new DockPanel();
            transportBar.Background = BAR;
            transportBar.LastChildFill = true;
            transportBar.Height = 46;

            StackPanel tleft = new StackPanel();
            tleft.Orientation = Orientation.Horizontal;
            tleft.VerticalAlignment = VerticalAlignment.Center;
            tleft.Margin = new Thickness(8, 0, 4, 0);

            playBtn = MakePill("播放", "播放 / 暂停 (空格)", delegate { TogglePlay(); }, true);
            tleft.Children.Add(playBtn.Box);
            tleft.Children.Add(MakePill("-10s", "后退 10 秒 (J / ←)", delegate { SeekBy(-10); }, false).Box);
            tleft.Children.Add(MakePill("+10s", "前进 10 秒 (L / →)", delegate { SeekBy(10); }, false).Box);

            timeLabel = new TextBlock();
            timeLabel.Text = "00:00:00 / 00:00:00";
            timeLabel.Foreground = FG;
            timeLabel.FontFamily = new FontFamily("Consolas");
            timeLabel.FontSize = 12;
            timeLabel.VerticalAlignment = VerticalAlignment.Center;
            timeLabel.Margin = new Thickness(6, 0, 10, 0);
            tleft.Children.Add(timeLabel);
            DockPanel.SetDock(tleft, Dock.Left);
            transportBar.Children.Add(tleft);

            StackPanel tright = new StackPanel();
            tright.Orientation = Orientation.Horizontal;
            tright.VerticalAlignment = VerticalAlignment.Center;
            tright.Margin = new Thickness(4, 0, 8, 0);

            tright.Children.Add(MakePill("-", "减速 (-)", delegate { SetSpeed(speed - 0.05); }, false).Box);
            speedLabel = new TextBlock();
            speedLabel.Text = "1.00x";
            speedLabel.Foreground = FG;
            speedLabel.FontFamily = new FontFamily("Consolas");
            speedLabel.FontSize = 12;
            speedLabel.MinWidth = 46;
            speedLabel.TextAlignment = TextAlignment.Center;
            speedLabel.VerticalAlignment = VerticalAlignment.Center;
            tright.Children.Add(speedLabel);
            tright.Children.Add(MakePill("+", "加速 (+)", delegate { SetSpeed(speed + 0.05); }, false).Box);

            tright.Children.Add(MakePill("同步-", "讲者画面提前 20ms ([)", delegate { SetOffset(offsetSec - 0.02); }, false).Box);
            offsetLabel = new TextBlock();
            offsetLabel.Text = "0ms";
            offsetLabel.Foreground = DIM;
            offsetLabel.FontFamily = new FontFamily("Consolas");
            offsetLabel.FontSize = 12;
            offsetLabel.MinWidth = 42;
            offsetLabel.TextAlignment = TextAlignment.Center;
            offsetLabel.VerticalAlignment = VerticalAlignment.Center;
            tright.Children.Add(offsetLabel);
            tright.Children.Add(MakePill("同步+", "讲者画面延后 20ms (])", delegate { SetOffset(offsetSec + 0.02); }, false).Box);

            muteBtn = MakePill("静音", "静音 (N)", delegate { ToggleMute(); }, false);
            tright.Children.Add(muteBtn.Box);
            tright.Children.Add(MakePill("截图", "保存当前幻灯片 (S)", delegate { Shot(); }, false).Box);
            tright.Children.Add(MakePill("书签", "记录当前时间戳 (B)", delegate { Bookmark(); }, false).Box);
            DockPanel.SetDock(tright, Dock.Right);
            transportBar.Children.Add(tright);

            seekSlider = new Slider();
            seekSlider.Minimum = 0;
            seekSlider.Maximum = 1;
            seekSlider.IsMoveToPointEnabled = true;
            seekSlider.Margin = new Thickness(0, 0, 8, 0);
            seekSlider.VerticalAlignment = VerticalAlignment.Center;
            seekSlider.Focusable = false;
            seekSlider.PreviewMouseLeftButtonDown += delegate { seeking = true; };
            seekSlider.PreviewMouseLeftButtonUp += delegate { seeking = false; SeekTo(seekSlider.Value); };
            transportBar.Children.Add(seekSlider);

            Grid.SetRow(transportBar, 2);
            root.Children.Add(transportBar);

            statusBar = new Border();
            statusBar.Background = new SolidColorBrush(Color.FromRgb(0x12, 0x15, 0x19));
            statusBar.BorderBrush = LINE;
            statusBar.BorderThickness = new Thickness(0, 1, 0, 0);
            statusLabel = new TextBlock();
            statusLabel.Text = HINT;
            statusLabel.Foreground = DIM;
            statusLabel.FontSize = 11.5;
            statusLabel.Margin = new Thickness(10, 5, 10, 5);
            statusLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            statusBar.Child = statusLabel;
            Grid.SetRow(statusBar, 3);
            root.Children.Add(statusBar);

            Content = root;

            syncTimer = new DispatcherTimer();
            syncTimer.Interval = TimeSpan.FromMilliseconds(250);
            syncTimer.Tick += delegate { TrySync(false); };

            uiTick = new DispatcherTimer();
            uiTick.Interval = TimeSpan.FromMilliseconds(200);
            uiTick.Tick += delegate { UpdateUI(); };
            uiTick.Start();

            sayTimer = new DispatcherTimer();
            sayTimer.Interval = TimeSpan.FromSeconds(6);
            sayTimer.Tick += delegate { sayTimer.Stop(); statusLabel.Text = HINT; statusLabel.Foreground = DIM; };

            ApplyLayout(0);
        }

        Pill MakePill(string text, string tip, Action click, bool accent)
        {
            Pill p = new Pill();
            p.Box = new Border();
            p.Box.Background = accent ? ACCENT : PILL;
            p.Box.CornerRadius = new CornerRadius(4);
            p.Box.Padding = new Thickness(9, 4, 9, 4);
            p.Box.Margin = new Thickness(0, 0, 5, 0);
            p.Box.Cursor = Cursors.Hand;
            p.Box.ToolTip = tip;
            p.Box.VerticalAlignment = VerticalAlignment.Center;
            p.Text = new TextBlock();
            p.Text.Text = text;
            p.Text.Foreground = accent ? Brushes.White : FG;
            p.Text.FontSize = 12.5;
            p.Text.VerticalAlignment = VerticalAlignment.Center;
            p.Box.Child = p.Text;
            p.Box.MouseEnter += delegate { p.Box.Opacity = 0.82; };
            p.Box.MouseLeave += delegate { p.Box.Opacity = 1.0; };
            p.Box.MouseLeftButtonUp += delegate { if (click != null) click(); };
            return p;
        }

        // ---------------- layout ----------------
        void Detach(UIElement el)
        {
            DependencyObject p = VisualTreeHelper.GetParent(el);
            if (p == null) return;
            Border bd = p as Border; if (bd != null) { bd.Child = null; return; }
            Panel pn = p as Panel; if (pn != null) { pn.Children.Remove(el); return; }
            ContentControl cc = p as ContentControl; if (cc != null) { cc.Content = null; return; }
            Window w = p as Window; if (w != null) { w.Content = null; return; }
        }

        void ApplyLayout(int mode)
        {
            layout = mode;
            Detach(screenHost);
            Detach(speakerHost);
            pipBox.Child = null;
            if (secondWindow != null) secondWindow.Content = null;

            sideGrid.Visibility = Visibility.Collapsed;
            pipRoot.Visibility = Visibility.Collapsed;
            singleRoot.Visibility = Visibility.Collapsed;

            if (mode == 0)
            {
                sideGrid.Children.Clear();
                sideGrid.Children.Add(screenHost);
                Grid.SetColumn(screenHost, 0);
                sideGrid.Children.Add(speakerHost);
                Grid.SetColumn(speakerHost, 1);
                sideGrid.Visibility = Visibility.Visible;
                if (secondWindow != null) secondWindow.Hide();
            }
            else if (mode == 1)
            {
                pipRoot.Children.Clear();
                pipRoot.Children.Add(screenHost);
                pipRoot.Children.Add(pipLayer);
                if (pipLayer.Children.Count == 0) pipLayer.Children.Add(pipBox);
                pipBox.Child = speakerHost;
                pipBox.Width = pipW; pipBox.Height = pipH;
                pipRoot.Visibility = Visibility.Visible;
                if (secondWindow != null) secondWindow.Hide();
                Dispatcher.BeginInvoke(new Action(delegate { ClampPip(true); }), DispatcherPriority.Loaded);
            }
            else
            {
                singleRoot.Children.Clear();
                singleRoot.Children.Add(screenHost);
                singleRoot.Visibility = Visibility.Visible;
                if (secondWindow == null) CreateSecondWindow();
                secondWindow.Content = speakerHost;
                secondWindow.Show();
                secondWindow.Activate();
            }
            HighlightLayout();
        }

        void HighlightLayout()
        {
            for (int i = 0; i < layoutBtns.Count; i++)
            {
                bool on = (i == layout);
                layoutBtns[i].Box.Background = on ? ACCENT : PILL;
                layoutBtns[i].Text.Foreground = on ? Brushes.White : FG;
            }
        }

        void CreateSecondWindow()
        {
            secondWindow = new Window();
            secondWindow.Title = "讲者";
            secondWindow.Background = Brushes.Black;
            secondWindow.Width = 560;
            secondWindow.Height = 400;
            secondWindow.Owner = this;
            secondWindow.WindowStartupLocation = WindowStartupLocation.Manual;
            secondWindow.Left = Left + Width - 580;
            secondWindow.Top = Top + 80;
            secondWindow.Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!closing) { e.Cancel = true; secondWindow.Hide(); ApplyLayout(0); }
            };
        }

        void ClampPip() { ClampPip(false); }

        void ClampPip(bool reset)
        {
            if (pipLayer == null || pipBox == null) return;
            if (pipLayer.ActualWidth < 10) return;
            if (pipW > pipLayer.ActualWidth - 20)
            {
                pipW = Math.Max(160, (int)pipLayer.ActualWidth / 3);
                pipH = (int)(pipW * 9.0 / 16.0);
                pipBox.Width = pipW; pipBox.Height = pipH;
            }
            double x = Canvas.GetLeft(pipBox), y = Canvas.GetTop(pipBox);
            if (reset || double.IsNaN(x) || double.IsNaN(y))
            {
                x = Math.Max(6, pipLayer.ActualWidth - pipW - 14);
                y = Math.Max(6, pipLayer.ActualHeight - pipH - 52);
            }
            if (x + pipW > pipLayer.ActualWidth - 3) x = Math.Max(3, pipLayer.ActualWidth - pipW - 3);
            if (y + pipH > pipLayer.ActualHeight - 3) y = Math.Max(3, pipLayer.ActualHeight - pipH - 3);
            Canvas.SetLeft(pipBox, x);
            Canvas.SetTop(pipBox, y);
        }

        void PipDown(object s, MouseButtonEventArgs e)
        {
            pipDragging = true;
            pipDragStart = e.GetPosition(pipLayer);
            pipBox.CaptureMouse();
            e.Handled = true;
        }

        void PipMove(object s, MouseEventArgs e)
        {
            if (!pipDragging) return;
            Point p = e.GetPosition(pipLayer);
            double x = Canvas.GetLeft(pipBox) + (p.X - pipDragStart.X);
            double y = Canvas.GetTop(pipBox) + (p.Y - pipDragStart.Y);
            x = Math.Max(0, Math.Min(x, pipLayer.ActualWidth - pipW));
            y = Math.Max(0, Math.Min(y, pipLayer.ActualHeight - pipH));
            Canvas.SetLeft(pipBox, x);
            Canvas.SetTop(pipBox, y);
            pipDragStart = p;
        }

        void PipUp(object s, MouseButtonEventArgs e)
        {
            pipDragging = false;
            pipBox.ReleaseMouseCapture();
        }

        void PipWheel(object s, MouseWheelEventArgs e)
        {
            int step = e.Delta > 0 ? 40 : -40;
            pipW = Math.Max(180, Math.Min(pipW + step, (int)(pipLayer.ActualWidth * 0.85)));
            pipH = (int)(pipW * 9.0 / 16.0);
            pipBox.Width = pipW;
            pipBox.Height = pipH;
            ClampPip();
            e.Handled = true;
        }

        // ---------------- files ----------------
        void OnDragOver(object s, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        void OnDrop(object s, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            List<string> vids = new List<string>();
            foreach (string f in files)
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".mp4" || ext == ".mkv" || ext == ".mov" || ext == ".m4v" || ext == ".avi" || ext == ".wmv" || ext == ".ts") vids.Add(f);
            }
            if (vids.Count == 0) { Say("没识别到视频文件"); return; }
            string sc = null, sp = null;
            foreach (string f in vids)
            {
                string n = Path.GetFileName(f).ToLowerInvariant();
                if (n.Contains("screen") && sc == null) sc = f;
                else if ((n.Contains("speaker") || n.Contains("cam") || n.Contains("person")) && sp == null) sp = f;
            }
            if (sc == null && sp == null)
            {
                if (vids.Count >= 2) { sc = vids[0]; sp = vids[1]; }
                else if (screenPath == null) sc = vids[0];
                else sp = vids[0];
            }
            else
            {
                if (sc == null) sc = screenPath;
                if (sp == null) sp = speakerPath;
            }
            Load(sc, sp);
        }

        void OpenDialog()
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = "选择 screen / speaker 视频（可一次选两个）";
            dlg.Filter = "视频文件|*.mp4;*.mkv;*.mov;*.m4v;*.avi;*.wmv;*.ts|所有文件|*.*";
            dlg.Multiselect = true;
            if (dlg.ShowDialog(this) != true) return;
            string[] f = dlg.FileNames;
            if (f.Length >= 2)
            {
                string sc = null, sp = null;
                foreach (string x in f)
                {
                    string n = Path.GetFileName(x).ToLowerInvariant();
                    if (n.Contains("screen") && sc == null) sc = x;
                    else if (sp == null) sp = x;
                }
                if (sc == null) sc = f[0];
                if (sp == null) sp = f[1];
                Load(sc, sp);
            }
            else if (f.Length == 1)
            {
                if (screenPath == null) Load(f[0], speakerPath);
                else Load(screenPath, f[0]);
            }
        }

        void Load(string sc, string sp)
        {
            try
            {
                lengthKnown = false;
                if (sc != null)
                {
                    screenPath = sc;
                    string e1 = screenV.Open(sc);
                    if (e1 != null) Say("屏幕视频打开失败：" + e1);
                }
                if (sp != null)
                {
                    speakerPath = sp;
                    string e2 = speakerV.Open(sp);
                    if (e2 != null) Say("讲者视频打开失败：" + e2);
                    silenceTries = 0;
                    speakerSilenced = false;
                    SilenceSpeaker();
                }
                pipBox.Visibility = speakerPath == null ? Visibility.Collapsed : Visibility.Visible;
                idleText.Visibility = Visibility.Collapsed;

                string t = "";
                if (screenPath != null) t = Path.GetFileName(screenPath);
                if (speakerPath != null) t += (t.Length > 0 ? "   +   " : "") + Path.GetFileName(speakerPath);
                titleLabel.Text = t.Length > 0 ? t : "未打开文件";
                Title = "Lecture Player — " + t;

                playing = true;
                playBtn.Text.Text = "暂停";
                SetSpeed(speed);
                screenV.SetMute(muted);
                SilenceSpeaker();
                syncTimer.Start();
                Say("开始播放");
            }
            catch (Exception ex)
            {
                Say("打开失败：" + ex.Message);
            }
        }

        // ---------------- playback ----------------
        TimeSpan Duration() { long l = screenV.Length; return l > 0 ? TimeSpan.FromMilliseconds(l) : TimeSpan.Zero; }

        void TogglePlay()
        {
            if (!screenV.Ready) { OpenDialog(); return; }
            if (playing)
            {
                screenV.Pause();
                speakerV.Pause();
                playing = false;
                playBtn.Text.Text = "播放";
            }
            else
            {
                screenV.Play();
                speakerV.Play();
                playing = true;
                playBtn.Text.Text = "暂停";
                syncTimer.Start();
            }
        }

        void SeekTo(double sec)
        {
            if (!screenV.Ready) return;
            long total = screenV.Length;
            if (total <= 0) return;
            long ms = (long)Math.Round(sec * 1000);
            if (ms < 0) ms = 0;
            if (ms > total - 200) ms = total - 200;
            screenV.Time = ms;
            lastSeek = DateTime.Now;
            long t2 = ms + (long)Math.Round(offsetSec * 1000);
            if (t2 < 0) t2 = 0;
            if (speakerV.Ready) speakerV.Time = t2;
            timeLabel.Text = Fmt(TimeSpan.FromMilliseconds(ms)) + " / " + Fmt(Duration());
        }

        void SeekBy(double delta)
        {
            if (!screenV.Ready) return;
            SeekTo(screenV.Time / 1000.0 + delta);
        }

        void SetSpeed(double v)
        {
            if (v < 0.25) v = 0.25;
            if (v > 3.0) v = 3.0;
            speed = Math.Round(v * 100) / 100;
            screenV.SetRate(speed);
            speakerV.SetRate(speed);
            speedLabel.Text = speed.ToString("0.00") + "x";
        }

        void SetOffset(double v)
        {
            offsetSec = Math.Round(v * 1000) / 1000;
            offsetLabel.Text = (offsetSec >= 0 ? "+" : "") + (int)Math.Round(offsetSec * 1000) + "ms";
            TrySync(true);
        }

        void ToggleMute()
        {
            muted = !muted;
            screenV.SetMute(muted);
            muteBtn.Text.Text = muted ? "已静音" : "静音";
            muteBtn.Box.Background = muted ? ACCENT : PILL;
            muteBtn.Text.Foreground = muted ? Brushes.White : FG;
        }

        void TrySync(bool force)
        {
            if (!playing || !speakerV.Ready || !screenV.Ready) return;
            long s = screenV.Time;
            long target = s + (long)Math.Round(offsetSec * 1000);
            if (target < 0) target = 0;
            long d = speakerV.Time - target;
            if (Math.Abs(d) < 1500) driftAvg = driftAvg * 0.8 + d * 0.2;   // filter the 250 ms clock quantisation
            bool fix = false;
            if (force) fix = true;
            else if (Math.Abs(driftAvg) > 350 && (DateTime.Now - lastFix).TotalSeconds > 4.0 && (DateTime.Now - lastSeek).TotalSeconds > 1.5) fix = true;
            if (nofix) fix = false;
            if (debug)
            {
                try
                {
                    File.AppendAllText(Path.Combine(Path.GetTempPath(), "lp-sync.txt"),
                        string.Format("{0:HH:mm:ss.fff}\ts={1}\tspk={2}\t drift={3}\t avg={4:0}\t{5}\r\n",
                        DateTime.Now, s, speakerV.Time, d, driftAvg, fix ? "FIX" : ""));
                }
                catch { }
            }
            if (fix)
            {
                lastFix = DateTime.Now;
                driftAvg = 0;
                try { speakerV.Time = target; } catch { }
            }
        }

        // 重要：两个播放器共用同一个音频输出，set_mute / set_volume 会把屏幕那一路一起静音。
        // 唯一可靠的办法是让讲者那一路完全不产生音频（打开时已加 :no-audio）；
        // 这里再兜底把它的音频轨取消选中（这个调用是按播放器生效的，安全）。
        void SilenceSpeaker()
        {
            if (!speakerV.Ready) return;
            if (speakerV.AudioTrack >= 0) speakerV.SetAudioTrack(-1);
        }

        void UpdateUI()
        {
            if (speakerV.Ready && !speakerSilenced && silenceTries < 25)
            {
                silenceTries++;
                SilenceSpeaker();
                if (silenceTries >= 25) speakerSilenced = true;
                if (debug && silenceTries % 5 == 0)
                {
                    try
                    {
                        File.AppendAllText(Path.Combine(Path.GetTempPath(), "lp-audio.txt"),
                            string.Format("{0:HH:mm:ss.fff}\tspeaker trk={1} mute={2} vol={3}   |   screen trk={4} mute={5} vol={6}\r\n",
                            DateTime.Now, speakerV.AudioTrack, speakerV.MuteState, speakerV.Volume,
                            screenV.AudioTrack, screenV.MuteState, screenV.Volume));
                    }
                    catch { }
                }
            }
            if (!screenV.Ready) return;
            long total = screenV.Length;
            long cur = screenV.Time;
            if (!lengthKnown && total > 0)
            {
                lengthKnown = true;
                seekSlider.Maximum = total / 1000.0;
            }
            if (!seeking)
            {
                if (total > 0) seekSlider.Value = Math.Min(cur / 1000.0, seekSlider.Maximum);
                timeLabel.Text = Fmt(TimeSpan.FromMilliseconds(Math.Max(0, cur))) + " / " + Fmt(TimeSpan.FromMilliseconds(Math.Max(0, total)));
            }
            if (playing && screenV.State == 6)
            {
                playing = false;
                playBtn.Text.Text = "播放";
                screenV.Pause();
                speakerV.Pause();
                syncTimer.Stop();
            }
        }

        static string Fmt(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return string.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
        }

        // ---------------- window modes ----------------
        void ToggleTopmost() { Topmost = !Topmost; Say(Topmost ? "窗口已置顶" : "取消置顶"); }

        void ToggleMini()
        {
            if (isFullscreen) SetFullscreen(false);
            if (!isMini)
            {
                savedBounds = new Rect(Left, Top, Width, Height);
                ApplyLayout(1);
                Topmost = true;
                Width = 760; Height = 480;
                isMini = true;
                Say("迷你模式：置顶小窗，再按 M 还原");
            }
            else
            {
                Topmost = false;
                WindowState = WindowState.Normal;
                Left = savedBounds.X; Top = savedBounds.Y;
                Width = savedBounds.Width; Height = savedBounds.Height;
                isMini = false;
                Say("已还原窗口");
            }
        }

        void SetFullscreen(bool on)
        {
            if (on == isFullscreen) return;
            isFullscreen = on;
            if (on)
            {
                savedBounds = new Rect(Left, Top, Width, Height);
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                WindowState = WindowState.Maximized;
                topBar.Visibility = Visibility.Collapsed;
                transportBar.Visibility = Visibility.Collapsed;
                statusBar.Visibility = Visibility.Collapsed;
            }
            else
            {
                WindowStyle = WindowStyle.SingleBorderWindow;
                ResizeMode = ResizeMode.CanResize;
                WindowState = WindowState.Normal;
                Left = savedBounds.X; Top = savedBounds.Y;
                Width = savedBounds.Width; Height = savedBounds.Height;
                topBar.Visibility = Visibility.Visible;
                transportBar.Visibility = Visibility.Visible;
                statusBar.Visibility = Visibility.Visible;
            }
        }

        // ---------------- side features ----------------
        void Shot()
        {
            if (!screenV.Ready) { Say("还没打开视频"); return; }
            try
            {
                FrameworkElement el = screenHost;
                int w = (int)Math.Round(el.ActualWidth);
                int h = (int)Math.Round(el.ActualHeight);
                if (w <= 0 || h <= 0) { Say("画面尺寸异常"); return; }
                RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(el);
                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));

                string d = screenPath != null ? Path.GetDirectoryName(screenPath) : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                string b = screenPath != null ? Path.GetFileNameWithoutExtension(screenPath) : "shot";
                string path = Path.Combine(d, b + "_" + DateTime.Now.ToString("HH-mm-ss") + ".png");
                using (FileStream fs = File.Create(path)) enc.Save(fs);
                Say("截图已保存：" + Path.GetFileName(path));
            }
            catch (Exception ex) { Say("截图失败：" + ex.Message); }
        }

        string BookmarkFile()
        {
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LecturePlayer");
            if (!Directory.Exists(d)) Directory.CreateDirectory(d);
            return Path.Combine(d, "bookmarks.txt");
        }

        void Bookmark()
        {
            if (!screenV.Ready) { Say("还没打开视频"); return; }
            try
            {
                TimeSpan t = TimeSpan.FromMilliseconds(Math.Max(0, screenV.Time));
                string line = string.Format("{0:yyyy-MM-dd HH:mm:ss}\t{1}\t{2}\t{3}",
                    DateTime.Now,
                    screenPath != null ? Path.GetFileName(screenPath) : "?",
                    Fmt(t),
                    (int)t.TotalSeconds);
                File.AppendAllText(BookmarkFile(), line + Environment.NewLine, System.Text.Encoding.UTF8);
                Say("已记书签 " + Fmt(t) + "  ->  " + BookmarkFile());
            }
            catch (Exception ex) { Say("书签失败：" + ex.Message); }
        }

        void Say(string msg)
        {
            statusLabel.Text = msg;
            statusLabel.Foreground = ACCENT;
            sayTimer.Stop();
            sayTimer.Start();
        }

        // ---------------- input ----------------
        void OnKeyDown(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && isFullscreen) { SetFullscreen(false); e.Handled = true; return; }
            if (e.Key == Key.Space) { TogglePlay(); e.Handled = true; return; }
            if (e.Key == Key.Left) { SeekBy(e.KeyboardDevice.Modifiers == ModifierKeys.Shift ? -30 : -5); e.Handled = true; return; }
            if (e.Key == Key.Right) { SeekBy(e.KeyboardDevice.Modifiers == ModifierKeys.Shift ? 30 : 5); e.Handled = true; return; }
            if (e.Key == Key.J) { SeekBy(-10); e.Handled = true; return; }
            if (e.Key == Key.L) { SeekBy(10); e.Handled = true; return; }
            if (e.Key == Key.O) { OpenDialog(); e.Handled = true; return; }
            if (e.Key == Key.F) { SetFullscreen(!isFullscreen); e.Handled = true; return; }
            if (e.Key == Key.T) { ToggleTopmost(); e.Handled = true; return; }
            if (e.Key == Key.M) { ToggleMini(); e.Handled = true; return; }
            if (e.Key == Key.N) { ToggleMute(); e.Handled = true; return; }
            if (e.Key == Key.B) { Bookmark(); e.Handled = true; return; }
            if (e.Key == Key.S) { Shot(); e.Handled = true; return; }
            if (e.Key == Key.D1 || e.Key == Key.NumPad1) { ApplyLayout(0); e.Handled = true; return; }
            if (e.Key == Key.D2 || e.Key == Key.NumPad2) { ApplyLayout(1); e.Handled = true; return; }
            if (e.Key == Key.D3 || e.Key == Key.NumPad3) { ApplyLayout(2); e.Handled = true; return; }
            if (e.Key == Key.OemOpenBrackets) { SetOffset(offsetSec - 0.02); e.Handled = true; return; }
            if (e.Key == Key.OemCloseBrackets) { SetOffset(offsetSec + 0.02); e.Handled = true; return; }
            if (e.Key == Key.OemPlus || e.Key == Key.Add) { SetSpeed(speed + 0.05); e.Handled = true; return; }
            if (e.Key == Key.OemMinus || e.Key == Key.Subtract) { SetSpeed(speed - 0.05); e.Handled = true; return; }
            if (e.Key == Key.D0 || e.Key == Key.NumPad0) { SetSpeed(1.0); e.Handled = true; return; }
        }

        // ---------------- lifecycle ----------------
        void OnSourceInit(object s, EventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle;
            HwndSource src = HwndSource.FromHwnd(hwnd);
            if (src != null) src.AddHook(WndProc);
            RegisterHotKey(hwnd, 1, MOD_CONTROL | MOD_ALT, 0x20);
            RegisterHotKey(hwnd, 2, MOD_CONTROL | MOD_ALT, 0x25);
            RegisterHotKey(hwnd, 3, MOD_CONTROL | MOD_ALT, 0x27);
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == 1) TogglePlay();
                else if (id == 2) SeekBy(-10);
                else if (id == 3) SeekBy(10);
                handled = true;
            }
            return IntPtr.Zero;
        }

        void OnLoaded(object s, RoutedEventArgs e)
        {
            Focus();
            if (Pending != null)
            {
                List<string> keep = new List<string>();
                foreach (string a in Pending) { if (a == "--debug") { debug = true; try { File.Delete(Path.Combine(Path.GetTempPath(), "lp-sync.txt")); } catch { } } else if (a == "--nofix") { nofix = true; } else keep.Add(a); }
                Pending = keep.ToArray();
            }
            if (Pending != null && Pending.Length >= 2) Load(Pending[0], Pending[1]);
            else if (Pending != null && Pending.Length == 1) Load(Pending[0], null);
        }

        void OnClosed(object s, EventArgs e)
        {
            closing = true;
            try { UnregisterHotKey(hwnd, 1); UnregisterHotKey(hwnd, 2); UnregisterHotKey(hwnd, 3); } catch { }
            try { screenV.Dispose(); } catch { }
            try { speakerV.Dispose(); } catch { }
            if (secondWindow != null) { try { secondWindow.Close(); } catch { } }
        }
    }
}
