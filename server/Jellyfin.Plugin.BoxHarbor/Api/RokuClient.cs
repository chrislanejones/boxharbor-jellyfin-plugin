using System;
using System.Linq;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.BoxHarbor.Api;

/// <summary>
/// Tells whether a request comes from the Jellyfin Roku app. The app names
/// itself in its auth header: MediaBrowser Client="Jellyfin Roku", ...
/// Jellyfin puts that name on the signed-in user as a claim; the header is
/// read as well in case the claim's name changes between server versions.
/// </summary>
public static partial class RokuClient
{
    /// <summary>The claim Jellyfin stores the client name in.</summary>
    public const string ClientClaim = "Jellyfin-Client";

    /// <summary>The request's client name, or null.</summary>
    /// <param name="user">The signed-in user's claims.</param>
    /// <param name="request">The request.</param>
    /// <returns>e.g. "Jellyfin Roku".</returns>
    public static string? ClientName(ClaimsPrincipal user, HttpRequest request)
    {
        var claim = user.FindFirst(ClientClaim)?.Value;
        if (!string.IsNullOrEmpty(claim))
        {
            return claim;
        }

        foreach (var header in new[] { "Authorization", "X-Emby-Authorization" })
        {
            var value = request.Headers[header].FirstOrDefault();
            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            var match = ClientPattern().Match(value);
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
        }

        return null;
    }

    /// <summary>Whether a client name is the Roku app's.</summary>
    /// <param name="clientName">From <see cref="ClientName"/>.</param>
    /// <returns>True for Roku.</returns>
    public static bool IsRoku(string? clientName)
        => clientName is not null && clientName.Contains("Roku", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("Client=\"([^\"]*)\"", RegexOptions.IgnoreCase)]
    private static partial Regex ClientPattern();
}
