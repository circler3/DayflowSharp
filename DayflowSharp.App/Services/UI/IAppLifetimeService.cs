using System.Threading.Tasks;

namespace DayflowSharp.Services.UI
{
    public interface IAppLifetimeService
    {
        Task RestartAsync();
        void Shutdown();
    }
}
