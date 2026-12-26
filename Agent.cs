namespace TestGeminiAI;

internal sealed class Agent(AgentProfile profile, AI ai)
{
    private readonly AgentState state = new(profile);
    private readonly AgentBrain brain = new(ai, profile);

    public async Task RunAsync(SocketClient client, CancellationToken token)
    {
        var incoming = client.Messages;
        int failures = 0;
        void Drain()
        {
            while (incoming.TryRead(out string? message))
                state.Observe(message);
        }

        while (!token.IsCancellationRequested)
        {
            Drain();
            if (incoming.Completion.IsCompleted) break;
            if (state.Mode == InputMode.None)
            {
                if (!await incoming.WaitToReadAsync(token)) break;
                continue;
            }

            if (state.WaitUntil is DateTimeOffset deadline)
            {
                var remaining = deadline - DateTimeOffset.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    state.ExpireWait();
                    continue;
                }
                using var wake = CancellationTokenSource.CreateLinkedTokenSource(token);
                wake.CancelAfter(remaining);
                try { await incoming.WaitToReadAsync(wake.Token); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { state.ExpireWait(); }
                continue;
            }

            // Give the server time to finish the menu and related broadcasts.
            await Task.Delay(Math.Clamp(1500 * failures, 4500, 15000), token);
            Drain();
            if (incoming.Completion.IsCompleted) break;
            if (state.Mode == InputMode.None || state.WaitUntil != null) continue;
            GameAction? action;
            string reason = "";
            if (state.Mode == InputMode.Name)
            {
                action = new(new Decision(), profile.CharacterName, profile.CharacterName);
            }
            else
            {
                int version = state.Version;
                var draft = await brain.DecideAsync(state, token);
                // The socket keeps reading during inference. Never send an obsolete choice.
                Drain();
                if (incoming.Completion.IsCompleted) break;
                if (state.Version != version)
                {
                    failures = 0;
                    continue;
                }
                action = ActionExecutor.Validate(state, draft, out reason);
            }

            if (action == null)
            {
                if (state.NeedsEmote)
                {
                    state.SkipEmote();
                    AgentState.Log("AI", $"{reason} Waiting quietly.");
                    continue;
                }
                if (state.NeedsFarewell)
                {
                    state.SkipFarewell();
                    AgentState.Log("AI", $"{reason} Skipping farewell.");
                    continue;
                }
                failures = Math.Min(10, failures + 1);
                state.Feedback = reason;
                AgentState.Log("AI", $"{reason} Holding input and retrying.");
                continue;
            }
            failures = 0;
            state.Feedback = null;
            if (!string.IsNullOrWhiteSpace(action.Decision.Intention))
                AgentState.Log("AI INTENTION", action.Decision.Intention);
            await client.SendAsync(action.Command, token);
            state.Sent(action);
        }
    }
}
