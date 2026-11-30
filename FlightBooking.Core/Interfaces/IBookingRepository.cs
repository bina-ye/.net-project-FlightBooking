using FlightBooking.Core.Entities;

namespace FlightBooking.Core.Interfaces;

public interface IBookingRepository
{
    Task<Booking?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<Booking?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default);
    Task<Booking?> GetByIdForUpdateAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<Seat>> GetSeatsByFlightAsync(int flightId, CancellationToken ct = default);
    Task<(IReadOnlyList<Booking> Items, int TotalCount)> GetByUserAsync(
        int userId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    /// <summary>כל ההזמנות במערכת — למנהל בלבד (ההרשאה נבדקת בשכבת השירות).</summary>
    /// <param name="emailFilter">סינון חלקי לפי מיל הלקוח. ריק = ללא סינון.</param>
    /// <param name="bookingReferenceFilter">סינון לפי קוד הזמנה. ריק = ללא סינון.</param>
    Task<(IReadOnlyList<Booking> Items, int TotalCount)> GetAllAsync(
        int pageNumber,
        int pageSize,
        string? emailFilter = null,
        string? bookingReferenceFilter = null,
        CancellationToken ct = default);

    Task<bool> ReferenceExistsAsync(string bookingReference, CancellationToken ct = default);

    Task AddAsync(Booking booking, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);

    // ===== טרנזקציה =====
    // תפיסת המושבים, החיוב ואישור ההזמנה חייבים להיות יחידה אטומית אחת:
    // אם החיוב נכשל — כל תפיסת המושבים מתבטלת (rollback), ואין מושב תקוע.
    Task BeginTransactionAsync(CancellationToken ct = default);
    Task CommitTransactionAsync(CancellationToken ct = default);
    Task RollbackTransactionAsync(CancellationToken ct = default);
}