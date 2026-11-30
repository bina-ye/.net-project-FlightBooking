using FlightBooking.Core.Common;
using FlightBooking.Core.DTOs.Bookings;

namespace FlightBooking.Core.Interfaces;

public interface IBookingService
{
    Task<Result<BookingResponse>> CreateAsync(
        int userId,
        BookingCreateRequest request,
        CancellationToken ct = default);

    Task<Result<BookingResponse>> GetByIdAsync(
        int bookingId,
        int userId,
        bool isAdmin,
        CancellationToken ct = default);

    Task<Result<PagedResult<BookingSummaryResponse>>> GetMyBookingsAsync(
        int userId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    /// <summary>כל ההזמנות של כל הלקוחות — מנהל בלבד.</summary>
    /// <param name="email">סינון חלקי לפי מיל הלקוח. null/ריק = ללא סינון.</param>
    /// <param name="bookingCode">סינון לפי קוד הזמנה. null/ריק = ללא סינון.</param>
    Task<Result<PagedResult<BookingSummaryResponse>>> GetAllBookingsAsync(
        bool isAdmin,
        int pageNumber,
        int pageSize,
        string? email = null,
        string? bookingCode = null,
        CancellationToken ct = default);
    Task<Result<BookingResponse>> CancelAsync(
    int bookingId,
    int userId,
    bool isAdmin,
    CancellationToken ct = default);
    Task<Result<BookingResponse>> UpdateAsync(
    int bookingId,
    int userId,
    bool isAdmin,
    BookingUpdateRequest request,
    CancellationToken ct = default);
}
