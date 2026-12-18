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
        _encoders = encoders;
        UpdateCodecs(Codec.SelectedItem as string);
        ValidateDraft();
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
            var options = new WebExportOptions(container.ToLowerInvariant(), codec, IncludeAudio.IsChecked == true,
                Heights[Resolution.SelectedIndex], seconds, limit, SafetyMarginPercent);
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
