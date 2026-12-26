using System.Text.RegularExpressions;

namespace TestGeminiAI;

internal sealed class AgentState
{
    private record GameEvent(string Kind, string Text);
    private readonly Queue<GameEvent> events = new();
    private readonly AgentProfile profile;
    private readonly AgentMemory memory;
    private readonly WorldMemory world;
    private readonly Conversation conversation;
    private GameAction? pending;
    private bool naming;
    private bool urgent;
    private bool chatRejected;
    private string? lastAction;
    private readonly Queue<string> recentChoices = new();
    private Goal Active => memory.Goals[0];

    public AgentState(AgentProfile profile)
    {
        this.profile = profile;
        memory = AgentMemory.Load(profile.MemoryKey, profile.CharacterName);
        if (memory.Goals.Count == 0) memory.Goals.Add(new(profile.InitialLead));
        world = new(memory.Routes);
        conversation = new(profile.CharacterName);
        LogPlan();
    }

    public int Version { get; private set; }
    public InputMode Mode { get; private set; }
    public Dictionary<string, string> Menu { get; } = new();
    public string? Rejected { get; private set; }
    public string? Feedback { get; set; }
    public bool ChatAllowed => Mode == InputMode.Menu && !chatRejected && Menu.Values.Any(
        text => Regex.IsMatch(text, @"^(Look |Move |Attack |Back\.|Enter |Buy |Sell |Stop Trading|Grab |Flee |Equip |Drop |Take )", RegexOptions.IgnoreCase));
    public bool CanAnswer(int id) => conversation.CanAnswer(id);
    public int? DirectQuestion => ChatAllowed && !urgent ? conversation.DirectQuestion : null;
    public bool NeedsEmote => ChatAllowed && !urgent && DirectQuestion == null &&
        conversation.WaitingFor != null && !conversation.Emoted;
    public DateTimeOffset? WaitUntil => ChatAllowed && !urgent && DirectQuestion == null ? conversation.Until : null;

    public bool NeedsFarewell => ChatAllowed && !urgent && DirectQuestion == null && conversation.FarewellFor != null;

    public object WaitingScene() => new
    {
        name = profile.CharacterName, world.Room, conversation.WaitingFor, conversation.FarewellFor,
        intention = Active.Intention,
        dialogue = conversation.History.TakeLast(4)
    };

    public void SkipEmote() => conversation.BeginQuietWait();
    public void SkipFarewell() => conversation.StopWaiting();

    public void ExpireWait()
    {
        conversation.ExpireWait();
        Log("AI SOCIAL", $"No answer from {conversation.FarewellFor}. Ending the wait.");
        Record("WaitEnded", $"No response from {conversation.FarewellFor}.");
    }

    public void Observe(string message)
    {
        message = message.Trim();
        if (message.Length == 0) return;
        switch (message)
        {
            case "$[validinput]":
                if (pending != null) Accept(pending);
                pending = null;
                return;
            case "$[invalid]":
                if (pending == null) return;
                Rejected = pending.Command;
                Record("Rejected", pending.Description);
                chatRejected |= Rejected.StartsWith("s ") || Rejected.StartsWith("e ");
                Mode = Menu.Count > 0 ? InputMode.Menu : InputMode.YesNo;
                pending = null;
                Version++;
                return;
            case "$[cancel]":
                Mode = InputMode.None;
                pending = null;
                Menu.Clear();
                conversation.StopWaiting();
                Version++;
                return;
            case "$[choice]":
                Menu.Clear();
                Mode = naming ? InputMode.Name : InputMode.YesNo;
                naming = false;
                Version++;
                return;
        }

        if (message.StartsWith("$[pm]") && message.EndsWith("$[pmend]"))
        {
            string menu = message[5..^8].Trim();
            Menu.Clear();
            foreach (Match m in Regex.Matches(menu, @"(?m)^[ \t]*(\d+)\)[ \t]*(.+)$"))
                Menu[m.Groups[1].Value] = m.Groups[2].Value.Trim();
            Mode = InputMode.Menu;
            Rejected = Feedback = null;
            chatRejected = false;
            world.ObserveExits(Menu.Values);
            Log("GAME", menu);
            Version++;
            return;
        }

        Log("GAME", message);
        if (conversation.Observe(message))
        {
            Version++;
            if (message.Contains(" says: "))
            {
                recentChoices.Clear();
                return;
            }
        }
        naming |= message.StartsWith("Ah, a ") && message.Contains("What would you like to name your character?");
        if (world.ObserveArrival(message, pending?.Description ?? lastAction))
        {
            recentChoices.Clear();
            conversation.LeaveRoom();
            Version++;
        }
        if (message.StartsWith("Combat breaks out") || message.StartsWith(profile.CharacterName + " has the initiative")
            || message.StartsWith("$[hp]") || message.StartsWith(profile.CharacterName + " takes "))
        {
            urgent = true;
            conversation.StopWaiting();
            Version++;
        }
        Record("Observed", message);
    }

    public string? RepeatedLook()
    {
        if (urgent) return null;
        var last = recentChoices.ToArray();
        if (last.Length != 4 || last[0] != last[2] || !last[0].StartsWith("Look at ") ||
            !last[1].StartsWith("Back") || last[1] != last[3]) return null;
        return Menu.Values.Any(v => v != last[0] && !v.StartsWith("Attack ")) ? last[0] : null;
    }

    public void Sent(GameAction action)
    {
        pending = action;
        Mode = InputMode.None;
        urgent = false;
        lastAction = action.Description;
        Record("Attempt", action.Description);
        Log("AI INPUT", action.Command == action.Description ? action.Command : $"{action.Command}  {action.Description}");
    }

    private void Accept(GameAction action)
    {
        if (world.Room == null) return; // Character creation cannot change an existing character's goals.
        if (Menu.ContainsKey(action.Command))
        {
            recentChoices.Enqueue(action.Description);
            if (recentChoices.Count > 4) recentChoices.Dequeue();
        }
        conversation.Accepted(action);
        var decision = action.Decision;
        UpdateGoal(decision);
        memory.Apply(decision);
        memory.Save(profile.MemoryKey, profile.CharacterName);
        Record("InputAccepted", action.Description + " (outcome requires observation)");
        LogPlan();
    }

    private void UpdateGoal(Decision decision)
    {
        var goals = memory.Goals;
        bool observed = !string.IsNullOrWhiteSpace(decision.Evidence) &&
            events.Any(e => e.Kind == "Observed" && e.Text.Contains(decision.Evidence, StringComparison.OrdinalIgnoreCase));
        switch (decision.Change)
        {
            case GoalChange.Keep:
                if ((Active.Intention == null || observed) && !string.IsNullOrWhiteSpace(decision.Intention)
                    && !decision.Command!.StartsWith("e ", StringComparison.OrdinalIgnoreCase))
                    goals[0] = Active with { Intention = decision.Intention.Trim() };
                return;
            case GoalChange.Complete:
            case GoalChange.Block:
                if (!observed) return;
                Record(decision.Change.ToString(), Active.Description);
                goals.RemoveAt(0);
                if (goals.Count == 0) goals.Add(new(profile.InitialLead));
                return;
            default:
                var candidate = new Goal(decision.Goal!.Trim(), decision.Change == GoalChange.Commit,
                    decision.Destination?.Trim(), decision.Intention?.Trim());
                int existing = goals.FindIndex(g => g.Description.Equals(candidate.Description, StringComparison.OrdinalIgnoreCase));
                if (existing >= 0)
                {
                    if (goals[existing].Commitment || decision.Change == GoalChange.Defer) return;
                    goals.RemoveAt(existing);
                }
                // A new opportunity cannot displace an accepted promise.
                if (candidate.Commitment)
                    goals.Insert(goals.TakeWhile(g => g.Commitment).Count(), candidate);
                else if (decision.Change == GoalChange.Defer || (goals.Count > 0 && Active.Commitment))
                    goals.Add(candidate);
                else
                    goals.Insert(0, candidate);
                if (goals.Count > 8)
                {
                    int optional = goals.FindLastIndex(g => !g.Commitment);
                    if (optional > 0) goals.RemoveAt(optional);
                }
                return;
        }
    }

    private void Record(string kind, string text)
    {
        events.Enqueue(new(kind, text));
        if (events.Count > 24) events.Dequeue();
    }

    public object Snapshot()
    {
        string? blockedLook = RepeatedLook();
        var recentActions = events.Where(e => e.Kind == "Attempt").TakeLast(6).Select(e => e.Text).ToArray();
        bool repeating = recentActions.Length >= 4 &&
            recentActions[^1] == recentActions[^3] && recentActions[^2] == recentActions[^4];
        var context = string.Join("\n", events.Select(e => e.Text).Concat(Menu.Values)
            .Concat(conversation.History.Select(l => l.Speaker)).Append(Active.Description));
        return new
        {
            name = profile.CharacterName, activeGoal = Active, deferred = memory.Goals.Skip(1),
            startingLead = Active.Description == profile.InitialLead,
            knownExits = memory.Routes.Values.SelectMany(names => names).Distinct().TakeLast(40),
            world.Room, knownRoute = world.Route(Active.Destination), memory = memory.GetRelevantNotes(context),
            repeating, avoidRepeatedLook = blockedLook, recentEvents = events, conversation = conversation.Snapshot(), urgent, DirectQuestion,
            NeedsEmote, ChatAllowed, prompt = Mode.ToString(),
            menu = Menu.Where(item => item.Value != blockedLook).ToDictionary(), Rejected, Feedback
        };
    }

    private void LogPlan() => Log("AI PLAN",
        $"PURPOSE: {profile.Purpose}\nLEAD: {Active.Description}\nLEAD TYPE: {(Active.Commitment ? "COMMITMENT" : "OPPORTUNITY")}" +
        $"\nINTENTION: {Active.Intention ?? "Undecided"}\nDESTINATION: {Active.Destination ?? "None"}" +
        $"\nDEFERRED: {memory.Goals.Count - 1}\nSOCIAL: {(conversation.WaitingFor == null ? "None" : "Waiting for " + conversation.WaitingFor)}");

    public static void Log(string source, string text) =>
        Console.WriteLine($"\n========== {source} ==========\n{text}");
}
