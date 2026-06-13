namespace FormGuard.Models;

/// <summary>
/// The normalised position of a single form section.
///
/// We deliberately do NOT compare raw pixel coordinates — those vary by OS,
/// font rendering and screen size and would make the test flaky across machines.
/// Instead we reduce a section's position to two environment-stable invariants:
///   • which column it lives in, and
///   • its vertical order within that column.
/// A section that "moves" (the exact scenario an MS patch caused) changes one
/// of these, regardless of the machine the test runs on.
/// </summary>
public sealed class SectionLayout
{
    /// <summary>The Power Apps logical anchor, e.g. "casedetails_section".</summary>
    public string DataId { get; set; } = "";

    /// <summary>Human friendly label, used in reports.</summary>
    public string Label { get; set; } = "";

    /// <summary>1-based column the section's centre falls into.</summary>
    public int Column { get; set; }

    /// <summary>0-based vertical order of the section within its column.</summary>
    public int OrderInColumn { get; set; }

    /// <summary>Informational only (not compared): left edge as a fraction of form width.</summary>
    public double RelativeX { get; set; }

    /// <summary>Informational only (not compared): top edge as a fraction of form height.</summary>
    public double RelativeY { get; set; }
}
