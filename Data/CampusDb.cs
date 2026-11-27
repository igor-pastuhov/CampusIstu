using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CampusIstu.Data;

public class CampusDb(DbContextOptions<CampusDb> options) : IdentityDbContext(options)
{
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<PortalNotification> Notifications => Set<PortalNotification>();
}

public enum TicketStatus
{
    New, Active, Closed
}

public class Ticket
{
    public int Id { get; set; }
    public required string OwnerId { get; set; }
    public int? ResourceId { get; set; }
    public string? AssigneeId { get; set; }
    public string? AssigneeName { get; set; }
    public required string Category { get; set; }
    public required string Room { get; set; }
    public required string Description { get; set; }
    public required string Priority { get; set; }
    public TicketStatus Status { get; set; }
    [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
    public int Version { get; set; }
    public List<TicketEvent> History { get; set; } = [];
}

public class TicketEvent
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public DateTime CreatedAt { get; set; }
    public required string Actor { get; set; }
    public required string Text { get; set; }
}
