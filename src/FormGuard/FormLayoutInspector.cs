using System.Text.Json;
using FormGuard.Models;
using Microsoft.Playwright;

namespace FormGuard;

/// <summary>
/// Captures a <see cref="FormLayoutFingerprint"/> from any live page driven by
/// Playwright. It works identically against the bundled mock form and against a
/// real Dynamics 365 / model-driven app form, because both expose sections via
/// stable <c>data-id</c> anchors.
/// </summary>
public sealed class FormLayoutInspector
{
    // One round-trip into the browser: returns every matching section's geometry
    // plus the form container's geometry, so we can normalise positions.
    private const string Script = @"(args) => {
        const form = document.querySelector(args.formSelector) || document.body;
        const fr = form.getBoundingClientRect();
        const sections = Array.from(document.querySelectorAll(args.selector));
        return {
            formLeft: fr.left, formTop: fr.top,
            formWidth: fr.width, formHeight: fr.height,
            sections: sections.map(el => {
                const r = el.getBoundingClientRect();
                const heading = el.querySelector('[role=heading], h1, h2, h3, .section-title');
                return {
                    dataId: el.getAttribute('data-id'),
                    label: el.getAttribute('aria-label')
                        || (heading ? heading.textContent.trim() : el.getAttribute('data-id')),
                    x: r.left, y: r.top, width: r.width, height: r.height
                };
            })
        };
    }";

    /// <summary>
    /// Capture the layout of the sections currently visible on <paramref name="page"/>.
    /// </summary>
    /// <param name="page">A Playwright page already showing the form/tab.</param>
    /// <param name="tab">The tab name being captured (label only, for the report).</param>
    /// <param name="sectionSelector">CSS selector that matches form sections.</param>
    /// <param name="columnCount">How many columns the form tab is laid out in.</param>
    /// <param name="formSelector">CSS selector for the form container (used to normalise positions).</param>
    public async Task<FormLayoutFingerprint> CaptureAsync(
         IPage page,
         string tab,
         string sectionSelector = "[data-id$='_section']",
         int columnCount = 2,
         string formSelector = "[data-id='form-container']",
         IFrame? frame = null)
    {
        var raw = frame is not null
            ? await frame.EvaluateAsync<JsonElement>(Script, new { selector = sectionSelector, formSelector })
            : await page.EvaluateAsync<JsonElement>(Script, new { selector = sectionSelector, formSelector });

        double formLeft = raw.GetProperty("formLeft").GetDouble();
        double formTop = raw.GetProperty("formTop").GetDouble();
        double formWidth = raw.GetProperty("formWidth").GetDouble();
        double formHeight = raw.GetProperty("formHeight").GetDouble();
        if (formWidth <= 0) formWidth = 1;
        if (formHeight <= 0) formHeight = 1;
        if (columnCount < 1) columnCount = 1;

        var sections = new List<SectionLayout>();
        foreach (var s in raw.GetProperty("sections").EnumerateArray())
        {
            double x = s.GetProperty("x").GetDouble();
            double y = s.GetProperty("y").GetDouble();
            double w = s.GetProperty("width").GetDouble();

            double relCentreX = ((x + w / 2.0) - formLeft) / formWidth;
            double relX = (x - formLeft) / formWidth;
            double relY = (y - formTop) / formHeight;

            int column = (int)Math.Floor(Math.Clamp(relCentreX, 0, 0.9999) * columnCount) + 1;

            sections.Add(new SectionLayout
            {
                DataId = s.GetProperty("dataId").GetString() ?? "",
                Label = s.GetProperty("label").GetString() ?? "",
                Column = column,
                RelativeX = Math.Round(relX, 3),
                RelativeY = Math.Round(relY, 3),
            });
        }

        // Vertical order within each column.
        foreach (var grp in sections.GroupBy(s => s.Column))
        {
            int i = 0;
            foreach (var sec in grp.OrderBy(s => s.RelativeY))
                sec.OrderInColumn = i++;
        }

        var ordered = sections
            .OrderBy(s => s.Column)
            .ThenBy(s => s.OrderInColumn)
            .ToList();

        return new FormLayoutFingerprint
        {
            Tab = tab,
            ColumnCount = columnCount,
            Sections = ordered
        };
    }
}
