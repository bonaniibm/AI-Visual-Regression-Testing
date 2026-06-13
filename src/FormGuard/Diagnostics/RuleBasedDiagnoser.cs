using System.Text;
using FormGuard.Models;

namespace FormGuard.Diagnostics;

/// <summary>
/// A dependency-free diagnoser that describes a layout diff in plain English.
/// </summary>
public sealed class RuleBasedDiagnoser : ILayoutDiagnoser
{
    public string Describe(LayoutDiff diff)
    {
        if (!diff.HasRegressions)
            return $"No layout changes on the '{diff.Tab}' tab. The form matches the approved baseline.";

        var sb = new StringBuilder();
        sb.AppendLine($"Layout regression detected on the '{diff.Tab}' tab:");

        foreach (var m in diff.Moved)
        {
            var name = Pick(m.Label, m.DataId);
            if (m.ColumnChanged)
                sb.AppendLine(
                    $"  - '{name}' moved from column {m.FromColumn} to column {m.ToColumn} " +
                    $"(vertical position {m.FromOrderInColumn + 1} -> {m.ToOrderInColumn + 1}).");
            else
                sb.AppendLine(
                    $"  - '{name}' changed vertical position within column {m.ToColumn} " +
                    $"({m.FromOrderInColumn + 1} -> {m.ToOrderInColumn + 1}).");
        }

        foreach (var a in diff.Added)
            sb.AppendLine($"  - New section appeared: '{Pick(a.Label, a.DataId)}' (column {a.Column}).");

        foreach (var r in diff.Removed)
            sb.AppendLine($"  - Section disappeared: '{Pick(r.Label, r.DataId)}' (was column {r.Column}).");

        return sb.ToString().TrimEnd();
    }

    private static string Pick(string label, string dataId) =>
        string.IsNullOrWhiteSpace(label) ? dataId : label;
}
