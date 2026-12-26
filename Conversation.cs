using System.Text.RegularExpressions;

namespace TestGeminiAI;

internal sealed class Conversation(string name)
{
    internal record Line(int Id, string Speaker, string Text, bool Mine);
    private readonly Queue<Line> lines = new();
    private readonly Dictionary<string, int> unanswered = new(StringComparer.OrdinalIgnoreCase);
    private int sequence;
    public string? WaitingFor { get; private set; }
    public string? FarewellFor { get; private set; }
    public bool Emoted { get; private set; }
    public DateTimeOffset? Until { get; private set; }
    public IEnumerable<Line> History => lines;
    public int? DirectQuestion => lines.LastOrDefault(line => CanAnswer(line.Id) &&
        Regex.IsMatch(line.Text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", RegexOptions.IgnoreCase)
        && line.Text.Contains('?'))?.Id;

    public bool CanAnswer(int id) => unanswered.ContainsValue(id);
    public void StopWaiting()
    {
        WaitingFor = null;
        FarewellFor = null;
        Emoted = false;
        Until = null;
    }

    public void LeaveRoom()
    {
        StopWaiting();
        unanswered.Clear();
    }

    public bool Observe(string message)
    {
        var left = Regex.Match(message, @"^(.+?) left, heading in the direction of ");
        if (left.Success)
        {
            string who = left.Groups[1].Value;
            if (who.Equals(WaitingFor ?? FarewellFor, StringComparison.OrdinalIgnoreCase)) StopWaiting();
            unanswered.Remove(who);
            return true;
        }

        var speech = Regex.Match(message, "^(.+?) says: \"(.*)\"$");
        if (!speech.Success) return false;
        string speaker = speech.Groups[1].Value;
        bool mine = speaker.Equals(name, StringComparison.OrdinalIgnoreCase);
        lines.Enqueue(new(++sequence, speaker, speech.Groups[2].Value, mine));
        if (lines.Count > 12)
        {
            var old = lines.Dequeue();
            if (CanAnswer(old.Id)) unanswered.Remove(old.Speaker);
        }
        if (!mine)
        {
            unanswered[speaker] = sequence;
            if (speaker.Equals(WaitingFor ?? FarewellFor, StringComparison.OrdinalIgnoreCase)) StopWaiting();
        }
        return true;
    }

    public void BeginQuietWait()
    {
        Emoted = true;
        Until = DateTimeOffset.UtcNow.AddSeconds(25);
    }

    public void ExpireWait()
    {
        var target = WaitingFor;
        StopWaiting();
        FarewellFor = target;
    }

    public void Accepted(GameAction action)
    {
        FarewellFor = null;
        if (action.Command.StartsWith("e ") && WaitingFor != null)
            BeginQuietWait();
        if (!action.Command.StartsWith("s ")) return;
        var reply = lines.FirstOrDefault(l => l.Id == action.Decision.ReplyTo);
        if (reply != null && CanAnswer(reply.Id)) unanswered.Remove(reply.Speaker);
        StopWaiting();
        var target = action.Decision.WaitFor?.Trim();
        if (string.IsNullOrEmpty(target) && action.Command.Contains('?')) target = reply?.Speaker;
        if (!string.IsNullOrEmpty(target) && !target.Equals(name, StringComparison.OrdinalIgnoreCase)
            && !unanswered.ContainsKey(target))
            WaitingFor = target;
    }

    public object Snapshot() => new { lines, latestIncomingIds = unanswered, WaitingFor, Emoted };
}
