using FlightBooking.Core.Entities;
using FlightBooking.Core.Enums;
using FlightBooking.Data.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FlightBooking.Data.Seed;

public static class DbSeeder
{
    public static async Task SeedAsync(
        FlightBookingDbContext context, SeedOptions options, CancellationToken ct = default)
    {
        await context.Database.MigrateAsync(ct);

        // תגיות הן רשימת מערכת — נזרעות גם על בסיס נתונים קיים,
        // כדי שקשר many-to-many יהיה מלא גם בסביבה ותיקה.
        await SeedTagsAsync(context, ct);

        if (await context.Airports.AnyAsync(ct))
            return;   // כבר זרוע — לא לדרוס

        var tlv = new Airport { Code = "TLV", City = "תל אביב", Country = "ישראל", Name = "נתב\"ג" };
        var jfk = new Airport { Code = "JFK", City = "ניו יורק", Country = "ארה\"ב", Name = "John F. Kennedy" };
        var lhr = new Airport { Code = "LHR", City = "לונדון", Country = "אנגליה", Name = "Heathrow" };
        var cdg = new Airport { Code = "CDG", City = "פריז", Country = "צרפת", Name = "Charles de Gaulle" };

        context.Airports.AddRange(tlv, jfk, lhr, cdg);
        await context.SaveChangesAsync(ct);

        // ---- תגיות (many-to-many עם טיסות) ----
        var direct = new Tag { Name = "טיסה ישירה" };
        var baggage = new Tag { Name = "כבודה כלולה" };
        var night = new Tag { Name = "טיסת לילה" };
        var deal = new Tag { Name = "מחיר מיוחד" };

        context.Tags.AddRange(direct, baggage, night, deal);
        await context.SaveChangesAsync(ct);

        var baseDate = DateTime.UtcNow.Date.AddDays(30);

        var flights = new List<Flight>
        {
            NewFlight("LY001", tlv.Id, jfk.Id, baseDate.AddHours(6), 11, 1290m, direct, baggage),
            NewFlight("LY002", jfk.Id, tlv.Id, baseDate.AddDays(1).AddHours(18), 11, 1340m, direct),
            NewFlight("LY315", tlv.Id, lhr.Id, baseDate.AddHours(9), 5, 780m, direct, baggage),
            NewFlight("LY316", lhr.Id, tlv.Id, baseDate.AddDays(1).AddHours(13), 5, 810m, direct),
            NewFlight("LY321", tlv.Id, cdg.Id, baseDate.AddDays(2).AddHours(8), 5, 690m, deal),
            NewFlight("LY322", cdg.Id, tlv.Id, baseDate.AddDays(9).AddHours(15), 5, 720m, deal, baggage),
            NewFlight("LY003", tlv.Id, jfk.Id, baseDate.AddDays(3).AddHours(22), 12, 1190m, direct, night),
            NewFlight("LY004", jfk.Id, tlv.Id, baseDate.AddDays(4).AddHours(11), 12, 1250m, night, baggage)
        };

        context.Flights.AddRange(flights);
        await context.SaveChangesAsync(ct);

        var rows = new[] { "1", "2", "3", "4", "5", "6" };
        var letters = new[] { "A", "B", "C", "D", "E" };

        var seats = new List<Seat>();
        foreach (var flight in flights)
        {
            foreach (var row in rows)
            {
                foreach (var letter in letters)
                {
                    seats.Add(new Seat
                    {
                        FlightId = flight.Id,
                        SeatNumber = row + letter,
                        Status = SeatStatus.Available
                    });
                }
            }
        }

        context.Seats.AddRange(seats);

        context.Users.AddRange(
            new AppUser
            {
                Email = options.AdminEmail,
                FullName = "מנהל המערכת",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(
                    string.IsNullOrWhiteSpace(options.AdminPassword)
                        ? "Password123!"
                        : options.AdminPassword),
                Role = UserRole.Admin
            },
            new AppUser
            {
                Email = options.CustomerEmail,
                FullName = "לקוח לדוגמה",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(
                    string.IsNullOrWhiteSpace(options.CustomerPassword)
                        ? "Password123!"
                        : options.CustomerPassword),
                Role = UserRole.Customer
            });

        await context.SaveChangesAsync(ct);
    }

    private static Flight NewFlight(
        string number, int originId, int destinationId,
        DateTime departure, int hours, decimal price,
        params Tag[] tags)
    {
        var flight = new Flight
        {
            FlightNumber = number,
            OriginAirportId = originId,
            DestinationAirportId = destinationId,
            DepartureTime = departure,
            ArrivalTime = departure.AddHours(hours),
            CheckInOpensAt = departure.AddHours(-3),
            BoardingTime = departure.AddMinutes(-40),
            Gate = "A" + Random.Shared.Next(1, 20),
            Price = price,
            AircraftType = "Boeing 787"
        };

        foreach (var tag in tags)
            flight.Tags.Add(tag);

        return flight;
    }

    /// <summary>
    /// תגיות הן רשימת מערכת: משלימות רק את מה שחסר, בכל עלייה.
    /// רצה גם על בסיס נתונים קיים, ומשלימה תגיות חסרות בלי לגעת בקיימות.
    /// מוסיפה בלבד — אין Remove ואין מחיקה של נתונים כלשהם.
    /// </summary>
    private static async Task SeedTagsAsync(
        FlightBookingDbContext context, CancellationToken ct)
    {
        // 1. אילו תגיות כבר קיימות?
        var existingNames = await context.Tags
            .Select(t => t.Name)
            .ToListAsync(ct);

        // 2. כל התגיות שהמערכת צריכה
        var allNames = new[]
        {
            "טיסה ישירה",
            "כבודה כלולה",
            "טיסת לילה",
            "מחיר מיוחד"
        };

        // 3. מוסיפים רק את מה שחסר
        var missingNames = allNames.Except(existingNames).ToList();

        if (missingNames.Count > 0)
        {
            context.Tags.AddRange(missingNames.Select(n => new Tag { Name = n }));
            await context.SaveChangesAsync(ct);
        }

        // 4. שיוך לטיסות קיימות — משלים תגיות חסרות לכל טיסה בנפרד
        var tagByName = await context.Tags
            .ToDictionaryAsync(t => t.Name, ct);

        var assignments = new Dictionary<string, string[]>
        {
            ["LY001"] = ["טיסה ישירה", "כבודה כלולה"],
            ["LY002"] = ["טיסה ישירה"],
            ["LY315"] = ["טיסה ישירה", "כבודה כלולה"],
            ["LY316"] = ["טיסה ישירה"],
            ["LY321"] = ["מחיר מיוחד"],
            ["LY322"] = ["מחיר מיוחד", "כבודה כלולה"],
            ["LY003"] = ["טיסה ישירה", "טיסת לילה"],
            ["LY004"] = ["טיסת לילה", "כבודה כלולה"]
        };

        var numbers = assignments.Keys.ToList();

        // רק טיסות שמספרן מוכר — טיסות אחרות אינן נגעות כלל
        var flights = await context.Flights
            .Include(f => f.Tags)
            .Where(f => numbers.Contains(f.FlightNumber))
            .ToListAsync(ct);

        var changed = false;

        foreach (var flight in flights)
        {
            var currentNames = flight.Tags.Select(t => t.Name).ToHashSet();

            foreach (var name in assignments[flight.FlightNumber])
            {
                // כבר יש? לא נוגעים. חסר? מוסיפים.
                if (currentNames.Contains(name))
                    continue;

                flight.Tags.Add(tagByName[name]);
                changed = true;
            }
        }

        if (changed)
            await context.SaveChangesAsync(ct);
    }
}