using Microsoft.EntityFrameworkCore;

namespace CampusIstu.Data;

public class Booking
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public int? TicketId { get; set; }
    public Ticket? Ticket { get; set; }
    public required string OwnerId { get; set; }
    public DateOnly Day { get; set; }
    public int StartMinute { get; set; }
    public int EndMinute { get; set; }
    public bool Maintenance { get; set; }
    public string? Reason { get; set; }
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
    public bool Cancelled { get; set; }
    public List<BookingSlot> Slots { get; set; } = [];
}

// One row per occupied half hour. The key also covers maintenance windows.
[PrimaryKey(nameof(ResourceId), nameof(Day), nameof(Minute))]
public class BookingSlot
{
    public int ResourceId { get; set; }
    public DateOnly Day { get; set; }
    public int Minute { get; set; }
    public int BookingId { get; set; }
}
