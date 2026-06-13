using System.Text.Json;
using FormGuard;
using FormGuard.Ai;
using FormGuard.Diagnostics;
using FormGuard.Models;
using Microsoft.Playwright;

bool discover = args.Length > 0 &&
    args[0].Equals("discover", StringComparison.OrdinalIgnoreCase);

string? configFile = null;
foreach (var dir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
{
    var candidate = Path.Combine(dir, "appsettings.json");
    if (File.Exists(candidate)) { configFile = candidate; break; }
}
if (configFile is null)
{
    Console.Error.WriteLine(
        "Could not find appsettings.json.\n" +
        "  1. Copy appsettings.sample.json to a NEW file called appsettings.json.\n" +
        "  2. Run from inside the samples/RealDynamics folder.");
    return 2;
}

string root = Path.GetDirectoryName(Path.GetFullPath(configFile))!;
string ResolveUnder(string path) => Path.IsPathRooted(path) ? path : Path.Combine(root, path);
Console.WriteLine($"Using config: {configFile}");

var cfg = JsonSerializer.Deserialize<SampleConfig>(
    await File.ReadAllTextAsync(configFile),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

if (cfg is null || string.IsNullOrWhiteSpace(cfg.ModelDrivenAppUrl) ||
    cfg.ModelDrivenAppUrl.Contains("PASTE", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("appsettings.json is missing a real ModelDrivenAppUrl.");
    return 2;
}

string storageStatePath = string.IsNullOrWhiteSpace(cfg.StorageStatePath) ? "" : ResolveUnder(cfg.StorageStatePath);
string baselinePath = ResolveUnder(cfg.BaselinePath);

var comparer = new LayoutComparer();
var diagnoser = new RuleBasedDiagnoser();

using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync(new()
{
    Headless = cfg.Headless,
    Channel = "msedge"
});

var contextOptions = new BrowserNewContextOptions
{
    ViewportSize = new() { Width = cfg.ViewportWidth, Height = cfg.ViewportHeight }
};
if (!string.IsNullOrWhiteSpace(storageStatePath) && File.Exists(storageStatePath))
{
    contextOptions.StorageStatePath = storageStatePath;
    Console.WriteLine($"Using saved session: {storageStatePath}");
}
else
{
    Console.WriteLine($"WARNING: no saved session at '{storageStatePath}'. The page may show a sign-in screen.");
}

await using var context = await browser.NewContextAsync(contextOptions);
var page = await context.NewPageAsync();

Console.WriteLine($"Navigating to: {cfg.ModelDrivenAppUrl}");
await page.GotoAsync(cfg.ModelDrivenAppUrl, new()
{
    WaitUntil = WaitUntilState.DOMContentLoaded,
    Timeout = cfg.FormReadyTimeoutMs
});

try
{
    await page.WaitForFunctionAsync(@"() => {
        try {
            return !!(window.Xrm && Xrm.Page && Xrm.Page.ui && Xrm.Page.data
                && Xrm.Page.data.entity && Xrm.Page.ui.getFormType
                && Xrm.Page.ui.getFormType() !== 0);
        } catch (e) { return false; }
    }", null, new() { Timeout = cfg.FormReadyTimeoutMs });
    Console.WriteLine("Form runtime is ready.");
}
catch (TimeoutException)
{
    Console.Error.WriteLine("Timed out waiting for the Xrm form. Check the saved session and the URL.");
    return 2;
}

const string XrmDumpScript = @"() => {
    try {
        var fc = (window.Xrm && Xrm.Page) ? Xrm.Page : null;
        if (!fc || !fc.ui) return { ok: false, tabs: [] };
        var tabs = [];
        fc.ui.tabs.forEach(function (tab) {
            var sections = [];
            tab.sections.forEach(function (sec) {
                var controls = [];
                sec.controls.forEach(function (ctrl) {
                    try { controls.push(ctrl.getName()); } catch (e) {}
                });
                sections.push({
                    name: sec.getName(),
                    label: (sec.getLabel && sec.getLabel()) || sec.getName(),
                    controls: controls
                });
            });
            tabs.push({
                name: tab.getName(),
                label: (tab.getLabel && tab.getLabel()) || tab.getName(),
                sections: sections
            });
        });
        return { ok: true, tabs: tabs };
    } catch (e) { return { ok: false, tabs: [] }; }
}";

if (discover)
{
    var model = await page.EvaluateAsync<JsonElement>(XrmDumpScript);
    if (!model.GetProperty("ok").GetBoolean())
    {
        Console.Error.WriteLine("Could not read the form via Xrm.Page. Is this an entity record form?");
        return 2;
    }

    Console.WriteLine();
    Console.WriteLine("FORM STRUCTURE (from the Xrm client API - independent of DOM/iframe/shadow-DOM):");
    foreach (var tab in model.GetProperty("tabs").EnumerateArray())
    {
        Console.WriteLine();
        Console.WriteLine($"TAB '{tab.GetProperty("label").GetString()}'  (name: {tab.GetProperty("name").GetString()})");
        Console.WriteLine(new string('-', 92));
        int i = 0;
        foreach (var sec in tab.GetProperty("sections").EnumerateArray())
        {
            var controls = sec.GetProperty("controls").EnumerateArray()
                .Select(c => c.GetString()).Where(s => !string.IsNullOrEmpty(s)).ToArray();
            Console.WriteLine($"  [{i++}] section '{sec.GetProperty("label").GetString()}' " +
                              $"(name: {sec.GetProperty("name").GetString()}) - " +
                              $"{controls.Length} control(s): {string.Join(", ", controls)}");
        }
    }
    Console.WriteLine();
    Console.WriteLine($"Set \"Tab\" in appsettings.json to a tab NAME above (currently '{cfg.Tab}').");
    Console.WriteLine("SectionSelector / FormSelector are not used for real Dynamics - capture reads Xrm.");
    return 0;
}

var liveModel = await page.EvaluateAsync<JsonElement>(XrmDumpScript);
if (!liveModel.GetProperty("ok").GetBoolean())
{
    Console.Error.WriteLine("Could not read the form via Xrm.Page.");
    return 2;
}

FormLayoutFingerprint current = BuildFingerprintFromXrm(liveModel, cfg.Tab);
if (current.Sections.Count == 0)
{
    Console.Error.WriteLine(
        $"No sections found on tab '{cfg.Tab}'. Run 'dotnet run -- discover' to see the exact tab names.");
    return 2;
}

if (!File.Exists(baselinePath))
{
    await FingerprintStore.SaveAsync(current, baselinePath);
    Console.WriteLine($"No baseline found. Saved current layout as the baseline: {baselinePath}");
    Console.WriteLine($"Captured {current.Sections.Count} section(s) on tab '{cfg.Tab}'. Review and commit this file.");
    return 0;
}

var baseline = await FingerprintStore.LoadAsync(baselinePath);
var diff = comparer.Compare(baseline, current);

Console.WriteLine();
Console.WriteLine(diagnoser.Describe(diff));
Console.WriteLine();

var ai = AzureAiAgentDiagnoser.FromEnvironment();
if (ai is not null && diff.HasRegressions)
{
    Console.WriteLine("AI agent analysis (Azure AI Agents):");
    try { Console.WriteLine(await ai.AnalyzeAsync(diff)); }
    catch (Exception ex) { Console.WriteLine($"(AI call failed: {ex.Message})"); }
    Console.WriteLine();
}

return diff.HasRegressions ? 1 : 0;

static FormLayoutFingerprint BuildFingerprintFromXrm(JsonElement model, string tabName)
{
    var fp = new FormLayoutFingerprint { Tab = tabName, ColumnCount = 1 };
    foreach (var tab in model.GetProperty("tabs").EnumerateArray())
    {
        var name = tab.GetProperty("name").GetString() ?? "";
        var label = tab.GetProperty("label").GetString() ?? "";
        if (!string.Equals(name, tabName, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(label, tabName, StringComparison.OrdinalIgnoreCase))
            continue;

        int order = 0;
        foreach (var sec in tab.GetProperty("sections").EnumerateArray())
        {
            fp.Sections.Add(new SectionLayout
            {
                DataId = sec.GetProperty("name").GetString() ?? "",
                Label = sec.GetProperty("label").GetString() ?? "",
                Column = 1,
                OrderInColumn = order++
            });
        }
    }
    return fp;
}

internal sealed class SampleConfig
{
    public string ModelDrivenAppUrl { get; set; } = "";
    public string? StorageStatePath { get; set; }
    public string BaselinePath { get; set; } = "baseline.json";
    public string Tab { get; set; } = "Summary";
    public string SectionSelector { get; set; } = "[data-id$='_section']";
    public string FormSelector { get; set; } = "[data-id='form-container']";
    public int ColumnCount { get; set; } = 2;
    public bool Headless { get; set; } = true;
    public int ViewportWidth { get; set; } = 1920;
    public int ViewportHeight { get; set; } = 1080;
    public int FormReadyTimeoutMs { get; set; } = 60000;
}