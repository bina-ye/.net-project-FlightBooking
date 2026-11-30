using FlightBooking.Core.Common;
using FlightBooking.Core.DTOs.Flights;
using FlightBooking.Core.DTOs.Seats;

namespace FlightBooking.Core.Interfaces;

public interface IFlightService
{
    Task<Result<PagedResult<FlightResponse>>> SearchAsync(
        FlightSearchRequest request,
        CancellationToken ct = default);

    Task<Result<PagedResult<FlightResponse>>> GetCatalogAsync(
        FlightCatalogRequest request,
        CancellationToken ct = default);

    Task<Result<PagedResult<FlightResponse>>> GetCatalogAsync(
        int pageNumber,
        int pageSize,
        bool includePast = false,
        CancellationToken ct = default);

    Task<Result<FlightResponse>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<FlightResponse>> CreateAsync(FlightCreateRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<SeatResponse>>> GetSeatsAsync(
        int flightId,
        CancellationToken ct = default);

    /// <summary>
    /// חיפוש שדות תעופה להשלמה אוטומטית — לפי קוד IATA, שם הנמל, או העיר.
    /// </summary>
    Task<Result<IReadOnlyList<AirportResponse>>> SearchAirportsAsync(
        string? search,
        int limit = 20,
        CancellationToken ct = default);

    /// <summary>
    /// כל התגיות במערכת — משמש למילוי בורר התגיות בטופס יצירת טיסה.
    /// </summary>
    Task<Result<IReadOnlyList<TagResponse>>> GetTagsAsync(CancellationToken ct = default);
}