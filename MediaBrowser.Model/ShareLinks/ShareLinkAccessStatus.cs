namespace MediaBrowser.Model.ShareLinks;

/// <summary>
/// The outcome of an attempt to use a share link.
/// </summary>
public enum ShareLinkAccessStatus
{
    /// <summary>
    /// Access was granted.
    /// </summary>
    Success = 0,

    /// <summary>
    /// The link does not exist or the token is invalid.
    /// </summary>
    NotFound = 1,

    /// <summary>
    /// The link has expired.
    /// </summary>
    Expired = 2,

    /// <summary>
    /// The link has used all of its plays.
    /// </summary>
    PlayLimitReached = 3,

    /// <summary>
    /// The link is protected by a password and none was given.
    /// </summary>
    PasswordRequired = 4,

    /// <summary>
    /// The given password is wrong.
    /// </summary>
    InvalidPassword = 5,

    /// <summary>
    /// Too many wrong passwords were given recently.
    /// </summary>
    TooManyAttempts = 6,

    /// <summary>
    /// The link already has its maximum number of concurrent viewers.
    /// </summary>
    ViewerLimitReached = 7,

    /// <summary>
    /// The link can no longer be used, for example because sharing was disabled or the
    /// creator lost access to the item.
    /// </summary>
    Unavailable = 8,

    /// <summary>
    /// The requested item or action is not part of the share.
    /// </summary>
    Forbidden = 9
}
