namespace TestGeminiAI;

internal enum InputMode { None, Name, YesNo, Menu }
internal record GameAction(Decision Decision, string Command, string Description);

internal static class ActionExecutor
{
    public static GameAction? Validate(AgentState state, Decision? draft, out string reason)
    {
        reason = "Missing command or no readable decision.";
        if (draft == null || string.IsNullOrWhiteSpace(draft.Command)) return null;
        string command = draft.Command.Trim();
        reason = "Send a single command without game markup.";
        if (command.Any(char.IsControl) || command.Contains("$[")) return null;
        reason = "Only y or n is valid here.";
        if (state.Mode == InputMode.YesNo)
            return command is "y" or "n" ? new(new Decision(), command, command) : null;
        reason = "No active menu or the server already rejected this command.";
        if (state.Mode != InputMode.Menu || command == state.Rejected) return null;

        bool speech = command.StartsWith("s ", StringComparison.OrdinalIgnoreCase);
        bool emote = command.StartsWith("e ", StringComparison.OrdinalIgnoreCase);
        string description;
        if (speech || emote)
        {
            reason = "Speech or emotes unavailable here, or empty message.";
            if (!state.ChatAllowed) return null;
            var payload = command[2..].Trim().Trim('"').Trim();
            if (payload.Length == 0) return null;
            command = (speech ? "s " : "e ") + payload;
            description = command;
        }
        else if (state.Menu.TryGetValue(command, out var label)) description = label;
        else
        {
            reason = "Choose a listed menu number or a permitted speech/emote command.";
            return null;
        }

        if (description == state.RepeatedLook())
        {
            reason = $"You already inspected {description} twice with no progress. Choose a different action.";
            return null;
        }
        reason = state.NeedsEmote ? "Waiting gesture was missing." : "This command was rejected.";
        if (command == state.Rejected || (state.NeedsEmote && !emote)) return null;
        if (state.NeedsFarewell && (!speech || command.Contains('?')))
        {
            reason = "Expected a spoken farewell without another question.";
            return null;
        }
        reason = "replyTo requires speech and a current unanswered message ID.";
        if (draft.ReplyTo is int id && (!speech || !state.CanAnswer(id))) return null;
        if (state.DirectQuestion is int due)
        {
            reason = $"Answer message {due} using s and replyTo {due}.";
            if (!speech || (draft.ReplyTo != null && draft.ReplyTo != due)) return null;
            draft = draft with { ReplyTo = due };
        }
        reason = "A commitment requires a spoken promise.";
        if (draft.Change == GoalChange.Commit && !speech) return null;
        reason = "Provide a concrete goal for the selected change.";
        if (draft.Change is GoalChange.Pursue or GoalChange.Commit or GoalChange.Defer &&
            string.IsNullOrWhiteSpace(draft.Goal)) return null;

        return new(draft, command, description);
    }
}
