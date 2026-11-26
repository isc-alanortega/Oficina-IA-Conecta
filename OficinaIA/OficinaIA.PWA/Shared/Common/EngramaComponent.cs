using EngramaCoreStandar.Dapper.Results;
using EngramaCoreStandar.Extensions;

using Microsoft.AspNetCore.Components;

using MudBlazor;

using OficinaIA.PWA.Helpers;
using OficinaIA.PWA.Shared.Workspace;

namespace OficinaIA.PWA.Shared.Common
{
    public class EngramaComponent : EngramaWorkspaceComponent
    {
        [Inject] protected LoadingState Loading { get; set; }
        [Inject] protected ISnackbar Snackbar { get; set; }


        public void ShowSnake(SeverityMessage severityMessage)
        {
            if (severityMessage.vchMessage.NotEmpty())
            {
                Snackbar.Clear();
                Snackbar.Configuration.PositionClass = Defaults.Classes.Position.TopCenter;
                Snackbar.Add(severityMessage.vchMessage, MudBlazorConverter.ConvertSeverity(severityMessage.Severity));
            }
        }
    }
}
