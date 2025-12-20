using System.Threading.Tasks;

namespace DayflowSharp.Services.UI
{
    public interface IUserDialogService
    {
        Task ShowInfoAsync(string message, string? title = null);
        Task ShowErrorAsync(string message, string? title = null);
        Task<bool> ConfirmAsync(string message, string? title = null);
    }
}
