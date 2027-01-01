using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace FixMyVid.Next;

public partial class WebExportEditor : UserControl
{
    private static readonly int[] Heights = [0, 1080, 720, 480];
    private IReadOnlySet<string>? _encoders;
    private RestorationMedia? _source;
    private bool _updating;
    internal bool HasSource => _source is not null;
    internal event Action? Changed;
    internal WebExportOptions? Request { get; private set; }

    public WebExportEditor()
    {
        _updating = true;
        InitializeComponent();
        Unloaded += (_, _) => _preview?.Cancel();
        Profile.ItemsSource = WebExportOptions.Profiles.Select(item => item.Name);
        Container.ItemsSource = WebExportOptions.Containers.Select(value => value.ToUpperInvariant());
        Resolution.ItemsSource = Heights.Select(value => value == 0 ? "Original" : $"{value}p");
        Profile.SelectedIndex = 0;
        _updating = false;
        ApplyProfile();
    }

    internal void SetSource(RestorationMedia source, IReadOnlySet<string> encoders)
    {
        _source = source;
        ResetClip(this, new RoutedEventArgs());
        Strip.Attach(ClipIn, ClipOut, FrameRequested);
        _encoders = encoders;
        UpdateCodecs(Codec.SelectedItem as string);
        ValidateDraft();
    }

    internal Func<double, CancellationToken, Task<byte[]>>? FrameRequested { get; set; }
    private CancellationTokenSource? _preview;
    private static string Time(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);
    private void ResetClip(object sender, RoutedEventArgs e)
    {
        if (_source is null || !double.IsFinite(_source.Duration) || _source.Duration <= 0) return;
        _updating = true;
        ClipIn.Maximum = ClipOut.Maximum = _source.Duration;
        ClipIn.Value = 0;
        ClipOut.Value = _source.Duration;
        InText.Text = Time(0);
        OutText.Text = Time(_source.Duration);
        DurationLimit.Clear();
        _updating = false;
        ValidateDraft();
        Preview(0);
    }

    private void Slide(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || _source is null) return;
        _updating = true;
        (sender == ClipIn ? InText : OutText).Text = Time(e.NewValue);
        _updating = false;
        ValidateDraft();
        Preview(e.NewValue);
    }

    private void EditClip(object sender, TextChangedEventArgs e)
    {
        if (_updating || _source is null) return;
        var text = ((TextBox)sender).Text;
        if (TimeSpan.TryParseExact(text, [@"hh\:mm\:ss\.fff", @"hh\:mm\:ss"], CultureInfo.InvariantCulture, out var value))
        {
            _updating = true;
            (sender == InText ? ClipIn : ClipOut).Value = value.TotalSeconds;
            _updating = false;
            Preview(value.TotalSeconds);
        }
        ValidateDraft();
    }

    private async void Preview(double time)
    {
        _preview?.Cancel();
        if (!IsLoaded || FrameRequested is not { } read || _source is null) return;
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        _preview = request;
        var position = Math.Min(time, Math.Max(0, _source.Duration - .1));
        try
        {
            await Task.Delay(170, request.Token);
            var bytes = await Task.Run(() => read(position, request.Token), request.Token);
            if (request.IsCancellationRequested || bytes.Length == 0) return;
            using var stream = new System.IO.MemoryStream(bytes);
            ClipFrame.Source = System.Windows.Media.Imaging.BitmapFrame.Create(stream,
                System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        }
        catch (Exception ex) when (ex is OperationCanceledException or System.IO.IOException or InvalidOperationException or
            System.ComponentModel.Win32Exception or FormatException or NotSupportedException or UnauthorizedAccessException)
        { if (!request.IsCancellationRequested) ClipFrame.Source = null; }
        finally { if (_preview == request) _preview = null; }
    }

    internal void Report(string message) => Status.Text = message;

    private void Profile_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating) ApplyProfile();
    }

    private void ApplyProfile()
    {
        if (Profile.SelectedIndex < 0) return;
        _updating = true;
        var options = WebExportOptions.Profiles[Profile.SelectedIndex].Options;
        Container.SelectedItem = options.Container.ToUpperInvariant();
        UpdateCodecs(options.Codec);
        IncludeAudio.IsChecked = options.Audio;
        Resolution.SelectedIndex = Array.IndexOf(Heights, options.MaxHeight);
        Limit.Text = options.MaxMegabytes?.ToString(CultureInfo.InvariantCulture) ?? "Free";
        DurationLimit.Clear();
        _updating = false;
        ValidateDraft();
    }

    private void Container_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        UpdateCodecs(Codec.SelectedItem as string);
        ValidateDraft();
    }

    private void UpdateCodecs(string? preferred)
    {
        var container = ((string?)Container.SelectedItem)?.ToLowerInvariant();
        var available = WebExportOptions.Codecs.Where(codec => container is not null &&
            WebExportOptions.Compatible(container, codec) &&
            (_encoders is null || RestorationEngine.WebEncoder(codec, _encoders) is not null)).ToArray();
        Codec.ItemsSource = available;
        Codec.SelectedItem = preferred is not null && available.Contains(preferred) ? preferred : available.FirstOrDefault();
    }

    private void Input_Changed(object sender, RoutedEventArgs e)
    {
        if (!_updating) ValidateDraft();
    }

    internal int SafetyMarginPercent
    {
        get => _safetyMarginPercent;
        set { _safetyMarginPercent = value; ValidateDraft(); }
    }
    private int _safetyMarginPercent = 6;

    private void ValidateDraft()
    {
        Request = null;
        try
        {
            if (_source is null) { Summary.Text = "Reading source and available FFmpeg encoders…"; return; }
            if (Container.SelectedItem is not string container || Codec.SelectedItem is not string codec || Resolution.SelectedIndex < 0)
                throw new InvalidOperationException("No supported encoder is available for this container.");
            double? seconds = null;
            if (!string.IsNullOrWhiteSpace(DurationLimit.Text))
            {
                if (!double.TryParse(DurationLimit.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out var value) &&
                    !double.TryParse(DurationLimit.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
                    throw new InvalidOperationException("Enter maximum duration in seconds.");
                seconds = value;
            }
            int? limit = null;
            if (!string.IsNullOrWhiteSpace(Limit.Text) && !Limit.Text.Trim().Equals("Free", StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(Limit.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mb) || mb <= 0)
                    throw new InvalidOperationException("Enter a positive whole number in MB, or Free.");
                limit = mb;
            }
            string[] formats = [@"hh\:mm\:ss\.fff", @"hh\:mm\:ss"];
            if (!TimeSpan.TryParseExact(InText.Text, formats, CultureInfo.InvariantCulture, out var start) ||
                !TimeSpan.TryParseExact(OutText.Text, formats, CultureInfo.InvariantCulture, out var end) ||
                end <= start || end.TotalSeconds > _source.Duration + .001)
                throw new InvalidOperationException("Use HH:MM:SS.mmm and set Out after In within the video.");
            if (start > TimeSpan.Zero || end.TotalSeconds < _source.Duration - .001)
                seconds = Math.Min(seconds ?? double.MaxValue, (end - start).TotalSeconds);
            var options = new WebExportOptions(container.ToLowerInvariant(), codec, IncludeAudio.IsChecked == true,
                Heights[Resolution.SelectedIndex], seconds, limit, SafetyMarginPercent, start.TotalSeconds);
            var plan = WebExportPlan.Create(options, _source);
            if (plan.AudioKbps > 0 && _encoders?.Contains(options.Container == "webm" ? "libopus" : "aac") != true)
                throw new InvalidOperationException("The audio encoder is unavailable. Change container or turn off audio.");
            Summary.Text = plan.Summary + (limit is null ? "" : $" · {SafetyMarginPercent}% reserve");
            Request = options;
        }
        catch (InvalidOperationException ex) { Summary.Text = ex.Message; }
        finally { Changed?.Invoke(); }
    }
}
