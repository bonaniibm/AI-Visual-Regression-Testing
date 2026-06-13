using FormGuard.Models;

namespace FormGuard;

/// <summary>
/// Compares a live form fingerprint against the approved baseline and reports
/// what moved, appeared or disappeared. Comparison is on the stable invariants
/// (column + vertical order + presence) — never on raw pixels.
/// </summary>
public sealed class LayoutComparer
{
    public LayoutDiff Compare(FormLayoutFingerprint baseline, FormLayoutFingerprint current)
    {
        var diff = new LayoutDiff { Tab = current.Tab };

        var baseMap = baseline.Sections
            .ToDictionary(s => s.DataId, StringComparer.OrdinalIgnoreCase);
        var curMap = current.Sections
            .ToDictionary(s => s.DataId, StringComparer.OrdinalIgnoreCase);

        foreach (var cur in current.Sections)
        {
            if (!baseMap.TryGetValue(cur.DataId, out var b))
            {
                diff.Added.Add(cur);
                continue;
            }

            if (b.Column != cur.Column || b.OrderInColumn != cur.OrderInColumn)
            {
                diff.Moved.Add(new MovedSection
                {
                    DataId = cur.DataId,
                    Label = cur.Label,
                    FromColumn = b.Column,
                    ToColumn = cur.Column,
                    FromOrderInColumn = b.OrderInColumn,
                    ToOrderInColumn = cur.OrderInColumn,
                });
            }
        }

        foreach (var b in baseline.Sections)
            if (!curMap.ContainsKey(b.DataId))
                diff.Removed.Add(b);

        return diff;
    }
}
