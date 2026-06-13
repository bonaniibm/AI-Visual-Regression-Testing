using FormGuard;
using FormGuard.Ai;
using FormGuard.Diagnostics;
using FormGuard.Models;
using Microsoft.Playwright;

// A self-contained narrative: run the functional check and the layout guard
// against (a) the approved form and (b) the same form after a patch moved a
// section. The functional check stays green on the broken form while the layout
// guard catches the move. If an Azure AI Foundry project is configured, an
// Azure AI Agent then writes a stakeholder-friendly analysis of what changed.

string baseDir = AppContext.BaseDirectory;
string Asset(string f) => Path.Combine(baseDir, "assets", f);
string baselinePath = Path.Combine(baseDir, "baselines", "case-form.general.baseline.json");

var inspector = new FormLayoutInspector();
var comparer = new LayoutComparer();
var diagnoser = new RuleBasedDiagnoser();
var aiDiagnoser = AzureAiAgentDiagnoser.FromEnvironment();   // null unless configured
var baseline = await FingerprintStore.LoadAsync(baselinePath);

using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1280, Height = 1024 } });

Console.WriteLine();
Console.WriteLine("============================================================");
Console.WriteLine("  Dynamics Form Layout Guard - proof of concept");
Console.WriteLine("============================================================");
Console.WriteLine(aiDiagnoser is null
    ? "  AI analysis : OFF (set FORMGUARD_AI_PROJECT_ENDPOINT + FORMGUARD_AI_MODEL_DEPLOYMENT to enable)"
    : "  AI analysis : ON  (Azure AI Agents)");

await RunScenarioAsync("1. APPROVED form  (case-form-baseline.html)", "case-form-baseline.html");
await RunScenarioAsync("2. PATCHED form   (case-form-patched.html)  <- a section moved", "case-form-patched.html");

Console.WriteLine();
Console.WriteLine("Takeaway: the functional check passes on BOTH forms. Only the");
Console.WriteLine("layout guard notices that 'Case Details' moved column.");
Console.WriteLine();

async Task RunScenarioAsync(string heading, string htmlFile)
{
    Console.WriteLine();
    Console.WriteLine(heading);
    Console.WriteLine(new string('-', heading.Length));

    await page.SetContentAsync(await File.ReadAllTextAsync(Asset(htmlFile)));

    // ---- Conventional functional check -------------------------------------
    var title = page.Locator("[data-id='title.fieldControl']");
    bool functionalOk;
    try
    {
        await title.FillAsync("Customer cannot log in");
        functionalOk = await title.InputValueAsync() == "Customer cannot log in";
    }
    catch { functionalOk = false; }
    Console.WriteLine($"  Functional check : {(functionalOk ? "PASS  (field located and editable)" : "FAIL")}");

    // ---- Layout guard (deterministic) --------------------------------------
    var current = await inspector.CaptureAsync(page, "General");
    LayoutDiff diff = comparer.Compare(baseline, current);

    Console.WriteLine($"  Layout guard     : {(diff.HasRegressions ? "REGRESSION DETECTED" : "OK  (matches approved baseline)")}");
    if (diff.HasRegressions)
    {
        foreach (var line in diagnoser.Describe(diff).Split(Environment.NewLine))
            Console.WriteLine($"      {line}");

        // ---- AI explainer (Azure AI Agents) --------------------------------
        if (aiDiagnoser is not null)
        {
            Console.WriteLine("  AI agent analysis (Azure AI Agents):");
            try
            {
                string analysis = await aiDiagnoser.AnalyzeAsync(diff);
                foreach (var line in analysis.Split(Environment.NewLine))
                    Console.WriteLine($"      {line}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"      (AI call failed: {ex.Message})");
                Console.WriteLine("      Check the endpoint/deployment and that you have signed in (az login).");
            }
        }
    }
}
