namespace DayflowSharp.Services.AI
{
    public static class ProviderFactory
    {
        public static IAIProvider Create(string provider)
        {
            switch ((provider ?? "").ToLowerInvariant())
            {
                case "ollama":
                    return new OllamaProvider();
                case "gemini":
                    return new GeminiProvider();
                case "openai":
                    return new GeminiProvider(); // TODO: replace with OpenAI impl
                default:
                    return new OllamaProvider();
            }
        }
    }
}
