using System.Text;
using System.Text.Json;
using Azure;
using Azure.AI.Agents.Persistent;
using Azure.Identity;
using FormGuard.Models;

namespace FormGuard.Ai;

/// <summary>
/// An AI "explainer" layer built on Azure AI Agents (the same
/// Azure.AI.Agents.Persistent SDK used elsewhere in this codebase).
///
/// The deterministic FormGuard layers decide *whether* the layout regressed.
/// This agent turns that structured result into a stakeholder-friendly analysis:
/// what visibly moved, why it matters to case workers, and how severe it is.
///
/// It is intentionally opt-in. Provide an Azure AI Foundry project endpoint and a
/// model deployment, sign in (e.g. `az login` for DefaultAzureCredential), and the
/// demo will call it. With no configuration the demo falls back to the offline
/// rule-based diagnoser, so the repository still runs anywhere.
/// </summary>
public sealed class AzureAiAgentDiagnoser
{
    private readonly PersistentAgentsClient _client;
    private readonly string _modelDeploymentName;

    private const string Instructions =
        "You are a Dynamics 365 user-experience regression analyst. You will be given a " +
        "structured JSON diff describing how a model-driven case form's section layout " +
        "changed compared with its approved baseline. In 3 to 5 sentences, written for a " +
        "non-technical stakeholder: state plainly what visibly moved (use the human section " +
        "labels, not the data-ids), explain why it could disrupt case workers who rely on the " +
        "established layout, and finish with a severity rating of Low, Medium, or High. " +
        "Do not invent sections or fields that are not present in the diff.";

    public AzureAiAgentDiagnoser(string projectEndpoint, string modelDeploymentName)
    {
        _client = new PersistentAgentsClient(projectEndpoint, new DefaultAzureCredential());
        _modelDeploymentName = modelDeploymentName;
    }

    /// <summary>
    /// Builds a diagnoser from environment variables, or returns null if the AI
    /// integration is not configured (so callers can fall back gracefully):
    ///   FORMGUARD_AI_PROJECT_ENDPOINT   e.g. https://your-project.services.ai.azure.com/api/projects/yourProject
    ///   FORMGUARD_AI_MODEL_DEPLOYMENT   e.g. gpt-4o
    /// </summary>
    public static AzureAiAgentDiagnoser? FromEnvironment()
    {
        var endpoint = Environment.GetEnvironmentVariable("FORMGUARD_AI_PROJECT_ENDPOINT");
        var deployment = Environment.GetEnvironmentVariable("FORMGUARD_AI_MODEL_DEPLOYMENT");
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(deployment))
            return null;
        return new AzureAiAgentDiagnoser(endpoint, deployment);
    }

    /// <summary>
    /// Runs a short-lived agent that analyses the diff and returns its prose verdict.
    /// </summary>
    public async Task<string> AnalyzeAsync(LayoutDiff diff, CancellationToken ct = default)
    {
        string diffJson = JsonSerializer.Serialize(new
        {
            tab = diff.Tab,
            moved = diff.Moved.Select(m => new
            {
                m.Label, m.DataId,
                fromColumn = m.FromColumn, toColumn = m.ToColumn,
                fromOrder = m.FromOrderInColumn, toOrder = m.ToOrderInColumn
            }),
            added = diff.Added.Select(a => new { a.Label, a.DataId, a.Column }),
            removed = diff.Removed.Select(r => new { r.Label, r.DataId, r.Column })
        }, new JsonSerializerOptions { WriteIndented = true });

        // Create a short-lived agent for this analysis.
        Response<PersistentAgent> agentResponse = await _client.Administration.CreateAgentAsync(
            model: _modelDeploymentName,
            name: "FormGuard Layout Analyst",
            description: "Explains Dynamics form layout regressions for stakeholders.",
            instructions: Instructions);
        PersistentAgent agent = agentResponse.Value;

        try
        {
            PersistentAgentThread thread = await _client.Threads.CreateThreadAsync();

            await _client.Messages.CreateMessageAsync(
                thread.Id,
                MessageRole.User,
                "Analyse this layout diff and produce the stakeholder summary:\n\n" + diffJson);

            ThreadRun run = await _client.Runs.CreateRunAsync(thread.Id, agent.Id);
            do
            {
                await Task.Delay(TimeSpan.FromMilliseconds(600), ct);
                run = await _client.Runs.GetRunAsync(thread.Id, run.Id);
            }
            while (run.Status == RunStatus.Queued
                || run.Status == RunStatus.InProgress
                || run.Status == RunStatus.RequiresAction);

            if (run.Status != RunStatus.Completed)
                return $"(AI agent run did not complete: {run.Status}.)";

            var sb = new StringBuilder();
            await foreach (PersistentThreadMessage message in
                _client.Messages.GetMessagesAsync(thread.Id, order: ListSortOrder.Ascending))
            {
                if (message.Role == MessageRole.User) continue;
                foreach (MessageContent content in message.ContentItems)
                    if (content is MessageTextContent text)
                        sb.AppendLine(text.Text);
            }

            await _client.Threads.DeleteThreadAsync(thread.Id);
            return sb.ToString().Trim();
        }
        finally
        {
            await _client.Administration.DeleteAgentAsync(agent.Id);
        }
    }
}
