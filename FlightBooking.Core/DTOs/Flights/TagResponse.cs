namespace FlightBooking.Core.DTOs.Flights;

/// <summary>
/// תגית כפי שהיא נשלפת ללקוח — מזהה ושם.
/// משמש למילוי בורר התגיות בטופס יצירת טיסה (מנהל).
/// </summary>
public class TagResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}
