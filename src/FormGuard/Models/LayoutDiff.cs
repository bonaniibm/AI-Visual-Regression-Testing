namespace FormGuard.Models;

/// <summary>Describes a section that changed position between two fingerprints.</summary>
public sealed class MovedSection
{
    public string DataId { get; set; } = "";
    public string Label { get; set; } = "";
    public int FromColumn { get; set; }
    public int ToColumn { get; set; }
    public int FromOrderInColumn { get; set; }
    public int ToOrderInColumn { get; set; }

    public bool ColumnChanged => FromColumn != ToColumn;
    public bool OrderChanged => FromOrderInColumn != ToOrderInColumn;
}

/// <summary>The result of comparing a live form against its approved baseline.</summary>
public sealed class LayoutDiff
{
    public string Tab { get; set; } = "";
    public List<MovedSection> Moved { get; } = new();
    public List<SectionLayout> Added { get; } = new();
    public List<SectionLayout> Removed { get; } = new();

    /// <summary>True when the live form no longer matches the approved layout.</summary>
    public bool HasRegressions => Moved.Count > 0 || Added.Count > 0 || Removed.Count > 0;
}
