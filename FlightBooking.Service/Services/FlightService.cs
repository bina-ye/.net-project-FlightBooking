using FlightBooking.Core.Common;
using FlightBooking.Core.DTOs.Flights;
using FlightBooking.Core.DTOs.Seats;
using FlightBooking.Core.Entities;
using FlightBooking.Core.Enums;
using FlightBooking.Core.Interfaces;
using FlightBooking.Core.Seats;
using Microsoft.Extensions.Logging;
using AutoMapper;

namespace FlightBooking.Service.Services;

public class FlightService : IFlightService
{
    private const int MaxPageSize = 50;

    /// <summary>מספר תוצאות מקסימלי בהשלמה האוטומטית של שדות תעופה.</summary>
    private const int MaxAirportResults = 50;

    private readonly IFlightRepository _flights;
    private readonly ILogger<FlightService> _logger;
    private readonly IMapper _mapper;

    public FlightService(IFlightRepository flights, ILogger<FlightService> logger, IMapper mapper)
    {
        _flights = flights;
        _logger = logger;
        _mapper = mapper;

    }

    // ── קטלוג ────────────────────────────────────────────────────────────

    /// <summary>דריסה תואמת לאחור — עימוד בלבד, בלי סינון.</summary>
    public Task<Result<PagedResult<FlightResponse>>> GetCatalogAsync(
        int pageNumber, int pageSize, bool includePast = false,
        CancellationToken ct = default)
        => GetCatalogAsync(
            new FlightCatalogRequest
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                IncludePast = includePast
            },
            ct);

    /// <summary>קטלוג עם סינון אופציונלי לפי מוצא, יעד וטווח תאריכים.</summary>
    public async Task<Result<PagedResult<FlightResponse>>> GetCatalogAsync(
        FlightCatalogRequest request, CancellationToken ct = default)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var origin = NormalizeCode(request.OriginCode);
        var destination = NormalizeCode(request.DestinationCode);

        // ניקוי שמות התגיות: רווחים מיותרים, ריקים, וכפילויות.
        // שמות התגיות נשמרים בעברית — אין המרת רישיות.
        var tags = request.Tags?
            .Select(t => t?.Trim())
            .Where(t => !string.IsNullOrEmpty(t))
            .Distinct()
            .Select(t => t!)
            .ToList();

        if (request.FromDate.HasValue && request.ToDate.HasValue
            && request.ToDate.Value < request.FromDate.Value)
        {
            return Result<PagedResult<FlightResponse>>.BadRequest(
                "תאריך הסיום לא יכול להיות לפני תאריך ההתחלה.");
        }

        if (origin is not null && destination is not null && origin == destination)
        {
            return Result<PagedResult<FlightResponse>>.BadRequest(
                "נמל המוצא ונמל היעד חייבים להיות שונים.");
        }

        var (items, totalCount) = await _flights.GetCatalogAsync(
            new FlightCatalogQuery
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                IncludePast = request.IncludePast,
                OriginCode = origin,
                DestinationCode = destination,
                FromDate = request.FromDate,
                ToDate = request.ToDate,
                Tags = tags
            },
            ct);

        var mapped = _mapper.Map<List<FlightResponse>>(items);

        return Result<PagedResult<FlightResponse>>.Ok(new PagedResult<FlightResponse>(
            mapped, pageNumber, pageSize, totalCount));
    }

    // ── חיפוש ────────────────────────────────────────────────────────────

    public async Task<Result<PagedResult<FlightResponse>>> SearchAsync(
        FlightSearchRequest request, CancellationToken ct = default)
    {
        // ולידציה עסקית — לא תלוית נתונים, אבל לא שייכת ל-Controller
        if (request.ReturnDate.HasValue && request.ReturnDate.Value < request.DepartureDate)
        {
            return Result<PagedResult<FlightResponse>>.BadRequest(
                "תאריך החזור לא יכול להיות לפני תאריך היציאה.");
        }

        var origin = request.OriginCode.Trim().ToUpperInvariant();
        var destination = request.DestinationCode.Trim().ToUpperInvariant();

        if (origin == destination)
        {
            return Result<PagedResult<FlightResponse>>.BadRequest(
                "נמל המוצא ונמל היעד חייבים להיות שונים.");
        }

        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, MaxPageSize);

        var (items, totalCount) = await _flights.SearchAsync(
            origin,
            destination,
            DateTime.SpecifyKind(
                request.DepartureDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc),
            pageNumber,
            pageSize,
            ct);

        var mapped = _mapper.Map<List<FlightResponse>>(items);

        return Result<PagedResult<FlightResponse>>.Ok(new PagedResult<FlightResponse>(
            mapped, pageNumber, pageSize, totalCount));
    }

    // ── שאילתות בודדות ───────────────────────────────────────────────────

    public async Task<Result<FlightResponse>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var flight = await _flights.GetByIdAsync(id, ct);

        if (flight is null)
        {
            return Result<FlightResponse>.NotFound("הטיסה לא נמצאה.");
        }
        return Result<FlightResponse>.Ok(_mapper.Map<FlightResponse>(flight));
    }

    public async Task<Result<IReadOnlyList<SeatResponse>>> GetSeatsAsync(
        int flightId, CancellationToken ct = default)
    {
        var flight = await _flights.GetByIdAsync(flightId, ct);

        if (flight is null)
        {
            return Result<IReadOnlyList<SeatResponse>>.NotFound("הטיסה לא נמצאה.");
        }

        var seats = await _flights.GetSeatsAsync(flightId, ct);
        var flightDeparted = flight.DepartureTime <= DateTime.UtcNow;

        var response = seats
            .Select(s => new SeatResponse
            {
                Id = s.Id,
                SeatNumber = s.SeatNumber,
                Status = s.Status.ToString(),
                // מושב פנוי אבל טיסה שהמריאה — אינו זמין להזמנה
                IsAvailable = s.Status == SeatStatus.Available && !flightDeparted
            })
            .ToList();

        return Result<IReadOnlyList<SeatResponse>>.Ok(response);
    }

    // ── שדות תעופה (השלמה אוטומטית) ──────────────────────────────────────

    public async Task<Result<IReadOnlyList<AirportResponse>>> SearchAirportsAsync(
        string? search, int limit = 20, CancellationToken ct = default)
    {
        // מגן מפני limit חריג; 0 או שלילי → ברירת מחדל
        if (limit <= 0) limit = 20;
        limit = Math.Min(limit, MaxAirportResults);

        var airports = await _flights.SearchAirportsAsync(search, limit, ct);

        var response = airports
            .Select(a => new AirportResponse
            {
                Code = a.Code,
                City = a.City,
                Country = a.Country,
                Name = a.Name,
                // תצוגה נוחה: "לונדון — סטנסטד (STN)"
                DisplayLabel = $"{a.City} — {a.Name} ({a.Code})"
            })
            .ToList();

        return Result<IReadOnlyList<AirportResponse>>.Ok(response);
    }

    // ── תגיות ────────────────────────────────────────────────────────────

    public async Task<Result<IReadOnlyList<TagResponse>>> GetTagsAsync(
        CancellationToken ct = default)
    {
        var tags = await _flights.GetAllTagsAsync(ct);

        var response = tags
            .Select(t => new TagResponse { Id = t.Id, Name = t.Name })
            .ToList();

        return Result<IReadOnlyList<TagResponse>>.Ok(response);
    }

    // ── יצירה ────────────────────────────────────────────────────────────

    public async Task<Result<FlightResponse>> CreateAsync(
        FlightCreateRequest request, CancellationToken ct = default)
    {
        var originCode = request.OriginCode.Trim().ToUpperInvariant();
        var destinationCode = request.DestinationCode.Trim().ToUpperInvariant();

        if (originCode == destinationCode)
        {
            return Result<FlightResponse>.BadRequest(
                "נמל המוצא ונמל היעד חייבים להיות שונים.");
        }

        var origin = await _flights.GetAirportByCodeAsync(originCode, ct);
        if (origin is null)
        {
            return Result<FlightResponse>.BadRequest($"שדה התעופה {originCode} לא נמצא.");
        }

        var destination = await _flights.GetAirportByCodeAsync(destinationCode, ct);
        if (destination is null)
        {
            return Result<FlightResponse>.BadRequest($"שדה התעופה {destinationCode} לא נמצא.");
        }

        if (request.DepartureTime <= DateTime.UtcNow)
        {
            return Result<FlightResponse>.BadRequest("זמן ההמראה חייב להיות בעתיד.");
        }

        if (request.ArrivalTime <= request.DepartureTime)
        {
            return Result<FlightResponse>.BadRequest("זמן הנחיתה חייב להיות אחרי ההמראה.");
        }

        var flightNumber = request.FlightNumber.Trim().ToUpperInvariant();
        if (await _flights.ExistsByNumberAsync(flightNumber, ct))
        {
            return Result<FlightResponse>.Conflict($"מספר הטיסה {flightNumber} כבר קיים.");
        }

        // ולידציה עסקית: כל התגיות שנשלחו חייבות להתקיים
        var tags = new List<Tag>();
        if (request.TagIds.Count > 0)
        {
            tags = await _flights.GetTagsByIdsAsync(request.TagIds, ct);

            if (tags.Count != request.TagIds.Distinct().Count())
            {
                var found = tags.Select(t => t.Id).ToHashSet();
                var missing = request.TagIds.Distinct().Where(id => !found.Contains(id));
                return Result<FlightResponse>.BadRequest(
                    $"תגיות לא נמצאו: {string.Join(", ", missing)}.");
            }
        }

        var flight = new Flight
        {
            FlightNumber = flightNumber,
            OriginAirportId = origin.Id,
            DestinationAirportId = destination.Id,
            DepartureTime = request.DepartureTime,
            ArrivalTime = request.ArrivalTime,
            CheckInOpensAt = request.DepartureTime.AddHours(-3),
            BoardingTime = request.DepartureTime.AddMinutes(-40),
            Gate = request.Gate.Trim(),
            Price = request.Price,
            AircraftType = request.AircraftType.Trim()
        };

        foreach (var tag in tags)
            flight.Tags.Add(tag);

        flight.Seats = SeatFactory.CreateForFlight(flight);

        await _flights.AddAsync(flight, ct);

        _logger.LogInformation(
            "Admin created flight {FlightNumber} with {SeatCount} seats (Id={FlightId})",
            flight.FlightNumber, flight.Seats.Count, flight.Id);

        // אחרי השמירה מצב הרשומות בזיכרון עדיין "Added", ולכן ספירת המושבים
        // הפנויים במיפוי עלולה לחזור 0. קוראים את הטיסה מחדש מהמסד — עם מצב Unchanged.
        var reloaded = await _flights.GetByIdAsync(flight.Id, ct) ?? flight;
        return Result<FlightResponse>.Created(_mapper.Map<FlightResponse>(reloaded));
    }

    // ── עזר ──────────────────────────────────────────────────────────────

    private static string? NormalizeCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

    //private static FlightResponse MapFlight(Flight flight) => new()
    //{
    //    Id = flight.Id,
    //    FlightNumber = flight.FlightNumber,
    //    OriginCode = flight.OriginAirport.Code,
    //    OriginCity = flight.OriginAirport.City,
    //    DestinationCode = flight.DestinationAirport.Code,
    //    DestinationCity = flight.DestinationAirport.City,
    //    DepartureTime = flight.DepartureTime,
    //    ArrivalTime = flight.ArrivalTime,
    //    CheckInOpensAt = flight.CheckInOpensAt,
    //    BoardingTime = flight.BoardingTime,
    //    Gate = flight.Gate,
    //    Price = flight.Price,
    //    AircraftType = flight.AircraftType,
    //    AvailableSeatsCount = flight.Seats.Count(s => s.Status == SeatStatus.Available)
    //};
}