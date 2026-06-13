using FormGuard.Diagnostics;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace FormGuard.Tests;

/// <summary>
/// These tests demonstrate the CATCH. The layout guard fingerprints the form and
/// compares it to the approved baseline, so a moved section fails the check with
/// a precise, human-readable explanation.
/// </summary>
[TestFixture]
public class LayoutRegressionTests : PageTest
{
    private readonly FormLayoutInspector _inspector = new();
    private readonly LayoutComparer _comparer = new();

    private static string Dir => TestContext.CurrentContext.TestDirectory;
    private static string Asset(string file) => Path.Combine(Dir, "assets", file);
    private static string BaselinePath => Path.Combine(Dir, "baselines", "case-form.general.baseline.json");

    private async Task LoadAsync(string file) =>
        await Page.SetContentAsync(await File.ReadAllTextAsync(Asset(file)));

    [Test]
    public async Task Approved_form_matches_the_baseline()
    {
        await LoadAsync("case-form-baseline.html");

        var current = await _inspector.CaptureAsync(Page, "General");
        var baseline = await FingerprintStore.LoadAsync(BaselinePath);

        var diff = _comparer.Compare(baseline, current);

        Assert.That(diff.HasRegressions, Is.False,
            "The approved form should match its own committed fingerprint.");
    }

    [Test]
    public async Task Moved_section_is_detected_as_a_layout_regression()
    {
        await LoadAsync("case-form-patched.html");

        var current = await _inspector.CaptureAsync(Page, "General");
        var baseline = await FingerprintStore.LoadAsync(BaselinePath);

        var diff = _comparer.Compare(baseline, current);

        // Print the diagnosis so it shows up in the test output.
        TestContext.Out.WriteLine(new RuleBasedDiagnoser().Describe(diff));

        Assert.That(diff.HasRegressions, Is.True,
            "The moved 'Case Details' section must be detected.");

        var moved = diff.Moved.SingleOrDefault(m => m.DataId == "casedetails_section");
        Assert.That(moved, Is.Not.Null, "'Case Details' should be reported as moved.");
        Assert.Multiple(() =>
        {
            Assert.That(moved!.FromColumn, Is.EqualTo(1), "It started in the left column.");
            Assert.That(moved.ToColumn, Is.EqualTo(2), "It ended up in the right column.");
        });
    }

    /// <summary>
    /// Run manually (it is [Explicit]) to regenerate the committed baseline JSON,
    /// for example after you intentionally approve a new layout.
    ///   dotnet test --filter "Name=Regenerate_the_baseline"
    /// </summary>
    [Test, Explicit("Regenerates the committed baseline JSON from the approved form.")]
    public async Task Regenerate_the_baseline()
    {
        await LoadAsync("case-form-baseline.html");
        var fingerprint = await _inspector.CaptureAsync(Page, "General");

        // Write back into the source tree (../../../baselines from the test bin dir).
        var sourcePath = Path.GetFullPath(
            Path.Combine(Dir, "..", "..", "..", "..", "..", "baselines", "case-form.general.baseline.json"));

        await FingerprintStore.SaveAsync(fingerprint, sourcePath);
        TestContext.Out.WriteLine($"Baseline written to: {sourcePath}");
    }
}
