namespace MediaBrowser.Controller.ShareLinks;

/// <summary>
/// Settings for an updated share link. Every setting replaces the stored one,
/// except the password which is only changed when <see cref="ShareLinkCreateOptions.Password"/> is set
/// or <see cref="RemovePassword"/> is <c>true</c>.
/// </summary>
public class ShareLinkUpdateOptions : ShareLinkCreateOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether to remove the password.
    /// </summary>
    public bool RemovePassword { get; set; }
}
