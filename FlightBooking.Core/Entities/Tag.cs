namespace FlightBooking.Core.Entities;

/// <summary>
/// תגית שמאפיינת טיסה — "ישירה", "כבודה כלולה" וכו'.
/// הקשר Between Flight ל-Tag הוא many-to-many: לטיסה יש כמה תגיות,
/// ותגית נמצאת על כמה טיסות. EF Core יוצר את טבלת הצומת FlightTags.
/// </summary>
public class Tag
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    // צד שני של many-to-many
    public ICollection<Flight> Flights { get; set; } = new List<Flight>();
}
