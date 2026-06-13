using FormGuard.Models;

namespace FormGuard.Diagnostics;

/// <summary>
/// Turns a structured <see cref="LayoutDiff"/> into a human-readable explanation
/// for an alert / PR comment.
///
/// The bundled <see cref="RuleBasedDiagnoser"/> needs no external services, so the
/// PoC runs offline. In a real deployment you can implement this interface with
/// the Azure AI Agents <c>browser_automation</c> tool or an Azure OpenAI vision
/// model to get a richer, "what a human would say" description of the change.
/// </summary>
public interface ILayoutDiagnoser
{
    string Describe(LayoutDiff diff);
}
