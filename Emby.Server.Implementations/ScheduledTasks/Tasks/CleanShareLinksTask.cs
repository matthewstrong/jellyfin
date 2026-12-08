using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.ShareLinks;
using MediaBrowser.Model.Globalization;
using MediaBrowser.Model.Tasks;

namespace Emby.Server.Implementations.ScheduledTasks.Tasks;

/// <summary>
/// Deletes share links that expired a while ago.
/// </summary>
public class CleanShareLinksTask : IScheduledTask, IConfigurableScheduledTask
{
    /// <summary>
    /// How long expired share links are kept, so that their owners can still see or extend them.
    /// </summary>
    private static readonly TimeSpan _retention = TimeSpan.FromDays(7);

    private readonly ILocalizationManager _localization;
    private readonly IShareLinkManager _shareLinkManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="CleanShareLinksTask"/> class.
    /// </summary>
    /// <param name="localization">The localization manager.</param>
    /// <param name="shareLinkManager">The share link manager.</param>
    public CleanShareLinksTask(ILocalizationManager localization, IShareLinkManager shareLinkManager)
    {
        _localization = localization;
        _shareLinkManager = shareLinkManager;
    }

    /// <inheritdoc />
    public string Name => _localization.GetLocalizedString("TaskCleanShareLinks");

    /// <inheritdoc />
    public string Key => "CleanShareLinks";

    /// <inheritdoc />
    public string Description => _localization.GetLocalizedString("TaskCleanShareLinksDescription");

    /// <inheritdoc />
    public string Category => _localization.GetLocalizedString("TasksMaintenanceCategory");

    /// <inheritdoc />
    public bool IsHidden => false;

    /// <inheritdoc />
    public bool IsEnabled => true;

    /// <inheritdoc />
    public bool IsLogged => true;

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        => _shareLinkManager.DeleteExpiredAsync(_retention);

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.IntervalTrigger,
            IntervalTicks = TimeSpan.FromHours(24).Ticks
        };
    }
}
