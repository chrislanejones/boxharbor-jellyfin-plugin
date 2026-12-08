using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mime;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.BoxHarbor.Configuration;
using Jellyfin.Plugin.BoxHarbor.Panels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.BoxHarbor.Api;

/// <summary>
/// BoxHarbor's panels for the Jellyfin Roku app:
/// GET /BoxHarbor/Panels lists them, GET /BoxHarbor/Panels/{id}/Items gives a
/// panel's titles. Signed-in users only; Roku only while RokuOnly is on.
/// </summary>
[ApiController]
[Authorize]
[Route("BoxHarbor/Panels")]
[Produces(MediaTypeNames.Application.Json)]
public class PanelsController : ControllerBase
{
    private readonly IEnumerable<IPanel> _panels;

    /// <summary>Initializes a new instance of the <see cref="PanelsController"/> class.</summary>
    /// <param name="panels">Every registered panel.</param>
    public PanelsController(IEnumerable<IPanel> panels)
    {
        _panels = panels;
    }

    private static PluginConfiguration Config => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <summary>The panels this client should show, in order.</summary>
    /// <returns>Panel list; empty for clients the panels aren't for.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<IEnumerable<PanelInfo>> GetPanels()
    {
        if (!Allowed())
        {
            return Ok(Array.Empty<PanelInfo>());
        }

        return Ok(_panels
            .Where(p => p.IsEnabled(Config))
            .Select(p => new PanelInfo { Id = p.Id, Title = p.Title, ItemsPath = $"BoxHarbor/Panels/{p.Id}/Items" })
            .ToList());
    }

    /// <summary>One panel's titles.</summary>
    /// <param name="panelId">e.g. "horizon".</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The titles.</returns>
    [HttpGet("{panelId}/Items")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IEnumerable<PanelItem>>> GetItems([FromRoute] string panelId, CancellationToken cancellationToken)
    {
        if (!Allowed())
        {
            return StatusCode(StatusCodes.Status403Forbidden, "BoxHarbor panels are for the Jellyfin Roku app for now.");
        }

        var panel = _panels.FirstOrDefault(p => string.Equals(p.Id, panelId, StringComparison.OrdinalIgnoreCase));
        if (panel is null || !panel.IsEnabled(Config))
        {
            return NotFound();
        }

        var userId = UserId();
        if (userId is null)
        {
            return Forbid();
        }

        return Ok(await panel.GetItemsAsync(userId.Value, cancellationToken).ConfigureAwait(false));
    }

    private bool Allowed()
        => !Config.RokuOnly || RokuClient.IsRoku(RokuClient.ClientName(User, Request));

    private Guid? UserId()
    {
        // Jellyfin's user id claim; NameIdentifier as a fallback.
        var value = User.FindFirst("Jellyfin-UserId")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
