namespace FormGuard.Models;

/// <summary>
/// A serialisable "fingerprint" of a form tab's layout. This is what you commit
/// to source control as the approved baseline. A pull request (or a Microsoft
/// patch) that moves a section produces a clean, reviewable JSON diff.
/// </summary>
public sealed class FormLayoutFingerprint
{
    public string Tab { get; set; } = "";

    public int ColumnCount { get; set; }

    public List<SectionLayout> Sections { get; set; } = new();
}
