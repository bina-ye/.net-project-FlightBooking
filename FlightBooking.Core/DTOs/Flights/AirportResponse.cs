namespace FlightBooking.Core.DTOs.Flights;

/// <summary>שדה תעופה — לתצוגה בהשלמה אוטומטית (autocomplete).</summary>
public class AirportResponse
{
    public string Code { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>תיאור מוכן לתצוגה, למשל: "לונדון — סטנסטד (STN)".</summary>
    public string DisplayLabel { get; set; } = string.Empty;
}
