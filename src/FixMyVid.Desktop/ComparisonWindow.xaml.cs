using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace FixMyVid.Next;

public partial class ComparisonWindow : Window
{
    private readonly string _path;
    private readonly MediaPlayer _player = new() { ScrubbingEnabled = true, Volume = 0 };
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private bool _ready;
    private bool _playing;
    private bool _updatingTime;

    internal ComparisonWindow(string path)
    {
        _path = path;
        InitializeComponent();
        SourceInitialized += (_, _) => DialogSizing.Constrain(this);
        _clock.Tick += (_, _) => RenderTime();
        _player.MediaOpened += (_, _) => OpenMedia();
        _player.MediaEnded += (_, _) => SetPlaying(false);
        _player.MediaFailed += (_, _) =>
        {
            SetPlaying(false);
            _ready = PlayButton.IsEnabled = SeekSlider.IsEnabled = false;
            ComparisonStatus.Text = "Windows could not play this preview. Open it in your player.";
        };
        Loaded += (_, _) => _player.Open(new Uri(_path, UriKind.Absolute));
        DpiChanged += (_, _) => ArrangePreview();
        Closed += (_, _) =>
        {
            _clock.Stop();
            _player.Close();
        };
    }

    private void OpenMedia()
    {
        var width = _player.NaturalVideoWidth;
        var height = _player.NaturalVideoHeight;
        if (width <= 0 || (width & 1) != 0 || height <= 0)
        {
            ComparisonStatus.Text = "The preview does not contain two matched panes.";
            return;
        }
        var paneWidth = width / 2;
        // Both views sample one decoded picture from the same clock.
        var video = new VideoDrawing { Player = _player, Rect = new Rect(0, 0, width, height) };
        BeforeFrame.Fill = new DrawingBrush(video)
        {
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, paneWidth, height), Stretch = Stretch.Fill
        };
        AfterFrame.Fill = new DrawingBrush(video)
        {
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(paneWidth, 0, paneWidth, height), Stretch = Stretch.Fill
        };
        _ready = PlayButton.IsEnabled = true;
        if (_player.NaturalDuration.HasTimeSpan)
        {
            SeekSlider.Maximum = _player.NaturalDuration.TimeSpan.TotalSeconds;
            SeekSlider.IsEnabled = true;
        }
        ComparisonStatus.Text = $"{paneWidth} × {height} · synchronized preview";
        ArrangePreview();
        SetPlaying(true);
    }

    private void ArrangePreview()
    {
        if (!_ready) return;
        var actualSize = ActualSizeCheck.IsChecked == true;
        Viewport.HorizontalScrollBarVisibility = Viewport.VerticalScrollBarVisibility =
            actualSize ? System.Windows.Controls.ScrollBarVisibility.Auto : System.Windows.Controls.ScrollBarVisibility.Disabled;
        var dpi = VisualTreeHelper.GetDpi(Viewport);
        var size = ComparisonLayout.Size(_player.NaturalVideoWidth / 2, _player.NaturalVideoHeight,
            Viewport.ActualWidth, Viewport.ActualHeight, actualSize, dpi.DpiScaleX, dpi.DpiScaleY);
        PreviewFrame.Width = size.Width;
        PreviewFrame.Height = size.Height;
        UpdateSplit();
    }

    private void UpdateSplit()
    {
        if (!_ready) return;
        var split = ComparisonLayout.Divider(PreviewFrame.Width, SplitSlider.Value);
        AfterFrame.Clip = new RectangleGeometry(new Rect(split, 0, PreviewFrame.Width - split, PreviewFrame.Height));
        SplitLine.Margin = new Thickness(split, 0, 0, 0);
        SplitLine.Visibility = SplitSlider.Value is > 0 and < 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Viewport_SizeChanged(object sender, SizeChangedEventArgs e) => ArrangePreview();
    private void Zoom_Changed(object sender, RoutedEventArgs e) => ArrangePreview();
    private void Split_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateSplit();

    private void Preview_DragStart(object sender, MouseButtonEventArgs e)
    {
        if (!_ready || PreviewFrame.Width <= 0) return;
        PreviewFrame.CaptureMouse();
        MoveSplit(e.GetPosition(PreviewFrame).X);
    }

    private void Preview_Drag(object sender, MouseEventArgs e)
    {
        if (PreviewFrame.IsMouseCaptured) MoveSplit(e.GetPosition(PreviewFrame).X);
    }

    private void Preview_DragEnd(object sender, MouseButtonEventArgs e) => PreviewFrame.ReleaseMouseCapture();

    private void MoveSplit(double x) => SplitSlider.Value = Math.Clamp(x / PreviewFrame.Width, 0, 1);

    private void Seek_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _updatingTime) return;
        _player.Position = TimeSpan.FromSeconds(e.NewValue);
        RenderTime();
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_ready) SetPlaying(!_playing);
    }

    private void SetPlaying(bool playing)
    {
        _playing = playing;
        if (playing)
        {
            if (SeekSlider.IsEnabled && _player.Position.TotalSeconds >= SeekSlider.Maximum)
                _player.Position = TimeSpan.Zero;
            _player.Play();
            _clock.Start();
        }
        else
        {
            _player.Pause();
            _clock.Stop();
        }
        PlayButton.Content = playing ? "Pause" : "Play";
        RenderTime();
    }

    private void RenderTime()
    {
        if (!_ready || !SeekSlider.IsEnabled || SeekSlider.IsMouseCaptureWithin) return;
        var duration = TimeSpan.FromSeconds(SeekSlider.Maximum);
        var position = _player.Position;
        _updatingTime = true;
        SeekSlider.Value = Math.Clamp(position.TotalSeconds, 0, duration.TotalSeconds);
        _updatingTime = false;
        TimeText.Text = $"{position:mm\\:ss\\.f} / {duration:mm\\:ss\\.f}";
    }

    private void OpenExternal_Click(object sender, RoutedEventArgs e)
    {
        if (_playing) SetPlaying(false);
        try { Process.Start(new ProcessStartInfo(_path) { UseShellExecute = true }); }
        catch (Exception ex) { ComparisonStatus.Text = ex.Message; }
    }
}
