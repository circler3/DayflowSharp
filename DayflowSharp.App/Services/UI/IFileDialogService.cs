using System.Threading.Tasks;

namespace DayflowSharp.Services.UI
{
    public interface IFileDialogService
    {
        Task<string?> PickSaveDatabasePathAsync(string suggestedFileName);
        Task<string?> PickOpenDatabasePathAsync();
    }
}
