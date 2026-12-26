using System.Text.RegularExpressions;

namespace TestGeminiAI;

// Room descriptions and individual props both have images. Only use an image at
// spawn or after an Enter action as evidence of arrival.
internal sealed class WorldMemory(Dictionary<string, List<string>> routes)
{
    public string? Room { get; private set; }
    private static string Key(string name) =>
        string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    public bool ObserveArrival(string text, string? action)
    {
        var image = Regex.Match(text, @"^\s*\$\[img\]([^\[]+)\$\[imgend\]");
        if (!image.Success) return false;
        string room = Key(image.Groups[1].Value);
        if (room.Length == 0) return false;
        if (Room != null)
        {
            var enter = Regex.Match(action ?? "", @"^(?:Flee combat and enter |Enter )([^.]+)", RegexOptions.IgnoreCase);
            if (!enter.Success) return false;
            string destination = Key(enter.Groups[1].Value);
            if (room != destination && !(destination.StartsWith("the") && room == destination[3..])) return false;
            Learn(enter.Groups[1].Value);
            room = destination;
        }
        Room = room;
        return true;
    }

    public void ObserveExits(IEnumerable<string> actions)
    {
        foreach (var action in actions)
        {
            var match = Regex.Match(action, @"^(?:Move to (.+) Entrance|Look at Entrance to (.+)|Enter (.+))\.$");
            if (match.Success) Learn(match.Groups[1].Value + match.Groups[2].Value + match.Groups[3].Value);
        }
    }

    private void Learn(string destination)
    {
        if (Room == null) return;
        if (!routes.TryGetValue(Room, out var exits)) routes[Room] = exits = new();
        if (!exits.Contains(destination, StringComparer.OrdinalIgnoreCase)) exits.Add(destination);
    }

    public IReadOnlyList<string> Route(string? destination)
    {
        if (Room == null || string.IsNullOrWhiteSpace(destination)) return [];
        var seen = new HashSet<string> { Room };
        var queue = new Queue<(string Room, List<string> Path)>();
        queue.Enqueue((Room, []));
        while (queue.TryDequeue(out var step))
        {
            if (step.Room == Key(destination)) return step.Path;
            if (!routes.TryGetValue(step.Room, out var exits)) continue;
            foreach (string exit in exits)
                if (seen.Add(Key(exit))) queue.Enqueue((Key(exit), [..step.Path, exit]));
        }
        return [];
    }
}
