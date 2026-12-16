using Carsharing.Application.Features.Admin.Reports;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>Business numbers for a period of Bishkek days (both dates inclusive).</summary>
[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/admin/reports")]
public class AdminReportsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public Task<ReportDto> Get([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) =>
        sender.Send(new GetReportQuery(from, to), ct);

    /// <summary>Every rental that ended in the period, as a CSV file (opens in Excel).</summary>
    [HttpGet("rentals.csv")]
    public async Task<IActionResult> RentalsCsv([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct)
    {
        var csv = await sender.Send(new ExportRentalsCsvQuery(from, to), ct);
        Response.Headers.CacheControl = "private, no-store";
        return File(csv.Content, "text/csv; charset=utf-8", csv.FileName);
    }
}
