using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace FormGuard.Tests;

/// <summary>
/// These tests demonstrate the BLIND SPOT. A conventional functional test finds
/// a field by its stable anchor and exercises it. It does not care where on the
/// form that field sits — so it stays GREEN even after a section has been moved.
///
/// Both tests pass. That is the point: functional coverage would NOT have caught
/// the regression.
/// </summary>
[TestFixture]
public class FunctionalBlindSpotTests : PageTest
{
    private static string Asset(string file) =>
        Path.Combine(TestContext.CurrentContext.TestDirectory, "assets", file);

    private async Task LoadAsync(string file) =>
        await Page.SetContentAsync(await File.ReadAllTextAsync(Asset(file)));

    [Test]
    public async Task Functional_test_passes_on_the_approved_form()
    {
        await LoadAsync("case-form-baseline.html");

        var title = Page.Locator("[data-id='title.fieldControl']");
        await title.FillAsync("Customer cannot log in");

        await Expect(title).ToHaveValueAsync("Customer cannot log in");
    }

    [Test]
    public async Task Functional_test_STILL_passes_after_the_section_was_moved()
    {
        // The patch moved 'Case Details' to a different column, but the field is
        // still locatable and editable, so this conventional check is happy.
        await LoadAsync("case-form-patched.html");

        var title = Page.Locator("[data-id='title.fieldControl']");
        await title.FillAsync("Customer cannot log in");

        await Expect(title).ToHaveValueAsync("Customer cannot log in");
        // GREEN — the layout regression sailed straight through.
    }
}
