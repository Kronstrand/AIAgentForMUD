namespace TestGeminiAI
{
    public sealed class AgentProfile
    {
        public string CharacterName { get; }
        public string Purpose { get; }
        public string MemoryKey { get; }
        public string InitialLead { get; }
        public string ReflectionGuidance { get; }
        public string ActionGuidance { get; }

        private AgentProfile(
            string characterName,
            string memoryKey,
            string purpose,
            string initialLead,
            string reflectionGuidance,
            string actionGuidance)
        {
            CharacterName = characterName;
            MemoryKey = memoryKey;
            Purpose = purpose;
            InitialLead = initialLead;
            ReflectionGuidance = reflectionGuidance;
            ActionGuidance = actionGuidance;
        }

        public static AgentProfile GoldSeeker { get; } = new AgentProfile(
            "Kaelen",
            "gold-seeker",
            "Build wealth and become financially secure.",
            "Find a legitimate, practical source of income or valuable resources.",
            "Prefer legitimate, sustainable ways to gain money, useful goods, or valuable opportunities. Do not assume the character wants to steal, defraud, or take reckless risks.",
            "Prefer actions that create legitimate income, useful trade, or valuable resources. Avoid theft, fraud, and reckless risks.");

        public static AgentProfile WitchWithHandsomeHusband { get; } = new AgentProfile(
            "Lyra",
            "witch-with-handsome-husband",
            "Become a witch and find a handsome husband.",
            "Seek established signs of witchcraft or magic, while getting to know potential partners naturally.",
            "Pursue a credible path to learning witchcraft or magic and a mutual romantic relationship. Judge attractiveness only from descriptions established by the game. Do not assume someone is interested; respect rejection and move on.",
            "Look for teachers, books, places, and events connected to witchcraft or magic. Build genuine rapport with potential male partners through conversation, and respect their choices and boundaries.");
    }
}
