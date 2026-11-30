using FlightBooking.Core.Entities;
using FlightBooking.Core.Interfaces;
using FlightBooking.Data.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace FlightBooking.Data.Repositories;

public class BookingRepository : IBookingRepository
{
    private readonly FlightBookingDbContext _context;

    // הטרנזקציה הנוכחית (אם נפתחה). נשמרת כדי ש-commit/rollback יוכלו לגשת אליה.
    private IDbContextTransaction? _transaction;

    public BookingRepository(FlightBookingDbContext context)
    {
        _context = context;
    }

    public async Task<Booking?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        return await _context.Bookings
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == id, ct);
    }

    public async Task<Booking?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default)
    {
        return await _context.Bookings
            .AsNoTracking()
            .Include(b => b.Seats)
            .Include(b => b.BookingFlights)
                .ThenInclude(bf => bf.Flight)
                    .ThenInclude(f => f.OriginAirport)
            .Include(b => b.BookingFlights)
                .ThenInclude(bf => bf.Flight)
                    .ThenInclude(f => f.DestinationAirport)
            .FirstOrDefaultAsync(b => b.Id == id, ct);
    }

    public async Task<Booking?> GetByIdForUpdateAsync(int id, CancellationToken ct = default)
    {
        return await _context.Bookings
            .Include(b => b.Seats)
            .Include(b => b.BookingFlights)
                .ThenInclude(bf => bf.Flight)
                    .ThenInclude(f => f.OriginAirport)
            .Include(b => b.BookingFlights)
                .ThenInclude(bf => bf.Flight)
                    .ThenInclude(f => f.DestinationAirport)
            .FirstOrDefaultAsync(b => b.Id == id, ct);
    }
    public async Task<IReadOnlyList<Seat>> GetSeatsByFlightAsync(
    int flightId, CancellationToken ct = default)
    {
        // ⚠️ חובה tracking (בלי AsNoTracking): המושבים שמוחזרים כאן
        // משמשים את UpdateAsync לשינוי סטטוס ו-FK, ונשמרים יחד עם ההזמנה.
        // הוספת AsNoTracking תשבור את שחרור/תפיסת המושבים בשקט.
        return await _context.Seats
            .Where(s => s.FlightId == flightId)
            .ToListAsync(ct);
    }
    public async Task<(IReadOnlyList<Booking> Items, int TotalCount)> GetByUserAsync(
        int userId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = _context.Bookings
            .AsNoTracking()
            .Where(b => b.UserId == userId);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(b => b.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Include(b => b.Seats)
            .Include(b => b.BookingFlights)
                .ThenInclude(bf => bf.Flight)
            .ToListAsync(ct);

        return (items, totalCount);
    }

    public async Task<(IReadOnlyList<Booking> Items, int TotalCount)> GetAllAsync(
        int pageNumber,
        int pageSize,
        string? emailFilter = null,
        string? bookingReferenceFilter = null,
        CancellationToken ct = default)
    {
        var query = _context.Bookings.AsNoTracking();

        // ---- סינון אופציונלי (מנהל) ----
        // כל סינון מוחל בנפרד; אם לא הוזן — לא משפיע על השאילתה.
        if (!string.IsNullOrWhiteSpace(emailFilter))
        {
            var email = emailFilter.Trim();
            // התאמה חלקית — מאפשר לחפש לפי חלק מהמיל
            query = query.Where(b => b.User != null && b.User.Email.Contains(email));
        }

        if (!string.IsNullOrWhiteSpace(bookingReferenceFilter))
        {
            // קוד הזמנה — התאמה מדויקת, ללא תלות באותיות גדולות/קטנות
            var reference = bookingReferenceFilter.Trim().ToUpper();
            query = query.Where(b => b.BookingReference == reference);
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(b => b.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Include(b => b.Seats)
            .Include(b => b.BookingFlights)
                .ThenInclude(bf => bf.Flight)
                    .ThenInclude(f => f.OriginAirport)
            .Include(b => b.BookingFlights)
                .ThenInclude(bf => bf.Flight)
                    .ThenInclude(f => f.DestinationAirport)
            .Include(b => b.User)
            .AsSplitQuery()
            .ToListAsync(ct);

        return (items, totalCount);
    }

    public async Task<bool> ReferenceExistsAsync(string bookingReference, CancellationToken ct = default)
    {
        return await _context.Bookings
            .AsNoTracking()
            .AnyAsync(b => b.BookingReference == bookingReference, ct);
    }

    public async Task AddAsync(Booking booking, CancellationToken ct = default)
    {
        await _context.Bookings.AddAsync(booking, ct);
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        await _context.SaveChangesAsync(ct);
    }

    // ===== טרנזקציה =====

    public async Task BeginTransactionAsync(CancellationToken ct = default)
    {
        // אם כבר קיימת טרנזקציה — לא פותחים שנייה (ה-scope של הבקשה הוא יחידה אחת)
        _transaction ??= await _context.Database.BeginTransactionAsync(ct);
    }

    public async Task CommitTransactionAsync(CancellationToken ct = default)
    {
        if (_transaction is null)
            return;

        try
        {
            // שומר כל שינוי שעדיין tracked (למשל שינוי בפרטי ההזמנה), ואז מאשר.
            await _context.SaveChangesAsync(ct);
            await _transaction.CommitAsync(ct);
        }
        finally
        {
            // הבטחת שחרור המשאב גם אם ה-commit נכשל
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public async Task RollbackTransactionAsync(CancellationToken ct = default)
    {
        if (_transaction is null)
            return;

        try
        {
            await _transaction.RollbackAsync(ct);
        }
        finally
        {
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }
}