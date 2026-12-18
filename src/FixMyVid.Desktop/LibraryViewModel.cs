using System.IO;
using System.Text.RegularExpressions;

namespace FixMyVid.Next;

internal enum LibraryFilter { All, Attention, Compatible, Errors, Issues, Warnings, HealthErrors }

internal sealed record LibrarySelection(List<AnalysisItem> Marked, int Hidden, bool HasErrors, AnalysisItem? Focus)
{
    public List<AnalysisItem> Targets => Hidden > 0 || HasErrors ? [] :
        Marked.Count > 0 ? Marked : Focus is { Status: not "ERROR" } ? [Focus] : [];
}

internal sealed class LibraryViewModel
{
    public List<AnalysisItem> Items { get; } = [];
    public IReadOnlyList<AnalysisItem> Visible { get; private set; } = Array.Empty<AnalysisItem>();
    private readonly HashSet<AnalysisItem> _visible = [];
    private readonly List<AnalysisItem> _matches = [];

    public AnalysisItem? Filter(LibraryFilter filter, string? search, AnalysisItem? focus)
    {
        var query = search?.Trim();
        _matches.Clear();
        foreach (var item in Items)
        {
            if (!Matches(item, filter)) continue;
            if (!string.IsNullOrEmpty(query) && !item.RelativePath.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            _matches.Add(item);
        }

        // WPF keeps its sort, scroll position and realized rows when the result is unchanged.
        if (!_matches.SequenceEqual(Visible))
        {
            Visible = _matches.ToArray();
            _visible.Clear();
            _visible.UnionWith(Visible);
        }
        _matches.Clear();
        return focus is not null && _visible.Contains(focus) ? focus : Visible.FirstOrDefault();
    }

    private static bool Matches(AnalysisItem item, LibraryFilter filter) => filter switch
    {
        LibraryFilter.Attention => item.Status != "OK",
        LibraryFilter.Compatible => item.Status == "OK",
        LibraryFilter.Errors => item.Status == "ERROR",
        LibraryFilter.Issues => item.Health is { Severity: > HealthSeverity.OK },
        LibraryFilter.Warnings => item.Health?.Severity == HealthSeverity.Warning,
        LibraryFilter.HealthErrors => item.Health?.Severity == HealthSeverity.Error,
        _ => true
    };

    public LibrarySelection Selection(AnalysisItem? focus)
    {
        List<AnalysisItem> marked = [];
        var hidden = 0;
        var errors = false;
        foreach (var item in Items)
        {
            if (!item.SelectedForAction) continue;
            marked.Add(item);
            if (!_visible.Contains(item)) hidden++;
            errors |= item.Status == "ERROR";
        }
        return new(marked, hidden, errors, focus is not null && _visible.Contains(focus) ? focus : null);
    }

    public void ClearMarks(bool hiddenOnly = false)
    {
        foreach (var item in Items)
            if (!hiddenOnly || !_visible.Contains(item)) item.SelectedForAction = false;
    }

    public int MarkVisible(Func<AnalysisItem, bool>? matches = null)
    {
        var added = 0;
        foreach (var item in Visible)
        {
            if (item.SelectedForAction || item.Status == "ERROR" || matches?.Invoke(item) == false) continue;
            item.SelectedForAction = true;
            added++;
        }
        return added;
    }

    internal static (string Directory, string Title, int Number)? DetectSeason(string value)
    {
        var name = Path.GetFileNameWithoutExtension(value);
        var match = Regex.Match(name, @"(?<![\p{L}\d])(?:s(?<season>[0-9]{1,2})[ ._-]?e|(?<season>[0-9]{1,2})x)[0-9]{1,3}(?!\d)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        var folder = Path.GetDirectoryName(value) ?? "";
        var title = Regex.Replace(name[..match.Index], @"[ ._-]+", " ").Trim();
        if (title.Length == 0)
        {
            title = Path.GetFileName(folder);
            if (Regex.IsMatch(title, @"^(?:season|temporada|s)[ ._-]*\d+$", RegexOptions.IgnoreCase))
                title = Path.GetFileName(Path.GetDirectoryName(folder)) ?? "";
            if (title.Length == 0) return null;
        }
        return (folder.ToUpperInvariant(), title.ToUpperInvariant(), int.Parse(match.Groups["season"].Value));
    }
}
