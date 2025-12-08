using System.Collections.Generic;
using System.Threading.Tasks;

namespace DayflowSharp.Services.AI
{
    public interface IAIProvider
    {
        Task<string> GenerateTextAsync(string prompt, string model, int timeoutSeconds, IEnumerable<string>? imagesBase64 = null);
    }
}
