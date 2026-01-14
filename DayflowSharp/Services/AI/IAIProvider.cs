using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;

namespace DayflowSharp.Services.AI
{
    public interface IAIProvider
    {
        Task<string> GenerateTextAsync(
            string prompt,
            string model,
            int timeoutSeconds,
            IEnumerable<string>? imagesBase64 = null,
            CancellationToken cancellationToken = default);
    }
}
