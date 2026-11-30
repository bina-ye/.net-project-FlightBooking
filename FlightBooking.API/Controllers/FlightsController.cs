using FlightBooking.Core.Common;
using FlightBooking.Core.DTOs.Flights;
using FlightBooking.Core.DTOs.Seats;
using FlightBooking.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FlightBooking.API.Controllers;

[ApiController]
[Route("api/flights")]
public class FlightsController : ControllerBase
{
    private readonly IFlightService _flights;

    public FlightsController(IFlightService flights)
    {
        _flights = flights;
    }

    /// <summary>חיפוש טיסות לפי מוצא, יעד ותאריך יציאה.</summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PagedResult<FlightResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Search(
        [FromQuery] FlightSearchRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var result = await _flights.SearchAsync(request, ct);

        return result.Status switch
        {
            ResultStatus.Ok => Ok(result.Value),
            _ => BadRequest(new { message = result.ErrorMessage })
        };
    }

    /// <summary>פרטי טיסה לפי מזהה.</summary>
    [HttpGet("{id:int}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(FlightResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById([FromRoute] int id, CancellationToken ct)
    {
        var result = await _flights.GetByIdAsync(id, ct);

        return result.Status switch
        {
            ResultStatus.Ok => Ok(result.Value),
            ResultStatus.NotFound => NotFound(new { message = result.ErrorMessage }),
            _ => BadRequest(new { message = result.ErrorMessage })
        };
    }

    /// <summary>המושבים של טיסה, כולל זמינות.</summary>
    [HttpGet("{id:int}/seats")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<SeatResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSeats([FromRoute] int id, CancellationToken ct)
    {
        var result = await _flights.GetSeatsAsync(id, ct);

        return result.Status switch
        {
            ResultStatus.Ok => Ok(result.Value),
            ResultStatus.NotFound => NotFound(new { message = result.ErrorMessage }),
            _ => BadRequest(new { message = result.ErrorMessage })
        };
    }
    /// <summary>יצירת טיסה חדשה (מנהל בלבד).</summary>
    [HttpPost]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(typeof(FlightResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] FlightCreateRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var result = await _flights.CreateAsync(request, ct);

        return result.Status switch
        {
            ResultStatus.Created => CreatedAtAction(
                nameof(GetById), new { id = result.Value!.Id }, result.Value),
            ResultStatus.Conflict => Conflict(new { message = result.ErrorMessage }),
            _ => BadRequest(new { message = result.ErrorMessage })
        };
    }
   

    /// <summary>קטלוג כל הטיסות, עם סינון אופציונלי. includePast זמין למנהל בלבד.</summary>
    [HttpGet("catalog")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PagedResult<FlightResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCatalog(
        [FromQuery] FlightCatalogRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        if (request.IncludePast &&
            !(User.Identity?.IsAuthenticated == true && User.IsInRole("Admin")))
        {
            request.IncludePast = false;
        }

        var result = await _flights.GetCatalogAsync(request, ct);

        return result.Status switch
        {
            ResultStatus.Ok => Ok(result.Value),
            _ => BadRequest(new { message = result.ErrorMessage })
        };
    }

    /// <summary>חיפוש שדות תעופה להשלמה אוטומטית — ציבורי, לפי קוד/שם/עיר.</summary>
    [HttpGet("airports")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<AirportResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchAirports(
        [FromQuery] string? search = null,
        [FromQuery] int limit = 20,
        CancellationToken ct = default)
    {
        var result = await _flights.SearchAirportsAsync(search, limit, ct);

        return result.Status switch
        {
            ResultStatus.Ok => Ok(result.Value),
            _ => BadRequest(new { message = result.ErrorMessage })
        };
    }

    /// <summary>כל התגיות במערכת — ציבורי, לסינון בדף "כל הטיסות".</summary>
    [HttpGet("tags/public")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<TagResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPublicTags(CancellationToken ct)
    {
        var result = await _flights.GetTagsAsync(ct);

        return result.Status switch
        {
            ResultStatus.Ok => Ok(result.Value),
            _ => BadRequest(new { message = result.ErrorMessage })
        };
    }

    /// <summary>כל התגיות במערכת — למילוי בורר התגיות בטופס יצירת טיסה (מנהל).</summary>
    [HttpGet("tags")]
    [Authorize(Roles = "Admin")]
    [ProducesResponseType(typeof(IReadOnlyList<TagResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetTags(CancellationToken ct)
    {
        var result = await _flights.GetTagsAsync(ct);

        return result.Status switch
        {
            ResultStatus.Ok => Ok(result.Value),
            _ => BadRequest(new { message = result.ErrorMessage })
        };
    }
}