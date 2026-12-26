using System.Text;
using System.Text.Json;

namespace TestGeminiAI
{
    internal sealed class AgentMemory
    {
        private const int MaxSelfMemoryLength = 1200;
        private const int MaxCharacterMemoryLength = 500;
        private const int MaxCharacterCount = 30;

        public List<Goal> Goals { get; set; } = new();
        public Dictionary<string, List<string>> Routes { get; set; } = new();
        public string SelfMemory { get; set; } = "";
        public Dictionary<string, string> CharacterMemories { get; set; } = new();

        public static AgentMemory Load(string profileKey, string characterName)
        {
            string path = GetPath(profileKey, characterName);
            if (!File.Exists(path))
                return new AgentMemory();

            try
            {
                AgentMemory memory = JsonSerializer.Deserialize<AgentMemory>(File.ReadAllText(path)) ?? new AgentMemory();
                memory.SelfMemory ??= "";
                memory.CharacterMemories ??= new Dictionary<string, string>();
                memory.Goals ??= new();
                memory.Routes ??= new();
                return memory;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                Console.WriteLine($"Could not load agent memory: {ex.Message}");
                return new AgentMemory();
            }
        }

        public void Apply(Decision decision)
        {
            if (!string.IsNullOrWhiteSpace(decision.SelfMemory))
                SelfMemory = Limit(decision.SelfMemory.Trim(), MaxSelfMemoryLength);

            foreach (KeyValuePair<string, string> update in decision.CharacterMemoryUpdates ?? new())
            {
                string characterName = update.Key?.Trim() ?? "";
                string note = update.Value?.Trim() ?? "";
                if (characterName == "" || note == "")
                    continue;

                string storedName = CharacterMemories.Keys.FirstOrDefault(
                    name => name.Equals(characterName, StringComparison.OrdinalIgnoreCase)) ?? characterName;
                CharacterMemories[storedName] = Limit(note, MaxCharacterMemoryLength);
            }

            while (CharacterMemories.Count > MaxCharacterCount)
                CharacterMemories.Remove(CharacterMemories.Keys.First());
        }

        public string GetRelevantNotes(string recentContext)
        {
            var result = new StringBuilder();
            result.AppendLine("PAST EXPERIENCE (current game observations take precedence):");
            result.AppendLine(string.IsNullOrWhiteSpace(SelfMemory) ? "None stored." : SelfMemory);
            result.AppendLine("RELEVANT CHARACTER MEMORY (keep statements attributed to the speaker):");

            var relevantCharacters = CharacterMemories
                .Where(entry => recentContext.Contains(entry.Key, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(entry => recentContext.LastIndexOf(entry.Key, StringComparison.OrdinalIgnoreCase))
                .Take(6)
                .ToList();

            if (relevantCharacters.Count == 0)
            {
                result.Append("None for the current scene.");
            }
            else
            {
                foreach (KeyValuePair<string, string> entry in relevantCharacters)
                    result.AppendLine($"{entry.Key}: {entry.Value}");
            }

            return result.ToString();
        }

        public void Save(string profileKey, string characterName)
        {
            string path = GetPath(profileKey, characterName);
            string tempPath = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(tempPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tempPath, path, true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Console.WriteLine($"Could not save agent memory: {ex.Message}");
            }
        }

        private static string GetPath(string profileKey, string characterName)
        {
            string folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AIAgentForMUD",
                "Memory");
            return Path.Combine(folder, $"{ToFileKey(profileKey)}-{ToFileKey(characterName)}.json");
        }

        private static string ToFileKey(string value)
        {
            char[] chars = value.ToLowerInvariant()
                .Select(character => char.IsLetterOrDigit(character) ? character : '-')
                .ToArray();
            string key = new string(chars).Trim('-');
            return key == "" ? "agent" : key;
        }

        private static string Limit(string value, int maxLength)
        {
            return value.Length <= maxLength ? value : value[..maxLength];
        }
    }
}
