using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FindMyCat.Api.Controllers;

public sealed record FirmwareSettings(string Directory);

[ApiController]
[AllowAnonymous]
public partial class FirmwareController(FirmwareSettings settings) : ControllerBase
{
    private static readonly string[] DownloadableExtensions = [".bin", ".zip"];

    [HttpGet("api/firmware/{file}")]
    // Collars flashed before the move ask for their update here; drop once none are left.
    [HttpGet("api/device-commands/firmware/{file}")]
    public IActionResult Download(string file)
    {
        var path = Path.Combine(settings.Directory, file);
        if (!FileName().IsMatch(file)
            || !DownloadableExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)
            || !System.IO.File.Exists(path))
        {
            return NotFound();
        }

        // The file is replaced in place on each release, so clients must not reuse a stored copy.
        Response.Headers.CacheControl = "no-store";

        // Ranges let the collar resume a download after a dropped connection.
        return PhysicalFile(path, "application/octet-stream", enableRangeProcessing: true);
    }

    [GeneratedRegex("^[A-Za-z0-9_][A-Za-z0-9_.-]*$")]
    private static partial Regex FileName();
}